using System;

namespace Csm.Statecraft.Mod
{
    /// <summary>
    /// Persisted mod settings for CSM: Statecraft (serialized via Unity JsonUtility in SGModSettings).
    /// Fields are public non-properties so Unity JsonUtility serializes them cleanly.
    /// </summary>
    [Serializable]
    public sealed class StatecraftSettings
    {
        public bool EnablePolicyFiscalEffects = true;
        public bool YieldFlatTaxMultipliers = false;
        public bool HasExplicitYieldFlatTaxPreference = false;
        public bool EnableDemandAndMobilityEffects = true;
        public bool EnableUnrestAndStrikes = true;
        public bool EnableCensusPolicyDisplay = true;
        public bool EnableCitizenPoliticalVoice = true;
        public bool EnableElectionFireworks = true;
        public bool ShowDistrictOverlays = true;
    }
}
