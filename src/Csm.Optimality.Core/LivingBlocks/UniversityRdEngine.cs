using System;
using System.Collections.Generic;

namespace Csm.Optimality.Core.LivingBlocks
{
    public enum CivicTechId
    {
        SmartGrid = 0,
        BrTransit = 1,
        ModularPrefab = 2,
        AutomatedRecycling = 3,
        FintechDistrict = 4,
        DistrictGeothermal = 5,
        AutonomousFreight = 6,
        CivicDigitalTwin = 7,
        UrbanForestryCanopy = 8,
        BiotechHealthHub = 9,
        MicrogridStorage = 10,
        HighSpeedRegionalRail = 11
    }

    public enum MegaprojectId
    {
        WorldExpo = 0,
        GrandConservatory = 1,
        SovereignFinanceCenter = 2,
        OrbitalSpaceport = 3
    }

    public readonly struct CivicTechBonuses
    {
        public int PowerEfficiencyBp { get; }
        public int TransitEfficiencyBp { get; }
        public int ConstructionSavingsBp { get; }
        public int RecyclingBonusBp { get; }
        public int MaintenanceSavingsBp { get; }
        public int QoLBonusBp { get; }
        public int TaxYieldBonusBp { get; }
        public int TourismBonusBp { get; }
        public int PrestigeBonusBp { get; }

        public static CivicTechBonuses Zero => new CivicTechBonuses(0, 0, 0, 0, 0, 0, 0, 0, 0);

        public CivicTechBonuses(
            int powerEfficiencyBp,
            int transitEfficiencyBp,
            int constructionSavingsBp,
            int recyclingBonusBp,
            int maintenanceSavingsBp,
            int qolBonusBp,
            int taxYieldBonusBp,
            int tourismBonusBp,
            int prestigeBonusBp)
        {
            PowerEfficiencyBp = powerEfficiencyBp;
            TransitEfficiencyBp = transitEfficiencyBp;
            ConstructionSavingsBp = constructionSavingsBp;
            RecyclingBonusBp = recyclingBonusBp;
            MaintenanceSavingsBp = maintenanceSavingsBp;
            QoLBonusBp = qolBonusBp;
            TaxYieldBonusBp = taxYieldBonusBp;
            TourismBonusBp = tourismBonusBp;
            PrestigeBonusBp = prestigeBonusBp;
        }

        public static CivicTechBonuses operator +(CivicTechBonuses a, CivicTechBonuses b)
        {
            return new CivicTechBonuses(
                a.PowerEfficiencyBp + b.PowerEfficiencyBp,
                a.TransitEfficiencyBp + b.TransitEfficiencyBp,
                a.ConstructionSavingsBp + b.ConstructionSavingsBp,
                a.RecyclingBonusBp + b.RecyclingBonusBp,
                a.MaintenanceSavingsBp + b.MaintenanceSavingsBp,
                a.QoLBonusBp + b.QoLBonusBp,
                a.TaxYieldBonusBp + b.TaxYieldBonusBp,
                a.TourismBonusBp + b.TourismBonusBp,
                a.PrestigeBonusBp + b.PrestigeBonusBp);
        }
    }

    public sealed class CivicTechDefinition
    {
        public CivicTechId Id { get; }
        public string Key { get; }
        public string Name { get; }
        public string Description { get; }
        public long InnovationCost { get; }
        public long TreasuryGrantCostMinor { get; }
        public CivicTechId? Prerequisite { get; }
        public CivicTechBonuses Bonuses { get; }

        public CivicTechDefinition(
            CivicTechId id,
            string key,
            string name,
            string description,
            long innovationCost,
            long treasuryGrantCostMinor,
            CivicTechId? prerequisite,
            CivicTechBonuses bonuses)
        {
            Id = id;
            Key = key ?? throw new ArgumentNullException(nameof(key));
            Name = name ?? throw new ArgumentNullException(nameof(name));
            Description = description ?? throw new ArgumentNullException(nameof(description));
            InnovationCost = Math.Max(1L, innovationCost);
            TreasuryGrantCostMinor = Math.Max(0L, treasuryGrantCostMinor);
            Prerequisite = prerequisite;
            Bonuses = bonuses;
        }
    }

    public sealed class MegaprojectDefinition
    {
        public MegaprojectId Id { get; }
        public string Key { get; }
        public string Name { get; }
        public string Description { get; }
        public long TotalTreasuryCostMinor { get; }
        public long TotalMaterialsUnits { get; }
        public int TotalStages { get; }
        public CivicTechId RequiredTech { get; }
        public CivicTechBonuses CompletionBonuses { get; }

        public MegaprojectDefinition(
            MegaprojectId id,
            string key,
            string name,
            string description,
            long totalTreasuryCostMinor,
            long totalMaterialsUnits,
            int totalStages,
            CivicTechId requiredTech,
            CivicTechBonuses completionBonuses)
        {
            Id = id;
            Key = key ?? throw new ArgumentNullException(nameof(key));
            Name = name ?? throw new ArgumentNullException(nameof(name));
            Description = description ?? throw new ArgumentNullException(nameof(description));
            TotalTreasuryCostMinor = Math.Max(1L, totalTreasuryCostMinor);
            TotalMaterialsUnits = Math.Max(1L, totalMaterialsUnits);
            TotalStages = Math.Max(1, totalStages);
            RequiredTech = requiredTech;
            CompletionBonuses = completionBonuses;
        }
    }

    public sealed class MegaprojectProgress
    {
        public MegaprojectId Id { get; }
        public long TreasuryContributedMinor { get; internal set; }
        public long MaterialsContributedUnits { get; internal set; }
        public bool IsCompleted { get; internal set; }

        public MegaprojectProgress(
            MegaprojectId id,
            long treasuryContributedMinor = 0L,
            long materialsContributedUnits = 0L,
            bool isCompleted = false)
        {
            Id = id;
            TreasuryContributedMinor = Math.Max(0L, treasuryContributedMinor);
            MaterialsContributedUnits = Math.Max(0L, materialsContributedUnits);
            IsCompleted = isCompleted;
        }

        public int GetCompletionBp(MegaprojectDefinition def)
        {
            if (def == null) throw new ArgumentNullException(nameof(def));
            if (IsCompleted) return 10000;

            long treasuryBp = Math.Min(10000L, (TreasuryContributedMinor * 10000L) / def.TotalTreasuryCostMinor);
            long materialsBp = Math.Min(10000L, (MaterialsContributedUnits * 10000L) / def.TotalMaterialsUnits);
            return (int)((treasuryBp + materialsBp) / 2L);
        }

        public int GetCurrentStage(MegaprojectDefinition def)
        {
            if (def == null) throw new ArgumentNullException(nameof(def));
            if (IsCompleted) return def.TotalStages;
            int bp = GetCompletionBp(def);
            return (int)(((long)bp * def.TotalStages) / 10000L);
        }
    }

    public readonly struct ResearchTickInput
    {
        public int UniversityCount { get; }
        public int ResearchParkCount { get; }
        public int EducationBp { get; }
        public int ResearchFundingBp { get; }
        public int CoWorkingExtensionCount { get; }

        public ResearchTickInput(
            int universityCount,
            int researchParkCount,
            int educationBp,
            int researchFundingBp,
            int coWorkingExtensionCount = 0)
        {
            UniversityCount = Math.Max(0, universityCount);
            ResearchParkCount = Math.Max(0, researchParkCount);
            EducationBp = Math.Clamp(educationBp, 0, 10000);
            ResearchFundingBp = Math.Clamp(researchFundingBp, 0, 15000);
            CoWorkingExtensionCount = Math.Max(0, coWorkingExtensionCount);
        }
    }

    public sealed class ResearchTickResult
    {
        public long PointsGenerated { get; }
        public long TotalInnovationPoints { get; }
        public int ActiveTechCount { get; }
        public int CompletedMegaprojectCount { get; }

        public ResearchTickResult(
            long pointsGenerated,
            long totalInnovationPoints,
            int activeTechCount,
            int completedMegaprojectCount)
        {
            PointsGenerated = pointsGenerated;
            TotalInnovationPoints = totalInnovationPoints;
            ActiveTechCount = activeTechCount;
            CompletedMegaprojectCount = completedMegaprojectCount;
        }
    }

    /// <summary>
    /// Generates CivicInnovationPoints from universities and research parks to unlock 12 modern civic
    /// technologies and fund 4 endgame civic megaprojects as late-game treasury and material sinks.
    /// </summary>
    public sealed class UniversityRdEngine
    {
        private static readonly CivicTechDefinition[] Techs;
        private static readonly Dictionary<CivicTechId, CivicTechDefinition> TechById;
        private static readonly MegaprojectDefinition[] Megaprojects;
        private static readonly Dictionary<MegaprojectId, MegaprojectDefinition> MegaprojectById;

        static UniversityRdEngine()
        {
            Techs = new CivicTechDefinition[]
            {
                new CivicTechDefinition(
                    CivicTechId.SmartGrid, "smart_grid", "Smart Grid Metering",
                    "Automated load-shedding and bidirectional rooftop metering.",
                    innovationCost: 400, treasuryGrantCostMinor: 250_000_00L, prerequisite: null,
                    bonuses: new CivicTechBonuses(1200, 0, 0, 0, 300, 150, 0, 0, 100)),

                new CivicTechDefinition(
                    CivicTechId.BrTransit, "br_transit", "Bus Rapid Transit",
                    "Dedicated busways and signal priority corridors across major arterials.",
                    innovationCost: 450, treasuryGrantCostMinor: 300_000_00L, prerequisite: null,
                    bonuses: new CivicTechBonuses(0, 1600, 0, 0, 200, 300, 0, 150, 100)),

                new CivicTechDefinition(
                    CivicTechId.ModularPrefab, "modular_prefab", "Modular Prefab Construction",
                    "Factory-fabricated structural bays reducing construction material waste.",
                    innovationCost: 500, treasuryGrantCostMinor: 320_000_00L, prerequisite: null,
                    bonuses: new CivicTechBonuses(0, 0, 1500, 250, 350, 100, 0, 0, 100)),

                new CivicTechDefinition(
                    CivicTechId.AutomatedRecycling, "automated_recycling", "Automated Optical Recycling",
                    "High-purity robotic sorting maximizing circular raw-input recovery.",
                    innovationCost: 550, treasuryGrantCostMinor: 350_000_00L, prerequisite: null,
                    bonuses: new CivicTechBonuses(200, 0, 400, 1800, 200, 250, 0, 0, 150)),

                new CivicTechDefinition(
                    CivicTechId.FintechDistrict, "fintech_district", "Fintech & Clearing District",
                    "Modern financial clearing infrastructure boosting high-value commercial yields.",
                    innovationCost: 700, treasuryGrantCostMinor: 500_000_00L, prerequisite: null,
                    bonuses: new CivicTechBonuses(0, 150, 0, 0, 0, 100, 900, 200, 250)),

                new CivicTechDefinition(
                    CivicTechId.DistrictGeothermal, "district_geothermal", "District Geothermal Loops",
                    "Deep-bore municipal heating slashing winter utility load spikes.",
                    innovationCost: 750, treasuryGrantCostMinor: 550_000_00L, prerequisite: CivicTechId.SmartGrid,
                    bonuses: new CivicTechBonuses(1500, 0, 0, 0, 400, 350, 0, 0, 200)),

                new CivicTechDefinition(
                    CivicTechId.AutonomousFreight, "autonomous_freight", "Autonomous Night Freight",
                    "Scheduled off-peak freight platooning cutting arterial congestion delays.",
                    innovationCost: 850, treasuryGrantCostMinor: 600_000_00L, prerequisite: CivicTechId.BrTransit,
                    bonuses: new CivicTechBonuses(0, 1400, 500, 0, 300, 100, 250, 0, 200)),

                new CivicTechDefinition(
                    CivicTechId.CivicDigitalTwin, "civic_digital_twin", "Civic Digital Twin",
                    "Predictive road and utility sensor telemetry reducing structural decay.",
                    innovationCost: 900, treasuryGrantCostMinor: 650_000_00L, prerequisite: CivicTechId.SmartGrid,
                    bonuses: new CivicTechBonuses(500, 500, 300, 300, 1600, 200, 150, 0, 300)),

                new CivicTechDefinition(
                    CivicTechId.UrbanForestryCanopy, "urban_forestry_canopy", "Urban Forestry Canopy",
                    "Engineered sponge streets and shade corridors buffering heatwaves and floods.",
                    innovationCost: 600, treasuryGrantCostMinor: 380_000_00L, prerequisite: CivicTechId.AutomatedRecycling,
                    bonuses: new CivicTechBonuses(600, 100, 0, 300, 450, 650, 0, 250, 200)),

                new CivicTechDefinition(
                    CivicTechId.BiotechHealthHub, "biotech_health_hub", "Biotech Health Hub",
                    "Translational university medical centers elevating citywide civic health.",
                    innovationCost: 950, treasuryGrantCostMinor: 720_000_00L, prerequisite: CivicTechId.ModularPrefab,
                    bonuses: new CivicTechBonuses(0, 0, 0, 200, 200, 800, 350, 200, 350)),

                new CivicTechDefinition(
                    CivicTechId.MicrogridStorage, "microgrid_storage", "Utility-Scale Microgrid Storage",
                    "District battery banks absorbing weather-driven seasonal demand peaks.",
                    innovationCost: 1100, treasuryGrantCostMinor: 850_000_00L, prerequisite: CivicTechId.DistrictGeothermal,
                    bonuses: new CivicTechBonuses(1800, 0, 0, 0, 500, 250, 0, 0, 300)),

                new CivicTechDefinition(
                    CivicTechId.HighSpeedRegionalRail, "high_speed_regional_rail", "High-Speed Regional Rail",
                    "Intercity rail hub expanding commuter catchment and international tourism.",
                    innovationCost: 1200, treasuryGrantCostMinor: 950_000_00L, prerequisite: CivicTechId.BrTransit,
                    bonuses: new CivicTechBonuses(0, 1900, 0, 0, 200, 450, 400, 1200, 450))
            };

            TechById = new Dictionary<CivicTechId, CivicTechDefinition>(Techs.Length);
            for (int i = 0; i < Techs.Length; i++)
            {
                TechById[Techs[i].Id] = Techs[i];
            }

            Megaprojects = new MegaprojectDefinition[]
            {
                new MegaprojectDefinition(
                    MegaprojectId.WorldExpo,
                    "world_expo",
                    "World Civic Exposition Campus",
                    "Permanent international exhibition waterfront anchoring global tourism.",
                    totalTreasuryCostMinor: 25_000_000_00L,
                    totalMaterialsUnits: 40_000L,
                    totalStages: 4,
                    requiredTech: CivicTechId.HighSpeedRegionalRail,
                    completionBonuses: new CivicTechBonuses(0, 400, 0, 0, 0, 600, 450, 2200, 1500)),

                new MegaprojectDefinition(
                    MegaprojectId.GrandConservatory,
                    "grand_conservatory",
                    "Grand Ecological Conservatory",
                    "Climate-controlled botanical dome and urban hydrology research complex.",
                    totalTreasuryCostMinor: 18_000_000_00L,
                    totalMaterialsUnits: 30_000L,
                    totalStages: 4,
                    requiredTech: CivicTechId.UrbanForestryCanopy,
                    completionBonuses: new CivicTechBonuses(700, 0, 0, 600, 400, 1100, 150, 1100, 1200)),

                new MegaprojectDefinition(
                    MegaprojectId.SovereignFinanceCenter,
                    "sovereign_finance_center",
                    "Sovereign Global Finance Center",
                    "Supranational clearinghouse and sovereign innovation reserve tower.",
                    totalTreasuryCostMinor: 35_000_000_00L,
                    totalMaterialsUnits: 50_000L,
                    totalStages: 4,
                    requiredTech: CivicTechId.FintechDistrict,
                    completionBonuses: new CivicTechBonuses(0, 200, 0, 0, 200, 350, 1600, 800, 1800)),

                new MegaprojectDefinition(
                    MegaprojectId.OrbitalSpaceport,
                    "orbital_spaceport",
                    "Equatorial Orbital Spaceport",
                    "Ultimate endgame civic sink: reusable launch complex and aerospace industrial campus.",
                    totalTreasuryCostMinor: 60_000_000_00L,
                    totalMaterialsUnits: 90_000L,
                    totalStages: 5,
                    requiredTech: CivicTechId.MicrogridStorage,
                    completionBonuses: new CivicTechBonuses(400, 600, 600, 400, 400, 750, 1400, 1800, 2500))
            };

            MegaprojectById = new Dictionary<MegaprojectId, MegaprojectDefinition>(Megaprojects.Length);
            for (int i = 0; i < Megaprojects.Length; i++)
            {
                MegaprojectById[Megaprojects[i].Id] = Megaprojects[i];
            }
        }

        public static IReadOnlyList<CivicTechDefinition> TechCatalog => Techs;
        public static IReadOnlyList<MegaprojectDefinition> MegaprojectCatalog => Megaprojects;

        public static CivicTechDefinition GetTech(CivicTechId id)
        {
            if (TechById.TryGetValue(id, out CivicTechDefinition? def) && def != null)
            {
                return def;
            }

            throw new ArgumentOutOfRangeException(nameof(id));
        }

        public static MegaprojectDefinition GetMegaproject(MegaprojectId id)
        {
            if (MegaprojectById.TryGetValue(id, out MegaprojectDefinition? def) && def != null)
            {
                return def;
            }

            throw new ArgumentOutOfRangeException(nameof(id));
        }

        public ResearchTickResult StepMonth(LivingBlocksState state, ResearchTickInput input)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));

            // Base monthly innovation: 80/university + 120/research park + 6/coworking loft
            long basePoints =
                (long)input.UniversityCount * 80L +
                (long)input.ResearchParkCount * 120L +
                (long)input.CoWorkingExtensionCount * 6L;

            // Scale by education (50%..150% bp -> 5000..15000) and funding (0%..150% bp)
            long eduScaleBp = 5000L + input.EducationBp;
            long scaledByEdu = (basePoints * eduScaleBp) / 10000L;
            long generated = (scaledByEdu * input.ResearchFundingBp) / 10000L;

            state.CivicInnovationPoints += generated;
            state.LastMonthIndex++;

            return new ResearchTickResult(
                pointsGenerated: generated,
                totalInnovationPoints: state.CivicInnovationPoints,
                activeTechCount: state.UnlockedTechs.Count,
                completedMegaprojectCount: state.CountCompletedMegaprojects());
        }

        public bool TryUnlockTech(
            LivingBlocksState state,
            CivicTechId techId,
            ref long cityTreasuryMinor,
            out string? error)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));

            CivicTechDefinition def = GetTech(techId);

            if (state.UnlockedTechs.Contains(techId))
            {
                error = $"Technology '{def.Name}' is already unlocked.";
                return false;
            }

            if (def.Prerequisite.HasValue && !state.UnlockedTechs.Contains(def.Prerequisite.Value))
            {
                CivicTechDefinition prereq = GetTech(def.Prerequisite.Value);
                error = $"Prerequisite technology '{prereq.Name}' must be unlocked first.";
                return false;
            }

            if (state.CivicInnovationPoints < def.InnovationCost)
            {
                error = $"Insufficient CivicInnovationPoints ({state.CivicInnovationPoints} < {def.InnovationCost}).";
                return false;
            }

            if (cityTreasuryMinor < def.TreasuryGrantCostMinor)
            {
                error = $"Insufficient treasury for research grant ({cityTreasuryMinor} < {def.TreasuryGrantCostMinor}).";
                return false;
            }

            state.CivicInnovationPoints -= def.InnovationCost;
            cityTreasuryMinor -= def.TreasuryGrantCostMinor;
            state.UnlockedTechs.Add(techId);
            error = null;
            return true;
        }

        public bool TryContributeMegaproject(
            LivingBlocksState state,
            MegaprojectId projectId,
            long requestedTreasuryMinor,
            long requestedMaterialsUnits,
            ref long cityTreasuryMinor,
            ref long cityMaterialsUnits,
            out long actualTreasurySpentMinor,
            out long actualMaterialsSpentUnits,
            out string? error)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));

            actualTreasurySpentMinor = 0L;
            actualMaterialsSpentUnits = 0L;

            if (requestedTreasuryMinor < 0L || requestedMaterialsUnits < 0L)
            {
                error = "Megaproject contributions cannot be negative.";
                return false;
            }

            MegaprojectDefinition def = GetMegaproject(projectId);
            if (!state.UnlockedTechs.Contains(def.RequiredTech))
            {
                error = $"Megaproject '{def.Name}' requires unlocked tech '{GetTech(def.RequiredTech).Name}'.";
                return false;
            }

            MegaprojectProgress progress = state.GetOrCreateMegaprojectProgress(projectId);
            if (progress.IsCompleted)
            {
                error = $"Megaproject '{def.Name}' is already completed.";
                return false;
            }

            long remainingTreasury = Math.Max(0L, def.TotalTreasuryCostMinor - progress.TreasuryContributedMinor);
            long remainingMaterials = Math.Max(0L, def.TotalMaterialsUnits - progress.MaterialsContributedUnits);

            long spendTreasury = Math.Min(Math.Min(requestedTreasuryMinor, remainingTreasury), Math.Max(0L, cityTreasuryMinor));
            long spendMaterials = Math.Min(Math.Min(requestedMaterialsUnits, remainingMaterials), Math.Max(0L, cityMaterialsUnits));

            if (spendTreasury == 0L && spendMaterials == 0L)
            {
                error = "No eligible treasury or construction materials available to contribute.";
                return false;
            }

            cityTreasuryMinor -= spendTreasury;
            cityMaterialsUnits -= spendMaterials;
            progress.TreasuryContributedMinor += spendTreasury;
            progress.MaterialsContributedUnits += spendMaterials;

            if (progress.TreasuryContributedMinor >= def.TotalTreasuryCostMinor &&
                progress.MaterialsContributedUnits >= def.TotalMaterialsUnits)
            {
                progress.IsCompleted = true;
            }

            actualTreasurySpentMinor = spendTreasury;
            actualMaterialsSpentUnits = spendMaterials;
            error = null;
            return true;
        }

        public CivicTechBonuses AggregateBonuses(LivingBlocksState state)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));

            CivicTechBonuses total = CivicTechBonuses.Zero;
            foreach (CivicTechId techId in state.UnlockedTechs)
            {
                total = total + GetTech(techId).Bonuses;
            }

            foreach (KeyValuePair<MegaprojectId, MegaprojectProgress> kv in state.Megaprojects)
            {
                if (kv.Value.IsCompleted)
                {
                    total = total + GetMegaproject(kv.Key).CompletionBonuses;
                }
            }

            return total;
        }
    }
}
