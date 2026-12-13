using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using NLog;
using Stump.Core.Extensions;
using Stump.Core.Reflection;
using Stump.Server.AuthServer.Database;
using Stump.Server.AuthServer.Security;
using Stump.DofusProtocol.Messages;
using Stump.DofusProtocol.Messages.Custom;

namespace Stump.Server.AuthServer.Managers
{
    public class CredentialManager : Singleton<CredentialManager>
    {
         static readonly Logger logger = LogManager.GetCurrentClassLogger();

        private const string TransportKeyFile = "rsa_transport_key.xml";

        public CredentialManager()
        {
            m_salt = new Random().RandomString(32);
            m_rsa = LoadOrCreateTransportKey();
        }

        readonly string m_salt;
        readonly RSACryptoServiceProvider m_rsa;

        public string GetSalt() => m_salt;

        /// <summary>
        /// 2.73 client: the received key bytes are used as-is (SubjectPublicKeyInfo DER).
        /// </summary>
        public sbyte[] GetRSAPublicKey()
        {
            var parameters = m_rsa.ExportParameters(false);
            var spki = BuildSubjectPublicKeyInfo(parameters.Modulus, parameters.Exponent);
            return spki.Select(entry => (sbyte)entry).ToArray();
        }

        static RSACryptoServiceProvider LoadOrCreateTransportKey()
        {
            var path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, TransportKeyFile);

            if (File.Exists(path))
            {
                try
                {
                    var rsa = new RSACryptoServiceProvider(2048);
                    rsa.FromXmlString(File.ReadAllText(path));
                    return rsa;
                }
                catch (Exception ex)
                {
                    logger.Warn(ex, "Invalid RSA transport key file {0}, generating a new one", path);
                }
            }

            var fresh = new RSACryptoServiceProvider(2048);
            File.WriteAllText(path, fresh.ToXmlString(true));
            logger.Info("Generated new RSA transport key in {0}", path);
            return fresh;
        }

        static byte[] BuildSubjectPublicKeyInfo(byte[] modulus, byte[] exponent)
        {
            var rsaPublicKey = BuildDerSequence(BuildDerInteger(modulus), BuildDerInteger(exponent));
            var algorithmIdentifier = new byte[]
            {
                0x30, 0x0d, 0x06, 0x09, 0x2a, 0x86, 0x48, 0x86, 0xf7, 0x0d, 0x01, 0x01, 0x01, 0x05, 0x00
            };

            var bitStringContent = new byte[rsaPublicKey.Length + 1];
            bitStringContent[0] = 0x00;
            Buffer.BlockCopy(rsaPublicKey, 0, bitStringContent, 1, rsaPublicKey.Length);
            var bitString = WrapDer(0x03, bitStringContent);

            return BuildDerSequence(algorithmIdentifier, bitString);
        }

        static byte[] BuildDerSequence(params byte[][] parts)
        {
            var length = parts.Sum(entry => entry.Length);
            var content = new byte[length];
            var offset = 0;
            foreach (var part in parts)
            {
                Buffer.BlockCopy(part, 0, content, offset, part.Length);
                offset += part.Length;
            }

            return WrapDer(0x30, content);
        }

        static byte[] WrapDer(byte tag, byte[] content)
        {
            var headerLength = 1 + LengthByteCount(content.Length);
            var result = new byte[headerLength + content.Length];
            result[0] = tag;
            WriteDerLength(result, 1, content.Length);
            Buffer.BlockCopy(content, 0, result, headerLength, content.Length);
            return result;
        }

        static byte[] BuildDerInteger(byte[] value)
        {
            var firstNonZero = 0;
            while (firstNonZero < value.Length - 1 && value[firstNonZero] == 0)
                firstNonZero++;

            var content = new byte[value.Length - firstNonZero];
            Buffer.BlockCopy(value, firstNonZero, content, 0, content.Length);

            var needsLeadingZero = (content[0] & 0x80) != 0;
            var body = new byte[content.Length + (needsLeadingZero ? 1 : 0)];
            if (needsLeadingZero)
                body[0] = 0x00;
            Buffer.BlockCopy(content, 0, body, needsLeadingZero ? 1 : 0, content.Length);

            return WrapDer(0x02, body);
        }

        static int LengthByteCount(int length)
        {
            return length < 128 ? 1 : (length < 256 ? 2 : 3);
        }

        static void WriteDerLength(byte[] buffer, int offset, int length)
        {
            if (length < 128)
            {
                buffer[offset] = (byte)length;
            }
            else if (length < 256)
            {
                buffer[offset] = 0x81;
                buffer[offset + 1] = (byte)length;
            }
            else
            {
                buffer[offset] = 0x82;
                buffer[offset + 1] = (byte)(length >> 8);
                buffer[offset + 2] = (byte)length;
            }
        }

        /// <summary>
        /// 2.73 RSA credentials: raw salt bytes + 32 bytes AES key + [certificate] +
        /// login length byte + login bytes + password bytes, PKCS#1 v1.5 encrypted.
        /// </summary>
        public bool DecryptCredentials(out Account account, out byte[] aesKey, IdentificationMessage message)
        {
            aesKey = null;
            try
            {
                account = null;

                var credentials = message.Credentials.Select(entry => (byte)entry).ToArray();
                // hurlant RSA.publicEncrypt uses PKCS#1 v1.5 padding (fOAEp = false)
                var plain = m_rsa.Decrypt(credentials, false);

                var saltBytes = Encoding.UTF8.GetBytes(m_salt);
                if (plain.Length < saltBytes.Length + 32 + 1)
                    return false;

                for (var index = 0; index < saltBytes.Length; index++)
                {
                    if (plain[index] != saltBytes[index])
                        return false; // salt mismatch: client did not use our HelloConnect salt
                }

                if (message.UseCertificate)
                    return false; // SecureMode certificates are not supported

                var position = saltBytes.Length;
                aesKey = plain.Skip(position).Take(32).ToArray();
                position += 32;

                var loginLength = plain[position++];
                if (position + loginLength > plain.Length)
                    return false;

                var login = Encoding.UTF8.GetString(plain, position, loginLength);
                position += loginLength;

                var password = Encoding.UTF8.GetString(plain, position, plain.Length - position);

                logger.Info("RSA credentials decoded: login='{0}' ({1}B), password={2}B, saltMatch=true, aesKey={3}B", login, loginLength, password.Length, aesKey.Length);

                // "Change character" relogin: the client re-identifies with the ticket as token
                // (useLoginToken=true). The launcher's initial login also sets this flag but
                // sends the real password, so the token lookup must come first and fall back.
                if (message.UseLoginToken)
                {
                    var tokenAccount = AccountManager.Instance.FindAccountByReloginToken(password);
                    if (tokenAccount != null)
                    {
                        logger.Info("Authenticate: relogin token accepted for account '{0}'", tokenAccount.Login);
                        account = tokenAccount;
                        return true;
                    }
                }

                if (password.Length == 0)
                {
                    logger.Warn("RSA credentials: empty password (login='{0}', useLoginToken={1})", login, message.UseLoginToken);
                    return false;
                }

                return Authenticate(out account, login, password);
            }
            catch (Exception ex)
            {
                logger.Warn("RSA credentials decryption failed: {0}", ex.Message);
                account = null;
                aesKey = null;
                return false;
            }
        }

        public bool DecryptCredentials(out Account account, out byte[] aesKey, ClearIdentificationMessage message)
        {
            aesKey = null;
            try
            {
                account = null;

                var username = message.username;
                var password = message.password;

                return Authenticate(out account, username, password);
            }
            catch (Exception)
            {
                account = null;
                aesKey = null;
                return false;
            }
        }

        /// <summary>
        /// 2.73 ticket encryption: AES-256-CBC with NullPad, IV = first 16 bytes of the key.
        /// The client prepends the IV itself (decodeWithAES), so only the ciphertext is sent.
        /// </summary>
        public byte[] EncryptAes(byte[] key, byte[] data)
        {
            var padded = data.Length % 16 == 0 ? data : PadToBlock(data);

            using (var aes = Aes.Create())
            {
                aes.Key = key;
                aes.IV = key.Take(16).ToArray();
                aes.Mode = CipherMode.CBC;
                aes.Padding = PaddingMode.None;

                using (var encryptor = aes.CreateEncryptor())
                {
                    return encryptor.TransformFinalBlock(padded, 0, padded.Length);
                }
            }
        }

        static byte[] PadToBlock(byte[] data)
        {
            var paddedLength = (data.Length / 16 + 1) * 16;
            var padded = new byte[paddedLength];
            Buffer.BlockCopy(data, 0, padded, 0, data.Length);
            return padded;
        }

        static bool Authenticate(out Account account, string login, string password)
        {
            account = AccountManager.Instance.FindAccountByLogin(login);

            logger.Info("Authenticate: login='{0}' accountFound={1}", login, account != null);

            if (account == null)
                return false;

            var verify = PasswordHasher.Verify(password, account.PasswordHash);
            logger.Info("Authenticate: passwordVerify={0}, md5(password)={1}, storedHash={2}", verify, password.GetMD5(), account.PasswordHash);

            if (!verify)
                return false;

            if (PasswordHasher.NeedsUpgrade(account.PasswordHash))
            {
                try
                {
                    account.PasswordHash = PasswordHasher.Hash(password);
                    AccountManager.Instance.Database.Update(account);
                }
                catch (Exception ex)
                {
                    logger.Warn(ex, "Legacy password accepted but could not be upgraded for account {0}", account.Login);
                }
            }

            return true;
        }
    }
}
