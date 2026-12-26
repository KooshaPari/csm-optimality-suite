using System;
using System.Collections.Generic;
using Csm.Optimality.Core.Logistics;

namespace Csm.Optimality.Core.Eras
{
    public enum EraProgressionMode { LegacyUnlocked = 0, EraCoupled = 1 }

    public enum EraCivicInstitution
    {
        VillageCouncil = 0,
        TownHall = 1,
        PublicSchool = 2,
        PublicHospital = 3,
        ResearchUniversity = 4
    }

    /// <summary>
    /// Immutable, internally consistent cross-mod progression contract. Legacy mode deliberately
    /// resolves to modern unlocks regardless of saved era, preserving existing cities.
    /// Style caps are historical EraId ceilings, not renderer-specific style identifiers.
    /// </summary>
    public sealed class EraProgressionSnapshot
    {
        public EraProgressionMode Mode { get; }
        public EraId ActiveEra { get; }
        public SettlementLevel SettlementLevel { get; }
        public IReadOnlyList<OutsideConnectionMode> UnlockedOutsideConnectionModes { get; }
        public IReadOnlyList<EraCivicInstitution> UnlockedCivicInstitutions { get; }
        public int DistrictMaturityTierCap { get; }
        public EraId DistrictStyleEraCap => ActiveEra;
        public bool RequiresNonMonetaryConstruction => Mode == EraProgressionMode.EraCoupled;

        public EraProgressionSnapshot(EraProgressionMode mode, EraId activeEra, SettlementLevel settlementLevel)
        {
            if (!Enum.IsDefined(typeof(EraProgressionMode), mode))
                throw new ArgumentOutOfRangeException(nameof(mode));
            Mode = mode;
            ActiveEra = mode == EraProgressionMode.LegacyUnlocked
                ? EraId.Era4_Contemporary : EraProgressionEngine.ClampEra((int)activeEra);
            SettlementLevel = mode == EraProgressionMode.LegacyUnlocked
                ? global::Csm.Optimality.Core.Eras.SettlementLevel.Megacity
                : EraProgressionEngine.ClampLevel((int)settlementLevel);
            // Normalize inconsistent save pairs without silently losing attained progression.
            EraId levelEra = EraProgressionEngine.EraForLevel(SettlementLevel);
            if (levelEra > ActiveEra) ActiveEra = levelEra;
            var floor = EraProgressionEngine.MinLevelForEra(ActiveEra);
            if (SettlementLevel < floor) SettlementLevel = floor;
            UnlockedOutsideConnectionModes = EraProgressionEngine.GetAllowedOutsideModes(ActiveEra);
            DistrictMaturityTierCap = (int)ActiveEra + 1;
            var institutions = new List<EraCivicInstitution>();
            foreach (EraCivicInstitution institution in Enum.GetValues(typeof(EraCivicInstitution)))
                if ((int)institution <= (int)ActiveEra) institutions.Add(institution);
            UnlockedCivicInstitutions = institutions.AsReadOnly();
        }

        public EraProgressionSnapshot Advance(int population, int maturityTier, int unlockedIndustriesCount)
        {
            var result = EraProgressionEngine.EvaluateEraAndLevel(
                ActiveEra, SettlementLevel, population, maturityTier, unlockedIndustriesCount);
            return new EraProgressionSnapshot(Mode, result.Era, result.Level);
        }

        public bool IsOutsideModeAllowed(OutsideConnectionMode mode) =>
            EraProgressionEngine.IsOutsideModeAllowed(ActiveEra, mode);

        public bool IsInstitutionAllowed(EraCivicInstitution institution) =>
            Enum.IsDefined(typeof(EraCivicInstitution), institution) && (int)institution <= (int)ActiveEra;

        public bool IsDistrictStyleAllowed(EraId styleEra) =>
            Enum.IsDefined(typeof(EraId), styleEra) && styleEra <= DistrictStyleEraCap;

        public int CapDistrictMaturityTier(int requestedTier) =>
            Math.Max(1, Math.Min(DistrictMaturityTierCap, requestedTier));

        public int GetMaxAllowedFloors(int maturityTier) => Mode == EraProgressionMode.LegacyUnlocked
            ? EraProgressionEngine.GetBackwardCompatibleMaxFloors(SettlementLevel)
            : EraProgressionEngine.GetMaxAllowedFloors(ActiveEra, SettlementLevel, maturityTier);

        /// <summary>Physical-only recipe. Legacy mode bypasses era construction requirements.</summary>
        public EraMaterialRequirement GetConstructionRecipe(int floors, bool isStarterBootstrap) =>
            RequiresNonMonetaryConstruction
                ? EraProgressionEngine.GetEraMaterialRequirement(ActiveEra, floors, isStarterBootstrap)
                : new EraMaterialRequirement(ActiveEra, Array.Empty<LogisticsGood>(), false, "Legacy unlocked");

        public static EraProgressionSnapshot LegacyUnlocked { get; } = new EraProgressionSnapshot(
            EraProgressionMode.LegacyUnlocked, EraId.Era4_Contemporary,
            global::Csm.Optimality.Core.Eras.SettlementLevel.Megacity);
    }
}
