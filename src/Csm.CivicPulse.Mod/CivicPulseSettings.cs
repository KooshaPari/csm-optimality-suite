using System;
using Csm.Optimality.Shared;

namespace Csm.CivicPulse.Mod
{
    /// <summary>
    /// Persisted mod settings for CSM: Civic Pulse (serialized via Unity JsonUtility in SGModSettings).
    /// </summary>
    [Serializable]
    public sealed class CivicPulseSettings
    {
        public bool EnableHttpMcpBridge = true;
        public int Port = ModBuildInfo.DefaultCivicPulsePort;
        public bool AllowHeadlineInjection = true;
        public float RefreshIntervalSeconds = 2.0f;
    }
}
