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
        public bool HasPolicyStackMods { get; }
        public bool HasExternalPolicyOrTaxOverhaul { get; }
        public bool HasDistrictsMod { get; }
        public bool HasWeatherVisualMods { get; }
        public bool HasRoadToolsMods { get; }
        public bool HasResearchTree { get; }
        public bool HasRuralIndustries { get; }
        public bool HasMixedZones { get; }
        public string SummaryLine { get; }

        public PlaysetStatus(
            IReadOnlyList<DetectedModInfo> detectedMods,
            bool hasEconomyStackMods,
            bool hasMeridian,
            bool hasUiStackMods,
            bool hasStatecraft,
            bool hasCivicPulse,
            string summaryLine,
            bool hasPolicyStackMods = false,
            bool hasExternalPolicyOrTaxOverhaul = false,
            bool hasDistrictsMod = false,
            bool hasWeatherVisualMods = false,
            bool hasRoadToolsMods = false,
            bool hasResearchTree = false,
            bool hasRuralIndustries = false,
            bool hasMixedZones = false)
        {
            DetectedMods = detectedMods;
            HasEconomyStackMods = hasEconomyStackMods;
            HasMeridian = hasMeridian;
            HasUiStackMods = hasUiStackMods;
            HasStatecraft = hasStatecraft;
            HasCivicPulse = hasCivicPulse;
            HasPolicyStackMods = hasPolicyStackMods;
            HasExternalPolicyOrTaxOverhaul = hasExternalPolicyOrTaxOverhaul;
            HasDistrictsMod = hasDistrictsMod;
            HasWeatherVisualMods = hasWeatherVisualMods;
            HasRoadToolsMods = hasRoadToolsMods;
            HasResearchTree = hasResearchTree;
            HasRuralIndustries = hasRuralIndustries;
            HasMixedZones = hasMixedZones;
            SummaryLine = summaryLine;
        }

        public bool HasModKey(string key)
        {
            if (string.IsNullOrWhiteSpace(key))
            {
                return false;
            }

            for (int i = 0; i < DetectedMods.Count; i++)
            {
                if (string.Equals(DetectedMods[i].Id, key, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>
    /// Scans loaded AppDomain assemblies for known CSM Workshop &amp; companion mods so Optimality Suite
    /// can report soft-compatible Harmony stacking, auto-yield overlapping visuals/multipliers, and
    /// coordinate UI/bounds behavior.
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
            public bool IsPolicyStack { get; }
            public bool IsTaxOrBudgetOverhaul { get; }
            public bool IsDistrictsMod { get; }
            public bool IsWeatherVisual { get; }
            public bool IsRoadTools { get; }
            public bool IsResearchTree { get; }
            public bool IsRuralIndustries { get; }
            public bool IsMixedZones { get; }

            public KnownModSignature(
                string key,
                string displayName,
                string[] assemblyTokens,
                bool isEconomyStack = false,
                bool isMeridian = false,
                bool isUiStack = false,
                bool isPolicyStack = false,
                bool isTaxOrBudgetOverhaul = false,
                bool isDistrictsMod = false,
                bool isWeatherVisual = false,
                bool isRoadTools = false,
                bool isResearchTree = false,
                bool isRuralIndustries = false,
                bool isMixedZones = false)
            {
                Key = key;
                DisplayName = displayName;
                AssemblyTokens = assemblyTokens;
                IsEconomyStack = isEconomyStack;
                IsMeridian = isMeridian;
                IsUiStack = isUiStack;
                IsPolicyStack = isPolicyStack;
                IsTaxOrBudgetOverhaul = isTaxOrBudgetOverhaul;
                IsDistrictsMod = isDistrictsMod;
                IsWeatherVisual = isWeatherVisual;
                IsRoadTools = isRoadTools;
                IsResearchTree = isResearchTree;
                IsRuralIndustries = isRuralIndustries;
                IsMixedZones = isMixedZones;
            }
        }

        private static readonly KnownModSignature[] KnownMods = new KnownModSignature[]
        {
            // Economy & budget overhauls
            new KnownModSignature("CSMFairBudget", "CSM Fair Budget", new[] { "CSMFairBudget", "FairBudget" }, isEconomyStack: true, isTaxOrBudgetOverhaul: true),
            new KnownModSignature("CSMSmartGrowth", "CSM Smart Growth", new[] { "CSMSmartGrowth", "SmartGrowth" }, isEconomyStack: true),
            new KnownModSignature("EconomyTuning", "Economy Tuning", new[] { "EconomyTuning" }, isEconomyStack: true, isTaxOrBudgetOverhaul: true),
            new KnownModSignature("CitystateLandValueFix", "Citystate Land Value Fix", new[] { "CitystateLandValueFix", "LandValueFix" }, isEconomyStack: true),

            // Government, policies & districts
            new KnownModSignature("TransitionalGovernment", "Transitional Government", new[] { "TransitionalGovernment" }, isPolicyStack: true, isTaxOrBudgetOverhaul: true),
            new KnownModSignature("CivicCharter", "Civic Charter", new[] { "CivicCharter" }, isPolicyStack: true, isTaxOrBudgetOverhaul: true),
            new KnownModSignature("CityAdministration", "City Administration", new[] { "CityAdmin", "CityAdministration" }, isPolicyStack: true, isTaxOrBudgetOverhaul: true),
            new KnownModSignature("Districts", "Districts", new[] { "Districts" }, isDistrictsMod: true),

            // World, lighting & weather visuals
            new KnownModSignature("Meridian", "Meridian (Larger Maps & Day/Night)", new[] { "Meridian" }, isMeridian: true),
            new KnownModSignature("WeatherEffects", "Weather Effects", new[] { "WeatherEffects" }, isWeatherVisual: true),
            new KnownModSignature("Vibrancy", "Vibrancy", new[] { "Vibrancy" }, isWeatherVisual: true),

            // Urbanism, zoning, research & rural production
            new KnownModSignature("PlotPlus", "Plot+", new[] { "PlotPlus" }),
            new KnownModSignature("ResearchTree", "Research Tree", new[] { "ResearchTree" }, isResearchTree: true),
            new KnownModSignature("RuralIndustries", "Rural Industries", new[] { "RuralIndustries" }, isRuralIndustries: true),
            new KnownModSignature("MixedZones", "Mixed Zones", new[] { "MixedZone", "MixedZones" }, isMixedZones: true),
            new KnownModSignature("SportNeeds", "Sport Needs", new[] { "SportNeeds" }),

            // Road & traffic toolkits
            new KnownModSignature("Roadworks", "Roadworks", new[] { "RoadToolsPlus", "Roadworks" }, isRoadTools: true),
            new KnownModSignature("TrafficTools", "Traffic Tools", new[] { "TrafficTools" }, isRoadTools: true),

            // UI & framework utilities
            new KnownModSignature("FlatDarkUI", "Flat Dark / Modern UI", new[] { "FlatDarkUI", "ModernUI" }, isUiStack: true),
            new KnownModSignature("ModToolbarOrganizer", "Mod Toolbar Organizer", new[] { "ModToolbarOrganizer", "ToolbarOrganizer" }, isUiStack: true),
            new KnownModSignature("CsmCore", "CSM Core", new[] { "CsmCore", "CSMCore" }),
            new KnownModSignature("CSMHook", "CSM Hook", new[] { "CSMHook", "CsmHook" }),

            // Optimality Suite own code mods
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

            var entries = new List<KeyValuePair<string, string>>(assemblies.Length);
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

                string version = asmName?.Version != null ? asmName.Version.ToString(3) : "0.0.0";
                entries.Add(new KeyValuePair<string, string>(simpleName, version));
            }

            return DetectFromAssemblyEntries(entries);
        }

        public static PlaysetStatus DetectFromAssemblyNames(IEnumerable<string> assemblyNames)
        {
            if (assemblyNames == null)
            {
                return new PlaysetStatus(Array.Empty<DetectedModInfo>(), false, false, false, false, false, "Vanilla playset (0 companion mods detected)");
            }

            var entries = new List<KeyValuePair<string, string>>();
            foreach (string name in assemblyNames)
            {
                if (!string.IsNullOrWhiteSpace(name))
                {
                    entries.Add(new KeyValuePair<string, string>(name.Trim(), "1.0.0"));
                }
            }

            return DetectFromAssemblyEntries(entries);
        }

        private static PlaysetStatus DetectFromAssemblyEntries(IReadOnlyList<KeyValuePair<string, string>> entries)
        {
            var found = new List<DetectedModInfo>();
            var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool hasEconomy = false;
            bool hasMeridian = false;
            bool hasUi = false;
            bool hasStatecraft = false;
            bool hasCivicPulse = false;
            bool hasPolicyStack = false;
            bool hasExternalPolicyOrTaxOverhaul = false;
            bool hasDistricts = false;
            bool hasWeatherVisual = false;
            bool hasRoadTools = false;
            bool hasResearchTree = false;
            bool hasRuralIndustries = false;
            bool hasMixedZones = false;

            for (int i = 0; i < entries.Count; i++)
            {
                string simpleName = entries[i].Key;
                string version = entries[i].Value;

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
                    found.Add(new DetectedModInfo(sig.Key, sig.DisplayName, version, softCompatible: true));

                    if (sig.IsEconomyStack) hasEconomy = true;
                    if (sig.IsMeridian) hasMeridian = true;
                    if (sig.IsUiStack) hasUi = true;
                    if (sig.IsPolicyStack) hasPolicyStack = true;
                    if (sig.IsTaxOrBudgetOverhaul) hasExternalPolicyOrTaxOverhaul = true;
                    if (sig.IsDistrictsMod) hasDistricts = true;
                    if (sig.IsWeatherVisual) hasWeatherVisual = true;
                    if (sig.IsRoadTools) hasRoadTools = true;
                    if (sig.IsResearchTree) hasResearchTree = true;
                    if (sig.IsRuralIndustries) hasRuralIndustries = true;
                    if (sig.IsMixedZones) hasMixedZones = true;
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
                summary,
                hasPolicyStackMods: hasPolicyStack,
                hasExternalPolicyOrTaxOverhaul: hasExternalPolicyOrTaxOverhaul,
                hasDistrictsMod: hasDistricts,
                hasWeatherVisualMods: hasWeatherVisual,
                hasRoadToolsMods: hasRoadTools,
                hasResearchTree: hasResearchTree,
                hasRuralIndustries: hasRuralIndustries,
                hasMixedZones: hasMixedZones);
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
