namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class SocialApplicationInformation
    {
        public const short Id = 4014;
        public virtual short TypeId
        {
            get { return Id; }
        }
        public ApplicationPlayerInformation PlayerInfo { get; set; }
        public string ApplyText { get; set; }
        public double CreationDate { get; set; }

        public SocialApplicationInformation(ApplicationPlayerInformation playerInfo, string applyText, double creationDate)
        {
            this.PlayerInfo = playerInfo;
            this.ApplyText = applyText;
            this.CreationDate = creationDate;
        }

        public SocialApplicationInformation() { }

        public virtual void Serialize(IDataWriter writer)
        {
            (PlayerInfo ?? new ApplicationPlayerInformation()).Serialize(writer);
            writer.WriteUTF(ApplyText ?? "");
            writer.WriteDouble(CreationDate);
        }

        public virtual void Deserialize(IDataReader reader)
        {
            PlayerInfo = new ApplicationPlayerInformation();
            PlayerInfo.Deserialize(reader);
            ApplyText = reader.ReadUTF();
            CreationDate = reader.ReadDouble();
        }
    }
}
