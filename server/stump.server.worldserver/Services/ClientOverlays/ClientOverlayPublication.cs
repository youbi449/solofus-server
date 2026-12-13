using System;

namespace Stump.Server.WorldServer.Services.ClientOverlays
{
    public abstract class ClientOverlayPublication
    {
        internal abstract ClientOverlayPublicationKind Kind { get; }

        internal abstract string Json { get; }

        internal static ClientOverlayPublication GameData(string json)
        {
            return new SerializedClientOverlayPublication(ClientOverlayPublicationKind.GameData, json);
        }

        internal static ClientOverlayPublication I18n(string json)
        {
            return new SerializedClientOverlayPublication(ClientOverlayPublicationKind.I18n, json);
        }

        private sealed class SerializedClientOverlayPublication : ClientOverlayPublication
        {
            private readonly ClientOverlayPublicationKind m_kind;
            private readonly string m_json;

            public SerializedClientOverlayPublication(ClientOverlayPublicationKind kind, string json)
            {
                if (string.IsNullOrEmpty(json))
                    throw new ArgumentException("Overlay JSON is required.", nameof(json));

                m_kind = kind;
                m_json = json;
            }

            internal override ClientOverlayPublicationKind Kind
            {
                get { return m_kind; }
            }

            internal override string Json
            {
                get { return m_json; }
            }
        }
    }

    internal enum ClientOverlayPublicationKind
    {
        GameData,
        I18n
    }
}
