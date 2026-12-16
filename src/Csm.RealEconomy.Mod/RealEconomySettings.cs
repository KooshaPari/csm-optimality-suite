using System;

namespace Csm.RealEconomy.Mod
{
    [Serializable]
    public sealed class RealEconomySettings
    {
        public bool EnableFiscalBudgetPatch = true;
        public bool EnableLogisticsProduction = true;
        public bool EnableBorderCustomsTrade = true;
        public bool EnableAntHillAgents = true;
        public bool Enable3DVehicleMeshes = true;
        public bool ShowResourceDepositOverlay = true;
        public bool ShowSupplyRouteOverlay = true;
        public bool ShowSelectedAgentPathOverlay = true;
        public bool ShowShortageMarkersOverlay = true;
        public bool EnableInfrastructureLifelines = true;
        public bool PublishCausalAlertsToCivicPulse = true;
        public int DefaultImportTariffBp = 1200;
        public int DefaultGuestWorkerQuota = 250;
        public int PublicWorksFundingBp = 10000;
    }
}
