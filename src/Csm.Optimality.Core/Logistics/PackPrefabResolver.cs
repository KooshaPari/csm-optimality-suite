using System;
using System.Collections.Generic;

namespace Csm.Optimality.Core.Logistics
{
    /// <summary>
    /// Immutable resolution result for one DLC 1 service slot (17..26).
    /// <see cref="PropId"/> is the verified custom prop content id from the Pack F/A prefab assets,
    /// or <see cref="string.Empty"/> when no loaded prefab is available and the vanilla clone must stay.
    /// </summary>
    public readonly struct PackPrefabBinding
    {
        public int Slot { get; }
        public string PropId { get; }
        public bool IsCustom => !string.IsNullOrEmpty(PropId);
        public bool IsEraPreferred { get; }

        public PackPrefabBinding(int slot, string propId, bool isEraPreferred = false)
        {
            Slot = slot;
            PropId = propId ?? string.Empty;
            IsEraPreferred = isEraPreferred && !string.IsNullOrEmpty(PropId);
        }
    }

    /// <summary>
    /// Pure C# 9 slot-to-prop-ID mapping and fallback resolver for Pack F/A custom prefab binding.
    /// No game types are referenced: the resolver only decides which verified content id a DLC 1 slot
    /// should bind to. The host (NativeServiceRegistrar) performs the defensive reflection binding and
    /// always keeps the vanilla cloned placeholder when the pack is absent or the prop is unresolved.
    ///
    /// Nine verified Pack F/A industry/civic props cover slots 17..25. Slot 26 is an era-capable flex
    /// slot: it stays on the vanilla placeholder unless an era hint prop is loaded. Two verified era
    /// prefabs act as hints: slot 20 prefers era_river_timber_quay over timber_yard; slot 26 prefers
    /// era_steam_rail_depot when the era pack is loaded.
    /// </summary>
    public static class PackPrefabResolver
    {
        public const int FirstSlot = 17;
        public const int LastSlot = 26;

        public const string EraRiverTimberQuay = "era_river_timber_quay";
        public const string EraSteamRailDepot = "era_steam_rail_depot";

        /// <summary>Verified prop content ids from assets/csm.pack.industry and assets/csm.civic.landmarks.</summary>
        private static readonly string[] Dlc1PropIds =
        {
            "concrete_plant",
            "brickworks",
            "steel_mill",
            "timber_yard",
            "grain_silo",
            "rail_freight_terminal",
            "district_heating_plant",
            "civic_logistics_hub",
            "civic_wte_plant"
        };

        /// <summary>Era hints: slot 20 prefers a river timber quay, slot 26 a steam rail depot.</summary>
        private static readonly Dictionary<int, string> EraPropHints = new Dictionary<int, string>
        {
            { 20, EraRiverTimberQuay },
            { 26, EraSteamRailDepot }
        };

        public static bool IsDlc1Slot(int slot) => slot >= FirstSlot && slot <= LastSlot;

        /// <summary>
        /// Normalizes one raw runtime content id from SGModManager.propIDs into the bare prop name
        /// used by this resolver. Verified CSM runtime formats (ilspycmd on Assembly-CSharp.dll):
        /// custom props register as SGModPackage.ContentID == "&lt;mod manifest id&gt;/&lt;item name&gt;"
        /// via SGModManager.AddProp; vanilla props are "sgiii:prop:&lt;name&gt;". Only custom ids are
        /// accepted here; vanilla ids and anything outside the verified known set are discarded.
        /// </summary>
        public static string NormalizePropId(string? rawId)
        {
            if (string.IsNullOrEmpty(rawId))
            {
                return string.Empty;
            }

            string id = rawId!;
            if (id.StartsWith("sgiii:", StringComparison.Ordinal))
            {
                return string.Empty;
            }

            int slash = id.LastIndexOf('/');
            return slash >= 0 ? id.Substring(slash + 1) : id;
        }

        /// <summary>True only for a verified DLC 1 baseline or era-hint prop name.</summary>
        public static bool IsKnownDlc1Prop(string normalizedId)
        {
            if (string.IsNullOrEmpty(normalizedId))
            {
                return false;
            }

            for (int i = 0; i < Dlc1PropIds.Length; i++)
            {
                if (string.Equals(Dlc1PropIds[i], normalizedId, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return string.Equals(EraRiverTimberQuay, normalizedId, StringComparison.Ordinal)
                || string.Equals(EraSteamRailDepot, normalizedId, StringComparison.Ordinal);
        }

        /// <summary>True when an era-hint prefab is present in the verified loaded prop set.</summary>
        public static bool HasEraHints(IReadOnlyCollection<string>? normalizedIds)
        {
            if (normalizedIds == null)
            {
                return false;
            }

            foreach (string id in normalizedIds)
            {
                string normalized = NormalizePropId(id);
                if (string.Equals(EraRiverTimberQuay, normalized, StringComparison.Ordinal)
                    || string.Equals(EraSteamRailDepot, normalized, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Returns the verified baseline prop id for a DLC 1 slot, or empty when the slot is out of
        /// range or is the era-only flex slot 26.
        /// </summary>
        public static string BaselinePropIdFor(int slot)
        {
            if (!IsDlc1Slot(slot) || slot == 26)
            {
                return string.Empty;
            }

            return Dlc1PropIds[slot - FirstSlot];
        }

        /// <summary>
        /// Resolves a slot against the set of currently loaded custom prop ids.
        /// When <paramref name="loadedPropIds"/> is null/empty the caller gets an explicit vanilla fallback.
        /// Era hints are only used when the hinted prop id is present in the loaded set; otherwise the
        /// verified baseline id is used when loaded, else vanilla fallback.
        /// </summary>
        public static PackPrefabBinding Resolve(
            int slot,
            IReadOnlyCollection<string>? loadedPropIds,
            bool eraHintsLoaded = false)
        {
            if (!IsDlc1Slot(slot))
            {
                return new PackPrefabBinding(slot, string.Empty);
            }

            if (loadedPropIds == null || loadedPropIds.Count == 0)
            {
                return new PackPrefabBinding(slot, string.Empty);
            }

            if (eraHintsLoaded && EraPropHints.TryGetValue(slot, out string? hint) && hint != null)
            {
                string eraId = FindLoaded(loadedPropIds, hint);
                if (!string.IsNullOrEmpty(eraId))
                {
                    return new PackPrefabBinding(slot, eraId, true);
                }
            }

            string baseline = BaselinePropIdFor(slot);
            string baselineId = FindLoaded(loadedPropIds, baseline);
            return !string.IsNullOrEmpty(baselineId)
                ? new PackPrefabBinding(slot, baselineId)
                : new PackPrefabBinding(slot, string.Empty);
        }

        /// <summary>
        /// Finds the loaded entry whose normalized prop name equals <paramref name="target"/>.
        /// Returns the entry verbatim so the runtime host can bind with the exact content id CSM
        /// registered (e.g. "&lt;mod manifest id&gt;/concrete_plant"); bare test ids pass through.
        /// </summary>
        private static string FindLoaded(IReadOnlyCollection<string> ids, string target)
        {
            if (string.IsNullOrEmpty(target))
            {
                return string.Empty;
            }

            foreach (string id in ids)
            {
                if (string.Equals(NormalizePropId(id), target, StringComparison.Ordinal))
                {
                    return id ?? string.Empty;
                }
            }

            return string.Empty;
        }
    }
}
