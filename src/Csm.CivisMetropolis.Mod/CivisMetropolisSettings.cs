namespace Csm.CivisMetropolis.Mod
{
    /// <summary>
    /// Persisted mod settings stored via SGModSettings.Load / Save.
    /// </summary>
    public sealed class CivisMetropolisSettings
    {
        public bool EnableBudgetUpkeepCharge = true;
        public bool EnableAiAutonomy = true;
        public bool GodInfiniteSupply = false;
        public int DefaultLordAggressionPercent = 25;

        public bool ShowBordersOverlay = true;
        public bool ShowSupplyRoutesOverlay = true;
        public bool ShowRadarRingsOverlay = true;
        public bool ShowUnitsOverlay = true;

        public int MaxActiveVfxCap = 24;
        public float UnitLodDistanceMeters = 3500f;
    }
}
