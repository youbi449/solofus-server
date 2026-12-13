using System;
using Stump.DofusProtocol.D2oClasses.Tools.D2o;

namespace Stump.DofusProtocol.D2oClasses
{
    [D2OClass("EffectZone", "com.ankamagames.dofus.datacenter.spells")]
    [Serializable]
    public sealed class EffectZone : IDataObject, IIndexedData
    {
        public int id;
        public String rawDisplayZone;
        public Boolean isDefaultPreviewZoneHidden;
        public String casterMask;
        public String rawActivationZone;
        public String activationMask;

        int IIndexedData.Id
        {
            get { return id; }
        }
    }
}
