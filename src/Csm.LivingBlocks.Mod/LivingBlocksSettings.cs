using System;
namespace Csm.LivingBlocks.Mod
{
    [Serializable]
    public sealed class LivingBlocksSettings
    {
        public bool EnableParcelExtensionEffects = true;
        public bool EnableNeighborhoodMaturityBonuses = true;
        public bool EnableUniversityRdAndMegaprojects = true;
        public bool EnableFiscalUpkeepAndTaxBonus = true;
        public int ResearchFundingBp = 10000;
    }
}