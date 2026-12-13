namespace Stump.DofusProtocol.Types
{
    using System;
    using Stump.Core.IO;

    [Serializable]
    public class HouseInstanceInformations
    {
        public const short Id = 3219;
        public virtual short TypeId
        {
            get { return Id; }
        }
        public bool SecondHand { get; set; }
        public bool IsLocked { get; set; }
        public bool HasOwner { get; set; }
        public bool IsSaleLocked { get; set; }
        public bool IsAdminLocked { get; set; }
        public int InstanceId { get; set; }
        public AccountTagInformation OwnerTag { get; set; }
        public long Price { get; set; }

        public string OwnerName
        {
            get { return OwnerTag != null ? OwnerTag.Nickname : string.Empty; }
            set
            {
                if (OwnerTag == null)
                    OwnerTag = new AccountTagInformation();
                OwnerTag.Nickname = value ?? string.Empty;
                if (OwnerTag.TagNumber == null)
                    OwnerTag.TagNumber = string.Empty;
            }
        }

        public HouseInstanceInformations(bool secondHand, bool isLocked, bool isSaleLocked, int instanceId, string ownerName, long price)
            : this(secondHand, isLocked, !string.IsNullOrEmpty(ownerName), instanceId,
                new AccountTagInformation(ownerName ?? string.Empty, string.Empty), price, isSaleLocked, false)
        {
        }

        public HouseInstanceInformations(bool secondHand, bool isLocked, bool hasOwner, int instanceId, AccountTagInformation ownerTag, long price, bool isSaleLocked, bool isAdminLocked)
        {
            this.SecondHand = secondHand;
            this.IsLocked = isLocked;
            this.HasOwner = hasOwner;
            this.InstanceId = instanceId;
            this.OwnerTag = ownerTag ?? new AccountTagInformation(string.Empty, string.Empty);
            this.Price = price;
            this.IsSaleLocked = isSaleLocked;
            this.IsAdminLocked = isAdminLocked;
        }

        public HouseInstanceInformations() { }

        public virtual void Serialize(IDataWriter writer)
        {
            var flag = new byte();
            flag = BooleanByteWrapper.SetFlag(flag, 0, SecondHand);
            flag = BooleanByteWrapper.SetFlag(flag, 1, IsLocked);
            flag = BooleanByteWrapper.SetFlag(flag, 2, HasOwner);
            flag = BooleanByteWrapper.SetFlag(flag, 3, IsSaleLocked);
            flag = BooleanByteWrapper.SetFlag(flag, 4, IsAdminLocked);
            writer.WriteByte(flag);
            writer.WriteInt(InstanceId);
            if (OwnerTag == null)
                OwnerTag = new AccountTagInformation(string.Empty, string.Empty);
            OwnerTag.Serialize(writer);
            writer.WriteVarLong(Price);
        }

        public virtual void Deserialize(IDataReader reader)
        {
            var flag = reader.ReadByte();
            SecondHand = BooleanByteWrapper.GetFlag(flag, 0);
            IsLocked = BooleanByteWrapper.GetFlag(flag, 1);
            HasOwner = BooleanByteWrapper.GetFlag(flag, 2);
            IsSaleLocked = BooleanByteWrapper.GetFlag(flag, 3);
            IsAdminLocked = BooleanByteWrapper.GetFlag(flag, 4);
            InstanceId = reader.ReadInt();
            OwnerTag = new AccountTagInformation();
            OwnerTag.Deserialize(reader);
            Price = reader.ReadVarLong();
        }
    }
}
