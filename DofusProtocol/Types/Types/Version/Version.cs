namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class Version
    {
        // Dofus 2.73 wire format: major, minor, code, build, buildType (was major, minor, release, revision, patch, buildType in 2.51)
        public const short Id  = 580;
        public virtual short TypeId
        {
            get { return Id; }
        }
        public sbyte Major { get; set; }
        public sbyte Minor { get; set; }
        public sbyte Code { get; set; }
        public int Build { get; set; }
        public sbyte BuildType { get; set; }

        public Version(sbyte major, sbyte minor, sbyte code, int build, sbyte buildType)
        {
            this.Major = major;
            this.Minor = minor;
            this.Code = code;
            this.Build = build;
            this.BuildType = buildType;
        }

        public Version() { }

        public virtual void Serialize(IDataWriter writer)
        {
            writer.WriteSByte(Major);
            writer.WriteSByte(Minor);
            writer.WriteSByte(Code);
            writer.WriteInt(Build);
            writer.WriteSByte(BuildType);
        }

        public virtual void Deserialize(IDataReader reader)
        {
            Major = reader.ReadSByte();
            Minor = reader.ReadSByte();
            Code = reader.ReadSByte();
            Build = reader.ReadInt();
            BuildType = reader.ReadSByte();
        }

    }
}
