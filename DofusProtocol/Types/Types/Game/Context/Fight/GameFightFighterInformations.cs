using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Stump.Core.IO;
namespace Stump.DofusProtocol.Types
{
    public class GameFightFighterInformations : GameContextActorInformations
    {
        public new const short Id = 5601;
        public sbyte TeamId;
        public sbyte Wave;
        public bool Alive;
        public GameFightMinimalStats Stats;
        public IEnumerable<ushort> PreviousPositions;
        public override short TypeId
        {
            get { return Id; }
        }
        public GameFightFighterInformations() { }
        public GameFightFighterInformations(double contextualId, EntityLook look, EntityDispositionInformations disposition,
            sbyte teamId, sbyte wave, bool alive, GameFightMinimalStats stats, IEnumerable<ushort> previousPositions) :
            base(contextualId, look, disposition)
        {
            this.ContextualId = contextualId;
            this.Look = look;
            this.Disposition = disposition;
            this.TeamId = teamId;
            this.Wave = wave;
            this.Alive = alive;
            this.Stats = stats;
            this.PreviousPositions = previousPositions;
        }
        public override void Serialize(IDataWriter writer)
        {
            base.Serialize(writer);
            var spawnInfo = new GameContextBasicSpawnInformation(
                TeamId,
                Alive,
                new GameContextActorPositionInformations(ContextualId, Disposition));
            spawnInfo.Serialize(writer);
            writer.WriteSByte(this.Wave);
            var fightStats = GameFightCharacteristics.FromMinimal(Stats);
            writer.WriteShort(fightStats.TypeId);
            fightStats.Serialize(writer);
            var previous = PreviousPositions ?? new ushort[0];
            writer.WriteShort((short)previous.Count());
            foreach (var objectToSend in previous)
            {
                writer.WriteVarUShort(objectToSend);
            }
        }
        public override void Deserialize(IDataReader reader)
        {
            base.Deserialize(reader);
            var spawnInfo = new GameContextBasicSpawnInformation();
            spawnInfo.Deserialize(reader);
            TeamId = spawnInfo.TeamId;
            Alive = spawnInfo.Alive;
            Wave = reader.ReadSByte();
            var fightStats = ProtocolTypeManager.GetInstance<GameFightCharacteristics>(reader.ReadShort());
            fightStats.Deserialize(reader);
            Stats = fightStats.ToMinimal();
            var previousPositionsCount = reader.ReadUShort();
            var previousPositions_ = new ushort[previousPositionsCount];
            for (var previousPositionsIndex = 0; previousPositionsIndex < previousPositionsCount; previousPositionsIndex++)
            {
                previousPositions_[previousPositionsIndex] = reader.ReadVarUShort();
            }
            PreviousPositions = previousPositions_;
        }
    }
}