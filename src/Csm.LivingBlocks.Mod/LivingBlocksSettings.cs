using System;

namespace Csm.LivingBlocks.Mod
{
    [Serializable]
    public sealed class LivingBlocksSettings
    {
        public bool ShowWorldOverlays = true;
        public bool AutoApplyStyleRulesOnLotBuilt = true;
        public bool EnableMaturityStyleGate = true;
        public bool SampleTerrainSlope = true;
        public bool StampCourtyardPropsOnCommit = true;
        public int MaxSlopePercent = 18;
        public int SelectedPresetIndex = 0;
        public int DefaultStampRotationDeg = 0;
    }
}
