using System;
using System.Collections.Generic;
using Csm.Optimality.Core.Logistics;

namespace Csm.Optimality.Core.Statecraft
{
    /// <summary>
    /// Immutable result for a logical DLC 2 civic identity (27, 28, 30), not a physical ServiceType.
    /// <see cref="PropId"/> is the full verbatim registered content id from SGModManager.propIDs
    /// (e.g. "c5a70001e4b84d92a31c7f8e2b6d904a/civic_city_hall"), or
    /// <see cref="string.Empty"/> when the pack is absent and the vanilla cloned template must stay.
    /// </summary>
    public readonly struct StatecraftCivicPrefabBinding
    {
        public int Slot { get; }
        public string PropId { get; }
        public bool IsCustom => !string.IsNullOrEmpty(PropId);

        public StatecraftCivicPrefabBinding(int slot, string propId)
        {
            Slot = slot;
            PropId = propId ?? string.Empty;
        }
    }

    /// <summary>
    /// Pure C# 9 slot-to-prop mapping for DLC 2 Pack A civic landmark prefabs. No game types are
    /// referenced: the host (StatecraftServiceRegistrar) collects SGModManager.propIDs by verified
    /// exact-name reflection, filters with this resolver, and performs the defensive prefab lookup.
    /// Fallback is always the vanilla cloned service template when the pack is missing or disabled.
    /// </summary>
    public static class StatecraftCivicPrefabResolver
    {
        public const int FirstSlot = 27;
        public const int LastSlot = 30;
        public const int CityHallSlot = 27;
        public const int CentralBankSlot = 28;
        public const int CourthouseSlot = 30;
        public const int ConnectedCityReservedSlot = 29;

        public const string CityHallProp = "civic_city_hall";
        public const string CentralBankProp = "civic_central_bank";
        public const string CourthouseProp = "civic_courthouse";

        private static readonly string[] Dlc2PropIds =
        {
            CityHallProp,
            CentralBankProp,
            CourthouseProp
        };

        /// <summary>True only for logical DLC 2 identities (27, 28, 30). Physical allocation excludes both 29 and 30.</summary>
        public static bool IsDlc2Slot(int slot) =>
            slot == CityHallSlot || slot == CentralBankSlot || slot == CourthouseSlot;

        /// <summary>Returns the verified bare prop name for a DLC 2 slot, or empty for an invalid slot.</summary>
        public static string PropNameFor(int slot)
        {
            switch (slot)
            {
                case CityHallSlot: return CityHallProp;
                case CentralBankSlot: return CentralBankProp;
                case CourthouseSlot: return CourthouseProp;
                default: return string.Empty;
            }
        }

        /// <summary>Normalizes a raw SGModManager.propIDs entry into its bare verified prop name.</summary>
        public static string NormalizePropId(string? rawId) => PackPrefabResolver.NormalizePropId(rawId);

        /// <summary>True only for a verified DLC 2 Pack A civic prop name.</summary>
        public static bool IsKnownDlc2Prop(string normalizedId)
        {
            if (string.IsNullOrEmpty(normalizedId))
            {
                return false;
            }

            for (int i = 0; i < Dlc2PropIds.Length; i++)
            {
                if (string.Equals(Dlc2PropIds[i], normalizedId, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Resolves a slot against the loaded custom prop ids. Returns the full verbatim content id
        /// registered by SGModManager (ResolveProp requires the full id), never a bare name.
        /// </summary>
        public static StatecraftCivicPrefabBinding Resolve(int slot, IReadOnlyCollection<string>? loadedPropIds)
        {
            if (!IsDlc2Slot(slot) || loadedPropIds == null || loadedPropIds.Count == 0)
            {
                return new StatecraftCivicPrefabBinding(slot, string.Empty);
            }

            string target = PropNameFor(slot);
            foreach (string id in loadedPropIds)
            {
                if (id != null && string.Equals(NormalizePropId(id), target, StringComparison.Ordinal))
                {
                    return new StatecraftCivicPrefabBinding(slot, id);
                }
            }

            return new StatecraftCivicPrefabBinding(slot, string.Empty);
        }
    }
}
