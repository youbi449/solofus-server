namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using System.Collections.Generic;
    using Stump.Core.IO;

    [Serializable]
    public class BreachBranchesMessage : Message
    {
        public const uint Id = 1486;
        public override uint MessageId
        {
            get { return Id; }
        }
        public ExtendedBreachBranch[] Branches { get; set; }

        public BreachBranchesMessage(ExtendedBreachBranch[] branches)
        {
            this.Branches = branches;
        }

        public BreachBranchesMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteShort((short)Branches.Count());
            for (var branchesIndex = 0; branchesIndex < Branches.Count(); branchesIndex++)
            {
                var objectToSend = Branches[branchesIndex];
                writer.WriteShort(objectToSend.TypeId);
                objectToSend.Serialize(writer);
            }
        }

        public override void Deserialize(IDataReader reader)
        {
            var branchesCount = reader.ReadUShort();
            Branches = new ExtendedBreachBranch[branchesCount];
            for (var branchesIndex = 0; branchesIndex < branchesCount; branchesIndex++)
            {
                var objectToAdd = ProtocolTypeManager.GetInstance<ExtendedBreachBranch>(reader.ReadShort());
                objectToAdd.Deserialize(reader);
                Branches[branchesIndex] = objectToAdd;
            }
        }

    }
}
