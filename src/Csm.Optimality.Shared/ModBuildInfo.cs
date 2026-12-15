using System;
using System.Reflection;
namespace Csm.Optimality.Shared
{
    /// <summary>
    /// Suite-wide version, git build metadata, stable mod manifest identifiers, and shared protocol metadata.
    /// </summary>
    public static class ModBuildInfo
    {
        public const string SuiteName = "CSM Optimality Suite";
        public const string Version = "0.1.0";
        public const string Author = "KooshaPari";
        public const string GitSha = "5510aca";
        // Stable 32-lowercase-hex GUIDs (never change after initial release)
        public const string StatecraftModId = "9a4e7c12d83f4b6ea12f8c503e9d4b71";
        public const string StatecraftTitle = "CSM: Statecraft";
        public const string StatecraftAssemblyName = "CsmStatecraftMod";
        public const string CivicPulseModId = "7c31b5e94f2a48d69c0e6a1d5b8f2e43";
        public const string CivicPulseTitle = "CSM: Civic Pulse";
        public const string CivicPulseAssemblyName = "CsmCivicPulseMod";
        public const string LivingBlocksModId = "4f8c2a61b9e34d728a51c3e0d6b94f12";
        public const string LivingBlocksTitle = "CSM: Living Blocks";
        public const string LivingBlocksAssemblyName = "CsmLivingBlocksMod";
        public const string RealEconomyModId = "6d1a9e43c7b2458f9e20a4d8b3c17e54";
        public const string RealEconomyTitle = "CSM: Real Economy & Lifelines";
        public const string RealEconomyAssemblyName = "CsmRealEconomyMod";
        public const string SignalControlModId = "3b7e5f29a1d44c86b0f3e291c8a56d38";
        public const string SignalControlTitle = "CSM: Signal & Street Control";
        public const string SignalControlAssemblyName = "CsmSignalControlMod";
        public const string DynamicWorldModId = "8e2d4c75f0a94b13a6c8d519e4b27f96";
        public const string DynamicWorldTitle = "CSM: Dynamic World";
        public const string DynamicWorldAssemblyName = "CsmDynamicWorldMod";
        public const int DefaultCivicPulsePort = 18642;
        public const string McpProtocolVersion = "2024-11-05";
        public static string ResolveGitSha(Assembly? assembly)
        {
            try
            {
                AssemblyInformationalVersionAttribute? attr = assembly?.GetCustomAttribute<AssemblyInformationalVersionAttribute>();
                if (attr != null && !string.IsNullOrWhiteSpace(attr.InformationalVersion))
                {
                    int plus = attr.InformationalVersion.IndexOf('+');
                    if (plus >= 0 && plus + 1 < attr.InformationalVersion.Length)
                    {
                        string sha = attr.InformationalVersion.Substring(plus + 1).Trim();
                        if (sha.Length > 0)
                        {
                            return sha.Length > 10 ? sha.Substring(0, 10) : sha;
                        }
                    }
                }
            }
            catch
            {
                // Fall back to embedded suite SHA.
            }
            return GitSha;
        }
        public static string FormatMapSummary(LiveMapInfo map)
        {
            string scale = map.IsMeridianScale ? "Meridian Large" : "Vanilla";
            return $"Map Bounds: {map.WidthMeters:0}x{map.DepthMeters:0}m ({map.TerrainsPerRow}x{map.TerrainsPerRow} tiles, {scale}, X[{map.Bounds.MinX:0}..{map.Bounds.MaxX:0}], Z[{map.Bounds.MinZ:0}..{map.Bounds.MaxZ:0}])";
        }
    }
}