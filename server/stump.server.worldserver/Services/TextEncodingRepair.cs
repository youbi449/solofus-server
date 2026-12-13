using System;
using System.Text;

namespace Stump.Server.WorldServer.Services
{
    public static class TextEncodingRepair
    {
        private static readonly Encoding Windows1252 = Encoding.GetEncoding(1252);
        private static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(false, true);

        public static string NormalizeVisibleText(string text)
        {
            if (string.IsNullOrEmpty(text))
                return text;

            var normalized = text;

            if (LooksLikeUtf8ReadAsWindows1252(normalized))
            {
                try
                {
                    normalized = StrictUtf8.GetString(Windows1252.GetBytes(normalized));
                }
                catch
                {
                    normalized = text;
                }
            }

            return normalized.Replace("\u00EF\u00BF\u00BD", "\u00E9").Replace("\uFFFD", "\u00E9");
        }

        private static bool LooksLikeUtf8ReadAsWindows1252(string text)
        {
            return text.IndexOf('\u00C3') >= 0 ||
                   text.IndexOf('\u00C2') >= 0 ||
                   text.IndexOf('\u00E2') >= 0;
        }
    }
}
