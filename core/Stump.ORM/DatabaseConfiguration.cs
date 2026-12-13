using System;

namespace Stump.ORM
{
    [Serializable]
    public class DatabaseConfiguration
    {
        public DatabaseConfiguration()
        {
            SslMode = "None";
        }

        public DatabaseConfiguration(string host, string port, string user, string password, string dbName, string providerName)
        {
            Host = host;
            Port = port;
            User = user;
            Password = password;
            DbName = dbName;
            ProviderName = providerName;
            SslMode = "None";
        }

        public string User
        {
            get;
            set;
        }

        public string Password
        {
            get;
            set;
        }

        public string DbName
        {
            get;
            set;
        }

        public string Host
        {
            get;
            set;
        }

        public string Port
        {
            get;
            set;
        }

        public string ProviderName
        {
            get;
            set;
        }

        public string SslMode
        {
            get;
            set;
        }

        public string GetConnectionString()
        {
            var connectionString = string.Format("database={0};uid={1};password={2};server={3};port={4}", DbName, User, Password, Host, Port);
            connectionString += ";CharSet=utf8mb4";
            // MySQL 8 default auth (caching_sha2_password) requires either TLS
            // or an explicit RSA key retrieval when the password is not empty.
            // Local dev runs without TLS, so allow the key retrieval or every
            // non-empty credential fails with "Retrieval of the RSA public key
            // is not enabled for insecure connections".
            connectionString += ";AllowPublicKeyRetrieval=true";
            if (!string.IsNullOrWhiteSpace(SslMode))
                connectionString += ";SslMode=" + SslMode;
            return connectionString;
        }
    }
}
