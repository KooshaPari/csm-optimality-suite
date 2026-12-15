using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using Csm.Optimality.Core.CivicPulse;

namespace Csm.Optimality.Shared
{
    public sealed class PlaysetStatus
    {
        public IReadOnlyList<DetectedModInfo> DetectedMods { get; }
        public bool HasEconomyStackMods { get; }
        public bool HasMeridian { get; }
        public bool HasUiStackMods { get; }
        public bool HasStatecraft { get; }
        public bool HasCivicPulse { get; }
        public string SummaryLine { get; }

        public PlaysetStatus(
            IReadOnlyList<DetectedModInfo> detectedMods,
            bool hasEconomyStackMods,
            bool hasMeridian,
            bool hasUiStackMods,
            bool hasStatecraft,
            bool hasCivicPulse,
            string summaryLine)
        {
            DetectedMods = detectedMods;
            HasEconomyStackMods = hasEconomyStackMods;
            HasMeridian = hasMeridian;
            HasUiStackMods = hasUiStackMods;
            HasStatecraft = hasStatecraft;
            HasCivicPulse = hasCivicPulse;
            SummaryLine = summaryLine;
        }
    }

    /// <summary>
    /// Scans loaded AppDomain assemblies for known CSM Workshop & companion mods so Optimality Suite
    /// can report soft-compatible Harmony stacking and coordinate UI/bounds behavior.
    /// </summary>
    public static class PlaysetDetector
    {
        private readonly struct KnownModSignature
        {
            public string Key { get; }
            public string DisplayName { get; }
            public string[] AssemblyTokens { get; }
            public bool IsEconomyStack { get; }
            public bool IsMeridian { get; }
            public bool IsUiStack { get; }

            public KnownModSignature(
                string key,
                string displayName,
                string[] assemblyTokens,
                bool isEconomyStack = false,
                bool isMeridian = false,
                bool isUiStack = false)
            {
                Key = key;
                DisplayName = displayName;
                AssemblyTokens = assemblyTokens;
                IsEconomyStack = isEconomyStack;
                IsMeridian = isMeridian;
                IsUiStack = isUiStack;
            }
        }

        private static readonly KnownModSignature[] KnownMods = new KnownModSignature[]
        {
            new KnownModSignature("CSMFairBudget", "CSM Fair Budget", new[] { "CSMFairBudget", "FairBudget" }, isEconomyStack: true),
            new KnownModSignature("CSMSmartGrowth", "CSM Smart Growth", new[] { "CSMSmartGrowth", "SmartGrowth" }, isEconomyStack: true),
            new KnownModSignature("EconomyTuning", "Economy Tuning", new[] { "EconomyTuning" }, isEconomyStack: true),
            new KnownModSignature("CitystateLandValueFix", "Citystate Land Value Fix", new[] { "CitystateLandValueFix", "LandValueFix" }, isEconomyStack: true),
            new KnownModSignature("Meridian", "Meridian (Larger Maps)", new[] { "Meridian" }, isMeridian: true),
            new KnownModSignature("FlatDarkUI", "Flat Dark / Modern UI", new[] { "FlatDarkUI", "ModernUI" }, isUiStack: true),
            new KnownModSignature("ModToolbarOrganizer", "Mod Toolbar Organizer", new[] { "ModToolbarOrganizer", "ToolbarOrganizer" }, isUiStack: true),
            new KnownModSignature("PlotPlus", "Plot+", new[] { "PlotPlus" }),
            new KnownModSignature("SportNeeds", "Sport Needs", new[] { "SportNeeds" }),
            new KnownModSignature("CsmCore", "CSM Core", new[] { "CsmCore", "CSMCore" }),
            new KnownModSignature("CSMHook", "CSM Hook", new[] { "CSMHook", "CsmHook" }),
            new KnownModSignature(ModBuildInfo.StatecraftAssemblyName, ModBuildInfo.StatecraftTitle, new[] { ModBuildInfo.StatecraftAssemblyName }),
            new KnownModSignature(ModBuildInfo.CivicPulseAssemblyName, ModBuildInfo.CivicPulseTitle, new[] { ModBuildInfo.CivicPulseAssemblyName }),
            new KnownModSignature(ModBuildInfo.LivingBlocksAssemblyName, ModBuildInfo.LivingBlocksTitle, new[] { ModBuildInfo.LivingBlocksAssemblyName }),
            new KnownModSignature(ModBuildInfo.RealEconomyAssemblyName, ModBuildInfo.RealEconomyTitle, new[] { ModBuildInfo.RealEconomyAssemblyName }),
            new KnownModSignature(ModBuildInfo.SignalControlAssemblyName, ModBuildInfo.SignalControlTitle, new[] { ModBuildInfo.SignalControlAssemblyName }),
            new KnownModSignature(ModBuildInfo.DynamicWorldAssemblyName, ModBuildInfo.DynamicWorldTitle, new[] { ModBuildInfo.DynamicWorldAssemblyName })
        };

        public static PlaysetStatus Detect()
        {
            Assembly[] assemblies;
            try
            {
                assemblies = AppDomain.CurrentDomain.GetAssemblies();
            }
            catch
            {
                return new PlaysetStatus(Array.Empty<DetectedModInfo>(), false, false, false, false, false, "Playset scan unavailable");
            }

            var found = new List<DetectedModInfo>();
            var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool hasEconomy = false;
            bool hasMeridian = false;
            bool hasUi = false;
            bool hasStatecraft = false;
            bool hasCivicPulse = false;

            for (int i = 0; i < assemblies.Length; i++)
            {
                AssemblyName? asmName = null;
                try
                {
                    asmName = assemblies[i].GetName();
                }
                catch
                {
                    continue;
                }

                string simpleName = asmName?.Name ?? string.Empty;
                if (simpleName.Length == 0)
                {
                    continue;
                }

                for (int k = 0; k < KnownMods.Length; k++)
                {
                    KnownModSignature sig = KnownMods[k];
                    if (seenIds.Contains(sig.Key))
                    {
                        continue;
                    }

                    if (!MatchesAnyToken(simpleName, sig.AssemblyTokens))
                    {
                        continue;
                    }

                    seenIds.Add(sig.Key);
                    string version = asmName?.Version != null ? asmName.Version.ToString(3) : "0.0.0";
                    found.Add(new DetectedModInfo(sig.Key, sig.DisplayName, version, softCompatible: true));

                    if (sig.IsEconomyStack) hasEconomy = true;
                    if (sig.IsMeridian) hasMeridian = true;
                    if (sig.IsUiStack) hasUi = true;
                    if (string.Equals(sig.Key, ModBuildInfo.StatecraftAssemblyName, StringComparison.OrdinalIgnoreCase)) hasStatecraft = true;
                    if (string.Equals(sig.Key, ModBuildInfo.CivicPulseAssemblyName, StringComparison.OrdinalIgnoreCase)) hasCivicPulse = true;
                }
            }

            string summary;
            if (found.Count == 0)
            {
                summary = "Vanilla playset (0 companion mods detected)";
            }
            else
            {
                var sb = new StringBuilder();
                sb.Append("Soft-stacking with ").Append(found.Count).Append(" mod(s): ");
                for (int i = 0; i < found.Count; i++)
                {
                    if (i > 0) sb.Append(", ");
                    sb.Append(found[i].Name);
                }

                summary = sb.ToString();
            }

            return new PlaysetStatus(
                Array.AsReadOnly(found.ToArray()),
                hasEconomy,
                hasMeridian,
                hasUi,
                hasStatecraft,
                hasCivicPulse,
                summary);
        }

        private static bool MatchesAnyToken(string assemblyName, string[] tokens)
        {
            for (int i = 0; i < tokens.Length; i++)
            {
                if (assemblyName.IndexOf(tokens[i], StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
