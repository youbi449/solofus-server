using System;
using System.Security.Cryptography;
using System.Text;
using Konscious.Security.Cryptography;
using Stump.Core.Extensions;

namespace Stump.Server.AuthServer.Security
{
    /// <summary>
    /// Hashes game passwords without changing the client authentication message.
    /// </summary>
    public static class PasswordHasher
    {
        private const string Prefix = "$argon2id$";
        private const int SaltSize = 16;
        private const int HashSize = 32;
        private const int MemorySize = 65536;
        private const int Iterations = 3;
        private const int DegreeOfParallelism = 2;

        public static string Hash(string password)
        {
            if (password == null)
                throw new ArgumentNullException("password");

            var salt = new byte[SaltSize];
            using (var random = RandomNumberGenerator.Create())
            {
                random.GetBytes(salt);
            }

            var digest = Derive(password, salt, MemorySize, Iterations, DegreeOfParallelism, HashSize);
            return string.Format(
                "{0}v=19$m={1},t={2},p={3}${4}${5}",
                Prefix,
                MemorySize,
                Iterations,
                DegreeOfParallelism,
                Convert.ToBase64String(salt),
                Convert.ToBase64String(digest));
        }

        public static bool Verify(string password, string encodedHash)
        {
            if (password == null || string.IsNullOrEmpty(encodedHash))
                return false;

            if (!IsArgon2Hash(encodedHash))
                return password.GetMD5() == encodedHash;

            string version;
            int memorySize;
            int iterations;
            int degreeOfParallelism;
            byte[] salt;
            byte[] expected;

            if (!TryParse(encodedHash, out version, out memorySize, out iterations, out degreeOfParallelism, out salt, out expected))
                return false;

            var actual = Derive(password, salt, memorySize, iterations, degreeOfParallelism, expected.Length);
            return FixedTimeEquals(actual, expected);
        }

        public static bool NeedsUpgrade(string encodedHash)
        {
            return !IsArgon2Hash(encodedHash);
        }

        public static bool IsArgon2Hash(string encodedHash)
        {
            return !string.IsNullOrEmpty(encodedHash) && encodedHash.StartsWith(Prefix, StringComparison.Ordinal);
        }

        private static byte[] Derive(string password, byte[] salt, int memorySize, int iterations, int degreeOfParallelism, int outputLength)
        {
            var argon2 = new Argon2id(Encoding.UTF8.GetBytes(password))
            {
                Salt = salt,
                MemorySize = memorySize,
                Iterations = iterations,
                DegreeOfParallelism = degreeOfParallelism,
            };

            return argon2.GetBytesAsync(outputLength).GetAwaiter().GetResult();
        }

        private static bool TryParse(
            string encodedHash,
            out string version,
            out int memorySize,
            out int iterations,
            out int degreeOfParallelism,
            out byte[] salt,
            out byte[] expected)
        {
            version = null;
            memorySize = 0;
            iterations = 0;
            degreeOfParallelism = 0;
            salt = null;
            expected = null;

            var parts = encodedHash.Split('$');
            if (parts.Length != 6 || !string.Equals(parts[1], "argon2id", StringComparison.Ordinal))
                return false;

            version = parts[2];
            if (!version.StartsWith("v=", StringComparison.Ordinal) || !int.TryParse(version.Substring(2), out var versionNumber) || versionNumber != 19)
                return false;

            foreach (var parameter in parts[3].Split(','))
            {
                var keyValue = parameter.Split('=');
                if (keyValue.Length != 2)
                    return false;

                int value;
                if (!int.TryParse(keyValue[1], out value))
                    return false;

                switch (keyValue[0])
                {
                    case "m":
                        memorySize = value;
                        break;
                    case "t":
                        iterations = value;
                        break;
                    case "p":
                        degreeOfParallelism = value;
                        break;
                    default:
                        return false;
                }
            }

            if (memorySize < 8192 || memorySize > 262144 || iterations < 1 || iterations > 10 || degreeOfParallelism < 1 || degreeOfParallelism > 8)
                return false;

            try
            {
                salt = Convert.FromBase64String(parts[4]);
                expected = Convert.FromBase64String(parts[5]);
            }
            catch (FormatException)
            {
                return false;
            }

            return salt.Length >= 8 && expected.Length >= 16 && expected.Length <= 64;
        }

        private static bool FixedTimeEquals(byte[] left, byte[] right)
        {
            if (left == null || right == null || left.Length != right.Length)
                return false;

            var difference = 0;
            for (var index = 0; index < left.Length; index++)
                difference |= left[index] ^ right[index];

            return difference == 0;
        }
    }
}
