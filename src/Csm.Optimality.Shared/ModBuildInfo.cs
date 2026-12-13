namespace Csm.Optimality.Shared
{
    /// <summary>
    /// Suite-wide version, stable mod manifest identifiers, and shared protocol metadata.
    /// </summary>
    public static class ModBuildInfo
    {
        public const string SuiteName = "CSM Optimality Suite";
        public const string Version = "0.1.0";
        public const string Author = "KooshaPari";

        // Stable 32-lowercase-hex GUIDs (never change after initial release)
        public const string StatecraftModId = "9a4e7c12d83f4b6ea12f8c503e9d4b71";
        public const string StatecraftTitle = "CSM: Statecraft";
        public const string StatecraftAssemblyName = "CsmStatecraftMod";

        public const string CivicPulseModId = "7c31b5e94f2a48d69c0e6a1d5b8f2e43";
        public const string CivicPulseTitle = "CSM: Civic Pulse";
        public const string CivicPulseAssemblyName = "CsmCivicPulseMod";

        public const int DefaultCivicPulsePort = 18642;
        public const string McpProtocolVersion = "2024-11-05";
    }
}
