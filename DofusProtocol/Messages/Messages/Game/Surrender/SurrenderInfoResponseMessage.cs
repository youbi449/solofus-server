namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class SurrenderInfoResponseMessage : Message
    {
        public const uint Id = 99;
        public override uint MessageId
        {
            get { return Id; }
        }
        public bool HasSanction { get; set; }
        public SurrenderResponse SurrenderResponse { get; set; }
        public SurrenderVoteResponse SurrenderVoteResponse { get; set; }

        public SurrenderInfoResponseMessage(bool hasSanction, SurrenderResponse surrenderResponse, SurrenderVoteResponse surrenderVoteResponse)
        {
            this.HasSanction = hasSanction;
            this.SurrenderResponse = surrenderResponse;
            this.SurrenderVoteResponse = surrenderVoteResponse;
        }

        public SurrenderInfoResponseMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteBoolean(HasSanction);
            var _surrenderResponse = SurrenderResponse ?? new SurrenderResponse();
            writer.WriteShort(_surrenderResponse.TypeId);
            _surrenderResponse.Serialize(writer);
            var _surrenderVoteResponse = SurrenderVoteResponse ?? new SurrenderVoteResponse();
            writer.WriteShort(_surrenderVoteResponse.TypeId);
            _surrenderVoteResponse.Serialize(writer);
        }

        public override void Deserialize(IDataReader reader)
        {
            HasSanction = reader.ReadBoolean();
            SurrenderResponse = ProtocolTypeManager.GetInstance<SurrenderResponse>(reader.ReadShort());
            SurrenderResponse.Deserialize(reader);
            SurrenderVoteResponse = ProtocolTypeManager.GetInstance<SurrenderVoteResponse>(reader.ReadShort());
            SurrenderVoteResponse.Deserialize(reader);
        }
    }
}
