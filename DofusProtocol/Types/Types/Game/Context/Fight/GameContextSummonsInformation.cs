namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class GameContextSummonsInformation
    {
        public const short Id = 5419;
        public virtual short TypeId
        {
            get { return Id; }
        }
        public SpawnInformation SpawnInformation { get; set; }
        public byte Wave { get; set; }
        public EntityLook Look { get; set; }
        public GameFightCharacteristics Stats { get; set; }
        public GameContextBasicSpawnInformation[] Summons { get; set; }

        public GameContextSummonsInformation(SpawnInformation spawnInformation, byte wave, EntityLook look, GameFightCharacteristics stats, GameContextBasicSpawnInformation[] summons)
        {
            this.SpawnInformation = spawnInformation;
            this.Wave = wave;
            this.Look = look;
            this.Stats = stats;
            this.Summons = summons;
        }

        public GameContextSummonsInformation() { }

        public virtual void Serialize(IDataWriter writer)
        {
            var _spawnInformation = SpawnInformation ?? new SpawnInformation();
            writer.WriteShort(_spawnInformation.TypeId);
            _spawnInformation.Serialize(writer);
            writer.WriteByte(Wave);
            (Look ?? new EntityLook()).Serialize(writer);
            var _stats = Stats ?? new GameFightCharacteristics();
            writer.WriteShort(_stats.TypeId);
            _stats.Serialize(writer);
            writer.WriteShort((short)(Summons ?? new GameContextBasicSpawnInformation[0]).Length);
            foreach (var item in Summons ?? new GameContextBasicSpawnInformation[0])
            {
                writer.WriteShort(item.TypeId);
                item.Serialize(writer);
            }
        }

        public virtual void Deserialize(IDataReader reader)
        {
            SpawnInformation = ProtocolTypeManager.GetInstance<SpawnInformation>(reader.ReadShort());
            SpawnInformation.Deserialize(reader);
            Wave = reader.ReadByte();
            Look = new EntityLook();
            Look.Deserialize(reader);
            Stats = ProtocolTypeManager.GetInstance<GameFightCharacteristics>(reader.ReadShort());
            Stats.Deserialize(reader);
            {
                var count = reader.ReadUShort();
                Summons = new GameContextBasicSpawnInformation[count];
                for (var i = 0; i < count; i++)
                {
                    Summons[i] = ProtocolTypeManager.GetInstance<GameContextBasicSpawnInformation>(reader.ReadShort());
                    Summons[i].Deserialize(reader);
                }
            }
        }
    }
}
