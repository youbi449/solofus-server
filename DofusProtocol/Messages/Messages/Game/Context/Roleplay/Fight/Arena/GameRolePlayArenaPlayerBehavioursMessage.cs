namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class GameRolePlayArenaPlayerBehavioursMessage : Message
    {
        public const uint Id = 1302;
        public override uint MessageId
        {
            get { return Id; }
        }
        public string[] Flags { get; set; }
        public string[] Sanctions { get; set; }
        public int BanDuration { get; set; }

        public GameRolePlayArenaPlayerBehavioursMessage(string[] flags, string[] sanctions, int banDuration)
        {
            this.Flags = flags;
            this.Sanctions = sanctions;
            this.BanDuration = banDuration;
        }

        public GameRolePlayArenaPlayerBehavioursMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteShort((short)(Flags ?? new string[0]).Length);
            foreach (var item in Flags ?? new string[0])
            {
                writer.WriteUTF(item);
            }
            writer.WriteShort((short)(Sanctions ?? new string[0]).Length);
            foreach (var item in Sanctions ?? new string[0])
            {
                writer.WriteUTF(item);
            }
            writer.WriteInt(BanDuration);
        }

        public override void Deserialize(IDataReader reader)
        {
            {
                var count = reader.ReadUShort();
                Flags = new string[count];
                for (var i = 0; i < count; i++)
                {
                    Flags[i] = reader.ReadUTF();
                }
            }
            {
                var count = reader.ReadUShort();
                Sanctions = new string[count];
                for (var i = 0; i < count; i++)
                {
                    Sanctions[i] = reader.ReadUTF();
                }
            }
            BanDuration = reader.ReadInt();
        }
    }
}
