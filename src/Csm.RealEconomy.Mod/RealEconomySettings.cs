using System;
namespace Csm.RealEconomy.Mod
{
    [Serializable]
    public sealed class RealEconomySettings
    {
        public bool EnableFiscalBudgetPatch = true;
        public bool EnableSupplyChainEngine = true;
        public bool EnableCustomsAndGuestWorkers = true;
        public bool EnableInfrastructureLifelines = true;
        public bool PublishCausalAlertsToCivicPulse = true;
        public int PublicWorksFundingBp = 10000;
    }
}