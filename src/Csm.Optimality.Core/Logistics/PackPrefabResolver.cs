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
            { 20, "era_river_timber_quay" },
            { 26, "era_steam_rail_depot" }
        };

        public static bool IsDlc1Slot(int slot) => slot >= FirstSlot && slot <= LastSlot;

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

            if (eraHintsLoaded && EraPropHints.TryGetValue(slot, out string? hint) && hint != null && Contains(loadedPropIds, hint))
            {
                return new PackPrefabBinding(slot, hint, true);
            }

            string baseline = BaselinePropIdFor(slot);
            return Contains(loadedPropIds, baseline)
                ? new PackPrefabBinding(slot, baseline)
                : new PackPrefabBinding(slot, string.Empty);
        }

        /// <summary>Ordinal, case-sensitive membership test. Callers normalize ids before resolution.</summary>
        private static bool Contains(IReadOnlyCollection<string> ids, string target)
        {
            if (string.IsNullOrEmpty(target))
            {
                return false;
            }

            foreach (string id in ids)
            {
                if (string.Equals(id, target, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
