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

        /// <summary>
        /// DLC 3 era progression floor cap. Default false so existing saves keep the original maturity-only
        /// cap (8F below Tier 3); when true, floor caps intersect the era and settlement-level ceiling.
        /// </summary>
        public bool EnableErasProgression = false;

        /// <summary>Player-selectable starting era (0..4). Default 4 = Contemporary.</summary>
        public int StartingEra = 4;
    }
}
