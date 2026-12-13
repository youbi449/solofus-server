using System;
using System.IO;
using System.Net;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Threading;
using NLog;
using Stump.DofusProtocol.Enums;
using Stump.Server.AuthServer.Database;
using Stump.Server.AuthServer.Managers;
using Stump.Server.AuthServer.Security;

namespace Stump.Server.AuthServer.Gateway
{
    internal sealed class AuthGatewayServer : IDisposable
    {
        private static readonly Logger logger = LogManager.GetCurrentClassLogger();
        private const int MaxBodyLength = 64 * 1024;
        private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(15);
        private readonly HttpListener m_listener = new HttpListener();
        private readonly object m_accountMutationLock = new object();
        private readonly string m_secret;
        private volatile bool m_running;

        public AuthGatewayServer(string host, int port, string secret, bool useTls)
        {
            if (string.IsNullOrWhiteSpace(host))
                throw new ArgumentException("Gateway host is required.", "host");
            if (port < 1 || port > 65535)
                throw new ArgumentOutOfRangeException("port");
            if (string.IsNullOrWhiteSpace(secret))
                throw new ArgumentException("Gateway secret is required.", "secret");

            if (!useTls && !IsLoopbackHost(host))
                throw new InvalidOperationException("TLS is required for a non-loopback Auth Gateway host.");

            m_secret = secret;
            m_listener.Prefixes.Add(string.Format("{0}://{1}:{2}/", useTls ? "https" : "http", host, port));
        }

        public void Start()
        {
            if (m_running)
                return;

            m_listener.Start();
            m_running = true;
            var thread = new Thread(AcceptLoop)
            {
                IsBackground = true,
                Name = "solofus-auth-gateway",
            };
            thread.Start();
        }

        public void Dispose()
        {
            m_running = false;
            if (m_listener.IsListening)
                m_listener.Stop();
            m_listener.Close();
        }

        private void AcceptLoop()
        {
            while (m_running)
            {
                try
                {
                    var context = m_listener.GetContext();
                    Dispatch(context);
                }
                catch (HttpListenerException)
                {
                    if (m_running)
                        throw;
                }
                catch (ObjectDisposedException)
                {
                    return;
                }
            }
        }

        private void Dispatch(HttpListenerContext context)
        {
            var pool = AuthServer.Instance != null ? AuthServer.Instance.IOTaskPool : null;
            if (pool == null || pool.IsInContext)
            {
                HandleContext(context);
                return;
            }

            using (var done = new ManualResetEventSlim(false))
            {
                pool.AddMessage(() =>
                {
                    try
                    {
                        HandleContext(context);
                    }
                    finally
                    {
                        done.Set();
                    }
                });

                if (!done.Wait(RequestTimeout))
                {
                    logger.Error("Auth gateway request timed out after {0}s", RequestTimeout.TotalSeconds);
                    try
                    {
                        WriteError(context, 503, "unavailable", "Auth service unavailable.");
                    }
                    catch (Exception ex)
                    {
                        logger.Error(ex, "Auth gateway failed to write timeout response");
                    }
                }
            }
        }

        private void HandleContext(HttpListenerContext context)
        {
            try
            {
                if (!IsAuthorized(context.Request))
                {
                    WriteError(context, 401, "unauthorized", "Unauthorized request.");
                    return;
                }

                var path = context.Request.Url.AbsolutePath.TrimEnd('/');
                if (context.Request.HttpMethod == "GET" && path == "/health")
                {
                    WriteJson(context, 200, new GatewayResponse { Status = "ok" });
                    return;
                }

                int roleAccountId;
                string roleAction;
                if (context.Request.HttpMethod == "GET" && TryParseAccountAction(path, out roleAccountId, out roleAction) && roleAction == "role")
                {
                    HandleRoleRead(context, roleAccountId);
                    return;
                }

                if (context.Request.HttpMethod == "POST" && path == "/v1/accounts")
                {
                    HandleCreateAccount(context);
                    return;
                }

                int accountId;
                string action;
                if (context.Request.HttpMethod == "POST" && TryParseAccountAction(path, out accountId, out action))
                {
                    switch (action)
                    {
                        case "password":
                            HandlePasswordReset(context, accountId);
                            return;
                        case "status":
                            HandleStatusUpdate(context, accountId);
                            return;
                        case "email":
                            HandleEmailUpdate(context, accountId);
                            return;
                        case "role":
                            HandleRoleUpdate(context, accountId);
                            return;
                    }
                }

                WriteError(context, 404, "not_found", "Endpoint not found.");
            }
            catch (Exception ex)
            {
                logger.Error(ex, "Auth gateway request failed for {0} {1}", context.Request.HttpMethod, context.Request.Url.AbsolutePath);
                WriteError(context, 500, "gateway_error", "Auth service unavailable.");
            }
        }

        private void HandleCreateAccount(HttpListenerContext context)
        {
            CreateGameAccountRequest request;
            try
            {
                request = ReadJson<CreateGameAccountRequest>(context.Request);
            }
            catch (Exception)
            {
                WriteError(context, 400, "invalid_json", "Invalid request.");
                return;
            }

            var login = request == null ? null : request.Login == null ? null : request.Login.Trim();
            var nickname = request == null ? null : request.Nickname == null ? null : request.Nickname.Trim();
            var password = request == null ? null : request.Password;
            var email = request == null ? null : request.Email == null ? string.Empty : request.Email.Trim();

            if (!IsValidIdentifier(login) || !IsValidIdentifier(nickname) || !IsValidPassword(password) || email.Length > 320)
            {
                WriteError(context, 400, "invalid_account", "Account data is invalid.");
                return;
            }

            lock (m_accountMutationLock)
            {
                var accountManager = AccountManager.Instance;
                if (accountManager.LoginExists(login))
                {
                    WriteError(context, 409, "login_taken", "Login is already used.");
                    return;
                }

                if (accountManager.NicknameExists(nickname))
                {
                    WriteError(context, 409, "nickname_taken", "Nickname is already used.");
                    return;
                }

                var account = new Account
                {
                    Login = login,
                    Nickname = nickname,
                    PasswordHash = PasswordHasher.Hash(password),
                    Email = email,
                    Lang = "fr",
                    SecretQuestion = string.Empty,
                    SecretAnswer = string.Empty,
                    Role = 1,
                    IsJailed = false,
                    IsBanned = false,
                    CreationDate = DateTime.Now,
                    AvailableBreeds = AccountManager.AvailableBreeds,
                };

                if (!accountManager.CreateAccount(account))
                {
                    WriteError(context, 409, "account_taken", "Login or nickname is already used.");
                    return;
                }

                WriteJson(context, 201, new GatewayAccountResponse
                {
                    AccountId = account.Id,
                    Login = account.Login,
                    Nickname = account.Nickname,
                });
            }
        }

        private void HandlePasswordReset(HttpListenerContext context, int accountId)
        {
            PasswordResetRequest request;
            try
            {
                request = ReadJson<PasswordResetRequest>(context.Request);
            }
            catch (Exception)
            {
                WriteError(context, 400, "invalid_json", "Invalid request.");
                return;
            }

            var password = request == null ? null : request.Password;
            if (!IsValidPassword(password))
            {
                WriteError(context, 400, "invalid_password", "Password is invalid.");
                return;
            }

            lock (m_accountMutationLock)
            {
                var accountManager = AccountManager.Instance;
                var account = accountManager.FindAccountById(accountId);
                if (account == null)
                {
                    WriteError(context, 404, "account_not_found", "Account not found.");
                    return;
                }

                account.PasswordHash = PasswordHasher.Hash(password);
                accountManager.Database.Update(account);
            }

            WriteJson(context, 200, new GatewayResponse { Status = "ok" });
        }

        private void HandleStatusUpdate(HttpListenerContext context, int accountId)
        {
            StatusUpdateRequest request;
            try
            {
                request = ReadJson<StatusUpdateRequest>(context.Request);
            }
            catch (Exception)
            {
                WriteError(context, 400, "invalid_json", "Invalid request.");
                return;
            }

            var status = request == null || request.Status == null
                ? null
                : request.Status.Trim().ToLowerInvariant();
            if (status != "active" && status != "banned" && status != "disabled")
            {
                WriteError(context, 400, "invalid_status", "Status is invalid.");
                return;
            }

            lock (m_accountMutationLock)
            {
                var accountManager = AccountManager.Instance;
                var account = accountManager.FindAccountById(accountId);
                if (account == null)
                {
                    WriteError(context, 404, "account_not_found", "Account not found.");
                    return;
                }

                account.IsBanned = status != "active";
                account.BanEndDate = null;
                account.BanReason = status == "banned"
                    ? "Banned from Solofus website."
                    : status == "disabled" ? "Disabled from Solofus website." : null;
                accountManager.Database.Update(account);
            }

            WriteJson(context, 200, new GatewayResponse { Status = "ok" });
        }

        private void HandleEmailUpdate(HttpListenerContext context, int accountId)
        {
            EmailUpdateRequest request;
            try
            {
                request = ReadJson<EmailUpdateRequest>(context.Request);
            }
            catch (Exception)
            {
                WriteError(context, 400, "invalid_json", "Invalid request.");
                return;
            }

            var email = request == null || request.Email == null ? null : request.Email.Trim();
            if (!IsValidEmail(email))
            {
                WriteError(context, 400, "invalid_email", "Email is invalid.");
                return;
            }

            lock (m_accountMutationLock)
            {
                var accountManager = AccountManager.Instance;
                var account = accountManager.FindAccountById(accountId);
                if (account == null)
                {
                    WriteError(context, 404, "account_not_found", "Account not found.");
                    return;
                }

                account.Email = email;
                accountManager.Database.Update(account);
            }

            WriteJson(context, 200, new GatewayResponse { Status = "ok" });
        }

        private void HandleRoleRead(HttpListenerContext context, int accountId)
        {
            lock (m_accountMutationLock)
            {
                var account = AccountManager.Instance.FindAccountById(accountId);
                if (account == null)
                {
                    WriteError(context, 404, "account_not_found", "Account not found.");
                    return;
                }

                WriteJson(context, 200, new RoleResponse { Role = account.Role });
            }
        }

        private void HandleRoleUpdate(HttpListenerContext context, int accountId)
        {
            RoleUpdateRequest request;
            try
            {
                request = ReadJson<RoleUpdateRequest>(context.Request);
            }
            catch (Exception)
            {
                WriteError(context, 400, "invalid_json", "Invalid request.");
                return;
            }

            var role = request == null ? 0 : request.Role;
            if (!IsValidGameRole(role))
            {
                WriteError(context, 400, "invalid_role", "Role is invalid.");
                return;
            }

            lock (m_accountMutationLock)
            {
                var accountManager = AccountManager.Instance;
                var account = accountManager.FindAccountById(accountId);
                if (account == null)
                {
                    WriteError(context, 404, "account_not_found", "Account not found.");
                    return;
                }

                account.Role = role;
                accountManager.Database.Update(account);
            }

            WriteJson(context, 200, new RoleResponse { Role = role });
        }

        private static bool TryParseAccountAction(string path, out int accountId, out string action)
        {
            accountId = 0;
            action = null;
            var parts = path.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length != 4 ||
                !string.Equals(parts[0], "v1", StringComparison.Ordinal) ||
                !string.Equals(parts[1], "accounts", StringComparison.Ordinal) ||
                !int.TryParse(parts[2], out accountId) ||
                accountId < 1)
                return false;

            action = parts[3].ToLowerInvariant();
            return true;
        }

        private bool IsAuthorized(HttpListenerRequest request)
        {
            var header = request.Headers["Authorization"];
            if (string.IsNullOrEmpty(header) || !header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
                return false;

            var supplied = header.Substring("Bearer ".Length).Trim();
            return FixedTimeEquals(supplied, m_secret);
        }

        private static bool IsValidIdentifier(string value)
        {
            if (string.IsNullOrWhiteSpace(value) || value.Length > 64)
                return false;

            foreach (var character in value)
            {
                if (char.IsControl(character))
                    return false;
            }

            return true;
        }

        private static bool IsLoopbackHost(string host)
        {
            if (string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase))
                return true;

            IPAddress address;
            return IPAddress.TryParse(host, out address) && IPAddress.IsLoopback(address);
        }

        private static bool IsValidPassword(string value)
        {
            return !string.IsNullOrEmpty(value) && value.Length >= 12 && value.Length <= 128;
        }

        private static bool IsValidEmail(string value)
        {
            if (string.IsNullOrWhiteSpace(value) || value.Length > 320)
                return false;

            var separator = value.IndexOf('@');
            return separator > 0 && separator < value.Length - 1;
        }

        private static bool IsValidGameRole(int role)
        {
            return role >= (int)RoleEnum.Player && role <= (int)RoleEnum.Administrator;
        }

        private static T ReadJson<T>(HttpListenerRequest request)
        {
            if (request.ContentLength64 > MaxBodyLength)
                throw new InvalidDataException("Request body is too large.");

            using (var stream = new MemoryStream())
            {
                var buffer = new byte[4096];
                var total = 0;
                int read;
                while ((read = request.InputStream.Read(buffer, 0, buffer.Length)) > 0)
                {
                    total += read;
                    if (total > MaxBodyLength)
                        throw new InvalidDataException("Request body is too large.");
                    stream.Write(buffer, 0, read);
                }

                stream.Position = 0;
                var serializer = new DataContractJsonSerializer(typeof(T));
                return (T)serializer.ReadObject(stream);
            }
        }

        private static void WriteJson(HttpListenerContext context, int statusCode, object value)
        {
            var serializer = new DataContractJsonSerializer(value.GetType());
            byte[] body;
            using (var stream = new MemoryStream())
            {
                serializer.WriteObject(stream, value);
                body = stream.ToArray();
            }

            context.Response.StatusCode = statusCode;
            context.Response.ContentType = "application/json";
            context.Response.ContentEncoding = Encoding.UTF8;
            context.Response.ContentLength64 = body.Length;
            context.Response.OutputStream.Write(body, 0, body.Length);
            context.Response.Close();
        }

        private static void WriteError(HttpListenerContext context, int statusCode, string code, string message)
        {
            WriteJson(context, statusCode, new GatewayErrorResponse { Code = code, Message = message });
        }

        private static bool FixedTimeEquals(string left, string right)
        {
            if (left == null || right == null)
                return false;

            var difference = left.Length ^ right.Length;
            var length = Math.Min(left.Length, right.Length);
            for (var index = 0; index < length; index++)
                difference |= left[index] ^ right[index];

            return difference == 0;
        }

        [DataContract]
        private sealed class CreateGameAccountRequest
        {
            [DataMember(Name = "login")]
            public string Login { get; set; }

            [DataMember(Name = "password")]
            public string Password { get; set; }

            [DataMember(Name = "nickname")]
            public string Nickname { get; set; }

            [DataMember(Name = "email")]
            public string Email { get; set; }
        }

        [DataContract]
        private sealed class PasswordResetRequest
        {
            [DataMember(Name = "password")]
            public string Password { get; set; }
        }

        [DataContract]
        private sealed class StatusUpdateRequest
        {
            [DataMember(Name = "status")]
            public string Status { get; set; }
        }

        [DataContract]
        private sealed class EmailUpdateRequest
        {
            [DataMember(Name = "email")]
            public string Email { get; set; }
        }

        [DataContract]
        private sealed class RoleUpdateRequest
        {
            [DataMember(Name = "role")]
            public int Role { get; set; }
        }

        [DataContract]
        private sealed class GatewayResponse
        {
            [DataMember(Name = "status")]
            public string Status { get; set; }
        }

        [DataContract]
        private sealed class RoleResponse
        {
            [DataMember(Name = "role")]
            public int Role { get; set; }
        }

        [DataContract]
        private sealed class GatewayAccountResponse
        {
            [DataMember(Name = "accountId")]
            public int AccountId { get; set; }

            [DataMember(Name = "login")]
            public string Login { get; set; }

            [DataMember(Name = "nickname")]
            public string Nickname { get; set; }
        }

        [DataContract]
        private sealed class GatewayErrorResponse
        {
            [DataMember(Name = "error")]
            public string Code { get; set; }

            [DataMember(Name = "message")]
            public string Message { get; set; }
        }
    }
}
