namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class ActorRestrictionsInformations
    {
        public const short Id  = 9953;
        public virtual short TypeId
        {
            get { return Id; }
        }
        public bool CantBeAggressed { get; set; }
        public bool CantBeChallenged { get; set; }
        public bool CantTrade { get; set; }
        public bool CantBeAttackedByMutant { get; set; }
        public bool CantRun { get; set; }
        public bool ForceSlowWalk { get; set; }
        public bool CantMinimize { get; set; }
        public bool CantMove { get; set; }
        public bool CantAggress { get; set; }
        public bool CantChallenge { get; set; }
        public bool CantExchange { get; set; }
        public bool CantAttack { get; set; }
        public bool CantChat { get; set; }
        public bool CantBeMerchant { get; set; }
        public bool CantUseObject { get; set; }
        public bool CantUseTaxCollector { get; set; }
        public bool CantUseInteractive { get; set; }
        public bool CantSpeakToNPC { get; set; }
        public bool CantChangeZone { get; set; }
        public bool CantAttackMonster { get; set; }
        public bool CantWalk8Directions { get; set; }

        public ActorRestrictionsInformations(bool cantBeAggressed, bool cantBeChallenged, bool cantTrade, bool cantBeAttackedByMutant, bool cantRun, bool forceSlowWalk, bool cantMinimize, bool cantMove, bool cantAggress, bool cantChallenge, bool cantExchange, bool cantAttack, bool cantChat, bool cantBeMerchant, bool cantUseObject, bool cantUseTaxCollector, bool cantUseInteractive, bool cantSpeakToNPC, bool cantChangeZone, bool cantAttackMonster, bool cantWalk8Directions)
        {
            this.CantBeAggressed = cantBeAggressed;
            this.CantBeChallenged = cantBeChallenged;
            this.CantTrade = cantTrade;
            this.CantBeAttackedByMutant = cantBeAttackedByMutant;
            this.CantRun = cantRun;
            this.ForceSlowWalk = forceSlowWalk;
            this.CantMinimize = cantMinimize;
            this.CantMove = cantMove;
            this.CantAggress = cantAggress;
            this.CantChallenge = cantChallenge;
            this.CantExchange = cantExchange;
            this.CantAttack = cantAttack;
            this.CantChat = cantChat;
            this.CantBeMerchant = cantBeMerchant;
            this.CantUseObject = cantUseObject;
            this.CantUseTaxCollector = cantUseTaxCollector;
            this.CantUseInteractive = cantUseInteractive;
            this.CantSpeakToNPC = cantSpeakToNPC;
            this.CantChangeZone = cantChangeZone;
            this.CantAttackMonster = cantAttackMonster;
            this.CantWalk8Directions = cantWalk8Directions;
        }

        public ActorRestrictionsInformations() { }

        public virtual void Serialize(IDataWriter writer)
        {
            byte box0 = 0;
            box0 = BooleanByteWrapper.SetFlag(box0, 0, CantBeAggressed);
            box0 = BooleanByteWrapper.SetFlag(box0, 1, CantBeChallenged);
            box0 = BooleanByteWrapper.SetFlag(box0, 2, CantTrade);
            box0 = BooleanByteWrapper.SetFlag(box0, 3, CantBeAttackedByMutant);
            box0 = BooleanByteWrapper.SetFlag(box0, 4, CantRun);
            box0 = BooleanByteWrapper.SetFlag(box0, 5, ForceSlowWalk);
            box0 = BooleanByteWrapper.SetFlag(box0, 6, CantMinimize);
            box0 = BooleanByteWrapper.SetFlag(box0, 7, CantMove);
            writer.WriteByte(box0);
            byte box1 = 0;
            box1 = BooleanByteWrapper.SetFlag(box1, 0, CantAggress);
            box1 = BooleanByteWrapper.SetFlag(box1, 1, CantChallenge);
            box1 = BooleanByteWrapper.SetFlag(box1, 2, CantExchange);
            box1 = BooleanByteWrapper.SetFlag(box1, 3, CantAttack);
            box1 = BooleanByteWrapper.SetFlag(box1, 4, CantChat);
            box1 = BooleanByteWrapper.SetFlag(box1, 5, CantUseObject);
            box1 = BooleanByteWrapper.SetFlag(box1, 6, CantUseTaxCollector);
            box1 = BooleanByteWrapper.SetFlag(box1, 7, CantUseInteractive);
            writer.WriteByte(box1);
            byte box2 = 0;
            box2 = BooleanByteWrapper.SetFlag(box2, 0, CantSpeakToNPC);
            box2 = BooleanByteWrapper.SetFlag(box2, 1, CantChangeZone);
            box2 = BooleanByteWrapper.SetFlag(box2, 2, CantAttackMonster);
            writer.WriteByte(box2);
        }

        public virtual void Deserialize(IDataReader reader)
        {
            var box0 = reader.ReadByte();
            CantBeAggressed = BooleanByteWrapper.GetFlag(box0, 0);
            CantBeChallenged = BooleanByteWrapper.GetFlag(box0, 1);
            CantTrade = BooleanByteWrapper.GetFlag(box0, 2);
            CantBeAttackedByMutant = BooleanByteWrapper.GetFlag(box0, 3);
            CantRun = BooleanByteWrapper.GetFlag(box0, 4);
            ForceSlowWalk = BooleanByteWrapper.GetFlag(box0, 5);
            CantMinimize = BooleanByteWrapper.GetFlag(box0, 6);
            CantMove = BooleanByteWrapper.GetFlag(box0, 7);
            var box1 = reader.ReadByte();
            CantAggress = BooleanByteWrapper.GetFlag(box1, 0);
            CantChallenge = BooleanByteWrapper.GetFlag(box1, 1);
            CantExchange = BooleanByteWrapper.GetFlag(box1, 2);
            CantAttack = BooleanByteWrapper.GetFlag(box1, 3);
            CantChat = BooleanByteWrapper.GetFlag(box1, 4);
            CantUseObject = BooleanByteWrapper.GetFlag(box1, 5);
            CantUseTaxCollector = BooleanByteWrapper.GetFlag(box1, 6);
            CantUseInteractive = BooleanByteWrapper.GetFlag(box1, 7);
            var box2 = reader.ReadByte();
            CantSpeakToNPC = BooleanByteWrapper.GetFlag(box2, 0);
            CantChangeZone = BooleanByteWrapper.GetFlag(box2, 1);
            CantAttackMonster = BooleanByteWrapper.GetFlag(box2, 2);
        }

    }
}
