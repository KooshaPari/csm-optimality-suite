namespace Csm.StatecraftPulse.Mod
{
    public sealed class StatecraftPulseSettings
    {
        public bool EnableBuildBar { get; set; } = true;
        public bool EnableOverlay { get; set; } = true;
        public bool EnableNativeInspectors { get; set; } = true;
        public bool EnablePolicyFiscalEffects { get; set; } = true;
        public bool YieldFlatTaxMultipliers { get; set; } = false;
        public bool EnableCitizenPoliticalVoice { get; set; } = true;
        public bool EnableDiegeticVisuals { get; set; } = true;
        public bool EnableDynamicSeasonCurves { get; set; } = true;
        public bool EnableHdrpAtmosphereSync { get; set; } = true;
        public bool EnableBridgeServer { get; set; } = true;
        public int BridgePort { get; set; } = 18642;
        public bool AllowHeadlineInjection { get; set; } = true;
        public bool ShowDistrictOutlinesInOverlay { get; set; } = true;
    }
}
