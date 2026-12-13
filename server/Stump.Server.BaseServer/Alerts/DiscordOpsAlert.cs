using System;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using NLog;

namespace Stump.Server.BaseServer.Alerts
{
    public static class DiscordOpsAlert
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
        private static readonly TimeSpan ThrottleWindow = TimeSpan.FromSeconds(60);
        private static readonly HttpClient HttpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };

        private static string m_webhookUrl = string.Empty;

        public static void Configure(string webhookUrl)
        {
            m_webhookUrl = webhookUrl ?? string.Empty;
        }

        public static void NotifyForcedDisconnect(string serverName, string clientLabel, string messageName, Exception ex)
        {
            if (string.IsNullOrWhiteSpace(m_webhookUrl) || ex == null)
                return;

            var key = string.Format("{0}|{1}|{2}",
                serverName ?? string.Empty,
                ex.GetType().FullName ?? string.Empty,
                messageName ?? string.Empty);

            if (!DiscordOpsAlertThrottle.ShouldNotify(key, ThrottleWindow, DateTime.UtcNow))
                return;

            var content = BuildContent(serverName, clientLabel, messageName, ex);
            Task.Run(() => SendAsync(content));
        }

        private static string BuildContent(string serverName, string clientLabel, string messageName, Exception ex)
        {
            var details = Truncate(ex.ToString(), 500);
            return string.Format(
                "**Solofus handler anomaly** ({0:u})\nServer: `{1}`\nClient: `{2}`\nHandler: `{3}`\nException: `{4}`\n```{5}```",
                DateTime.UtcNow,
                Safe(serverName),
                Safe(clientLabel),
                Safe(messageName),
                Safe(ex.GetType().FullName),
                Safe(details));
        }

        private static async Task SendAsync(string content)
        {
            try
            {
                var payload = "{\"content\":\"" + EscapeJson(content) + "\"}";
                using (var request = new HttpRequestMessage(HttpMethod.Post, m_webhookUrl))
                {
                    request.Content = new StringContent(payload, Encoding.UTF8, "application/json");
                    using (var response = await HttpClient.SendAsync(request).ConfigureAwait(false))
                    {
                        if (!response.IsSuccessStatusCode)
                            Logger.Warn("Discord ops alert failed with HTTP {0}", (int)response.StatusCode);
                    }
                }
            }
            catch (Exception sendError)
            {
                Logger.Error(sendError, "Discord ops alert delivery failed");
            }
        }

        private static string Safe(string value)
        {
            if (string.IsNullOrEmpty(value))
                return "unknown";

            return value.Replace("`", "'");
        }

        private static string Truncate(string value, int maxLength)
        {
            if (string.IsNullOrEmpty(value) || value.Length <= maxLength)
                return value ?? string.Empty;

            return value.Substring(0, maxLength) + "...";
        }

        private static string EscapeJson(string value)
        {
            if (string.IsNullOrEmpty(value))
                return string.Empty;

            var builder = new StringBuilder(value.Length + 16);
            foreach (var character in value)
            {
                switch (character)
                {
                    case '\\':
                        builder.Append("\\\\");
                        break;
                    case '"':
                        builder.Append("\\\"");
                        break;
                    case '\n':
                        builder.Append("\\n");
                        break;
                    case '\r':
                        builder.Append("\\r");
                        break;
                    case '\t':
                        builder.Append("\\t");
                        break;
                    default:
                        builder.Append(character);
                        break;
                }
            }

            return builder.ToString();
        }
    }
}
