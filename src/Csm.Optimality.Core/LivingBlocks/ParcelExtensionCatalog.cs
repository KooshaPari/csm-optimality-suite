using System;
using System.Collections.Generic;

namespace Csm.Optimality.Core.LivingBlocks
{
    /// <summary>
    /// Five distinct neighborhood amenity categories required for multi-category tier maturity.
    /// Prevents flat land-value spamming from bypassing balanced urbanism.
    /// </summary>
    public enum AmenityCategory
    {
        DailyNeeds = 0,
        Mobility = 1,
        CivicHealth = 2,
        CultureThirdPlaces = 3,
        EnvironmentalQuality = 4
    }

    public enum ExtensionPlacement
    {
        GroundFloor = 0,
        Rooftop = 1,
        Yard = 2,
        InteriorLoft = 3
    }

    public enum ParcelExtensionType
    {
        AduAnnex = 0,
        CornerGrocer = 1,
        NeighborhoodCafe = 2,
        RooftopSolar = 3,
        CommunityGarden = 4,
        ArtisanWorkshop = 5,
        EvChargingBay = 6,
        MicroClinic = 7,
        CoWorkingLoft = 8,
        PocketCourtyard = 9
    }

    /// <summary>
    /// Additive integer basis-point effects conferred by one or more parcel extensions.
    /// Pure integer arithmetic; zero floating-point drift.
    /// </summary>
    public readonly struct ExtensionEffects
    {
        public int DensityBonusBp { get; }
        public int WalkabilityBp { get; }
        public int PowerOffsetBp { get; }
        public int QoLBp { get; }
        public int DailyNeedsBp { get; }
        public int MobilityBp { get; }
        public int CivicHealthBp { get; }
        public int CultureThirdPlacesBp { get; }
        public int EnvironmentalQualityBp { get; }

        public static ExtensionEffects Zero => new ExtensionEffects(0, 0, 0, 0, 0, 0, 0, 0, 0);

        public bool IsZero =>
            DensityBonusBp == 0 &&
            WalkabilityBp == 0 &&
            PowerOffsetBp == 0 &&
            QoLBp == 0 &&
            DailyNeedsBp == 0 &&
            MobilityBp == 0 &&
            CivicHealthBp == 0 &&
            CultureThirdPlacesBp == 0 &&
            EnvironmentalQualityBp == 0;

        public ExtensionEffects(
            int densityBonusBp,
            int walkabilityBp,
            int powerOffsetBp,
            int qolBp,
            int dailyNeedsBp,
            int mobilityBp,
            int civicHealthBp,
            int cultureThirdPlacesBp,
            int environmentalQualityBp)
        {
            DensityBonusBp = densityBonusBp;
            WalkabilityBp = walkabilityBp;
            PowerOffsetBp = powerOffsetBp;
            QoLBp = qolBp;
            DailyNeedsBp = dailyNeedsBp;
            MobilityBp = mobilityBp;
            CivicHealthBp = civicHealthBp;
            CultureThirdPlacesBp = cultureThirdPlacesBp;
            EnvironmentalQualityBp = environmentalQualityBp;
        }

        public int GetCategoryBonusBp(AmenityCategory category)
        {
            switch (category)
            {
                case AmenityCategory.DailyNeeds: return DailyNeedsBp;
                case AmenityCategory.Mobility: return MobilityBp;
                case AmenityCategory.CivicHealth: return CivicHealthBp;
                case AmenityCategory.CultureThirdPlaces: return CultureThirdPlacesBp;
                case AmenityCategory.EnvironmentalQuality: return EnvironmentalQualityBp;
                default: throw new ArgumentOutOfRangeException(nameof(category));
            }
        }

        public static ExtensionEffects operator +(ExtensionEffects a, ExtensionEffects b)
        {
            return new ExtensionEffects(
                a.DensityBonusBp + b.DensityBonusBp,
                a.WalkabilityBp + b.WalkabilityBp,
                a.PowerOffsetBp + b.PowerOffsetBp,
                a.QoLBp + b.QoLBp,
                a.DailyNeedsBp + b.DailyNeedsBp,
                a.MobilityBp + b.MobilityBp,
                a.CivicHealthBp + b.CivicHealthBp,
                a.CultureThirdPlacesBp + b.CultureThirdPlacesBp,
                a.EnvironmentalQualityBp + b.EnvironmentalQualityBp);
        }
    }

    public sealed class ParcelExtensionDefinition
    {
        public ParcelExtensionType Type { get; }
        public string Id { get; }
        public string DisplayName { get; }
        public string Description { get; }
        public ExtensionPlacement Placement { get; }
        public int MinLotAreaSqm { get; }
        public long UpfrontCostMinor { get; }
        public long MonthlyUpkeepMinor { get; }
        public int MaxPerLot { get; }
        public AmenityCategory PrimaryCategory { get; }
        public ExtensionEffects Effects { get; }

        public ParcelExtensionDefinition(
            ParcelExtensionType type,
            string id,
            string displayName,
            string description,
            ExtensionPlacement placement,
            int minLotAreaSqm,
            long upfrontCostMinor,
            long monthlyUpkeepMinor,
            int maxPerLot,
            AmenityCategory primaryCategory,
            ExtensionEffects effects)
        {
            Type = type;
            Id = id ?? throw new ArgumentNullException(nameof(id));
            DisplayName = displayName ?? throw new ArgumentNullException(nameof(displayName));
            Description = description ?? throw new ArgumentNullException(nameof(description));
            Placement = placement;
            MinLotAreaSqm = Math.Max(1, minLotAreaSqm);
            UpfrontCostMinor = Math.Max(0L, upfrontCostMinor);
            MonthlyUpkeepMinor = Math.Max(0L, monthlyUpkeepMinor);
            MaxPerLot = Math.Max(1, maxPerLot);
            PrimaryCategory = primaryCategory;
            Effects = effects;
        }

        public bool IsEligibleForLot(int lotAreaSqm, int existingOfSameTypeOnLot)
        {
            return lotAreaSqm >= MinLotAreaSqm && existingOfSameTypeOnLot < MaxPerLot;
        }
    }

    /// <summary>
    /// Catalog of 10 modern functional ground-floor, rooftop, yard, and loft parcel extensions.
    /// Inspired by Manor Lords burgage plot extensions adapted for modern urban blocks.
    /// </summary>
    public static class ParcelExtensionCatalog
    {
        private static readonly ParcelExtensionDefinition[] Definitions;
        private static readonly Dictionary<ParcelExtensionType, ParcelExtensionDefinition> ByType;
        private static readonly Dictionary<string, ParcelExtensionDefinition> ById;

        static ParcelExtensionCatalog()
        {
            Definitions = new ParcelExtensionDefinition[]
            {
                new ParcelExtensionDefinition(
                    ParcelExtensionType.AduAnnex,
                    "adu_annex",
                    "ADU Backyard Annex",
                    "Detached accessory dwelling unit increasing parcel housing capacity without rezoning.",
                    ExtensionPlacement.Yard,
                    minLotAreaSqm: 320,
                    upfrontCostMinor: 45_000_00L,
                    monthlyUpkeepMinor: 180_00L,
                    maxPerLot: 1,
                    primaryCategory: AmenityCategory.DailyNeeds,
                    effects: new ExtensionEffects(
                        densityBonusBp: 2200,
                        walkabilityBp: 250,
                        powerOffsetBp: -250,
                        qolBp: 200,
                        dailyNeedsBp: 350,
                        mobilityBp: 150,
                        civicHealthBp: 0,
                        cultureThirdPlacesBp: 100,
                        environmentalQualityBp: -100)),

                new ParcelExtensionDefinition(
                    ParcelExtensionType.CornerGrocer,
                    "corner_grocer",
                    "Corner Grocer",
                    "Ground-floor neighborhood market providing fresh groceries within a 5-minute walk.",
                    ExtensionPlacement.GroundFloor,
                    minLotAreaSqm: 240,
                    upfrontCostMinor: 38_000_00L,
                    monthlyUpkeepMinor: 220_00L,
                    maxPerLot: 1,
                    primaryCategory: AmenityCategory.DailyNeeds,
                    effects: new ExtensionEffects(
                        densityBonusBp: 300,
                        walkabilityBp: 950,
                        powerOffsetBp: -200,
                        qolBp: 550,
                        dailyNeedsBp: 1800,
                        mobilityBp: 300,
                        civicHealthBp: 250,
                        cultureThirdPlacesBp: 200,
                        environmentalQualityBp: 0)),

                new ParcelExtensionDefinition(
                    ParcelExtensionType.NeighborhoodCafe,
                    "neighborhood_cafe",
                    "Neighborhood Cafe",
                    "Active street-level third place fostering block sociability and foot traffic.",
                    ExtensionPlacement.GroundFloor,
                    minLotAreaSqm: 200,
                    upfrontCostMinor: 32_000_00L,
                    monthlyUpkeepMinor: 200_00L,
                    maxPerLot: 1,
                    primaryCategory: AmenityCategory.CultureThirdPlaces,
                    effects: new ExtensionEffects(
                        densityBonusBp: 200,
                        walkabilityBp: 850,
                        powerOffsetBp: -150,
                        qolBp: 650,
                        dailyNeedsBp: 400,
                        mobilityBp: 200,
                        civicHealthBp: 100,
                        cultureThirdPlacesBp: 1750,
                        environmentalQualityBp: 50)),

                new ParcelExtensionDefinition(
                    ParcelExtensionType.RooftopSolar,
                    "rooftop_solar",
                    "Rooftop Solar Array",
                    "Distributed photovoltaic panels offsetting peak district electrical load.",
                    ExtensionPlacement.Rooftop,
                    minLotAreaSqm: 180,
                    upfrontCostMinor: 28_000_00L,
                    monthlyUpkeepMinor: 90_00L,
                    maxPerLot: 1,
                    primaryCategory: AmenityCategory.EnvironmentalQuality,
                    effects: new ExtensionEffects(
                        densityBonusBp: 0,
                        walkabilityBp: 0,
                        powerOffsetBp: 1600,
                        qolBp: 250,
                        dailyNeedsBp: 0,
                        mobilityBp: 100,
                        civicHealthBp: 150,
                        cultureThirdPlacesBp: 0,
                        environmentalQualityBp: 1500)),

                new ParcelExtensionDefinition(
                    ParcelExtensionType.CommunityGarden,
                    "community_garden",
                    "Community Garden",
                    "Shared urban cultivation beds improving local food resilience and cooling canopy.",
                    ExtensionPlacement.Yard,
                    minLotAreaSqm: 300,
                    upfrontCostMinor: 16_000_00L,
                    monthlyUpkeepMinor: 110_00L,
                    maxPerLot: 1,
                    primaryCategory: AmenityCategory.EnvironmentalQuality,
                    effects: new ExtensionEffects(
                        densityBonusBp: 0,
                        walkabilityBp: 500,
                        powerOffsetBp: 150,
                        qolBp: 700,
                        dailyNeedsBp: 750,
                        mobilityBp: 100,
                        civicHealthBp: 450,
                        cultureThirdPlacesBp: 600,
                        environmentalQualityBp: 1650)),

                new ParcelExtensionDefinition(
                    ParcelExtensionType.ArtisanWorkshop,
                    "artisan_workshop",
                    "Artisan Workshop",
                    "Clean maker studio producing bespoke consumer goods and local skilled jobs.",
                    ExtensionPlacement.GroundFloor,
                    minLotAreaSqm: 280,
                    upfrontCostMinor: 42_000_00L,
                    monthlyUpkeepMinor: 240_00L,
                    maxPerLot: 1,
                    primaryCategory: AmenityCategory.CultureThirdPlaces,
                    effects: new ExtensionEffects(
                        densityBonusBp: 450,
                        walkabilityBp: 400,
                        powerOffsetBp: -300,
                        qolBp: 350,
                        dailyNeedsBp: 300,
                        mobilityBp: 250,
                        civicHealthBp: 0,
                        cultureThirdPlacesBp: 1450,
                        environmentalQualityBp: -50)),

                new ParcelExtensionDefinition(
                    ParcelExtensionType.EvChargingBay,
                    "ev_charging_bay",
                    "EV Charging & Micromobility Bay",
                    "Shared fast chargers and e-bike docks shifting block travel off fossil fuel.",
                    ExtensionPlacement.Yard,
                    minLotAreaSqm: 260,
                    upfrontCostMinor: 35_000_00L,
                    monthlyUpkeepMinor: 160_00L,
                    maxPerLot: 1,
                    primaryCategory: AmenityCategory.Mobility,
                    effects: new ExtensionEffects(
                        densityBonusBp: 100,
                        walkabilityBp: 650,
                        powerOffsetBp: -350,
                        qolBp: 300,
                        dailyNeedsBp: 150,
                        mobilityBp: 1850,
                        civicHealthBp: 100,
                        cultureThirdPlacesBp: 100,
                        environmentalQualityBp: 700)),

                new ParcelExtensionDefinition(
                    ParcelExtensionType.MicroClinic,
                    "micro_clinic",
                    "Neighborhood Micro-Clinic",
                    "Walk-in primary care and pharmacy reducing emergency hospital strain.",
                    ExtensionPlacement.GroundFloor,
                    minLotAreaSqm: 350,
                    upfrontCostMinor: 58_000_00L,
                    monthlyUpkeepMinor: 360_00L,
                    maxPerLot: 1,
                    primaryCategory: AmenityCategory.CivicHealth,
                    effects: new ExtensionEffects(
                        densityBonusBp: 150,
                        walkabilityBp: 550,
                        powerOffsetBp: -250,
                        qolBp: 800,
                        dailyNeedsBp: 450,
                        mobilityBp: 150,
                        civicHealthBp: 2100,
                        cultureThirdPlacesBp: 100,
                        environmentalQualityBp: 100)),

                new ParcelExtensionDefinition(
                    ParcelExtensionType.CoWorkingLoft,
                    "coworking_loft",
                    "Co-Working Loft",
                    "Shared neighborhood workspace slashing peak cross-town commuter trips.",
                    ExtensionPlacement.InteriorLoft,
                    minLotAreaSqm: 250,
                    upfrontCostMinor: 40_000_00L,
                    monthlyUpkeepMinor: 230_00L,
                    maxPerLot: 1,
                    primaryCategory: AmenityCategory.Mobility,
                    effects: new ExtensionEffects(
                        densityBonusBp: 600,
                        walkabilityBp: 750,
                        powerOffsetBp: -200,
                        qolBp: 450,
                        dailyNeedsBp: 200,
                        mobilityBp: 1550,
                        civicHealthBp: 100,
                        cultureThirdPlacesBp: 800,
                        environmentalQualityBp: 250)),

                new ParcelExtensionDefinition(
                    ParcelExtensionType.PocketCourtyard,
                    "pocket_courtyard",
                    "Pocket Courtyard",
                    "Shaded permeable courtyard mitigating urban heat islands and noise.",
                    ExtensionPlacement.Yard,
                    minLotAreaSqm: 220,
                    upfrontCostMinor: 22_000_00L,
                    monthlyUpkeepMinor: 120_00L,
                    maxPerLot: 1,
                    primaryCategory: AmenityCategory.EnvironmentalQuality,
                    effects: new ExtensionEffects(
                        densityBonusBp: 0,
                        walkabilityBp: 600,
                        powerOffsetBp: 200,
                        qolBp: 750,
                        dailyNeedsBp: 100,
                        mobilityBp: 200,
                        civicHealthBp: 400,
                        cultureThirdPlacesBp: 750,
                        environmentalQualityBp: 1700))
            };

            ByType = new Dictionary<ParcelExtensionType, ParcelExtensionDefinition>(Definitions.Length);
            ById = new Dictionary<string, ParcelExtensionDefinition>(Definitions.Length, StringComparer.Ordinal);
            for (int i = 0; i < Definitions.Length; i++)
            {
                ParcelExtensionDefinition def = Definitions[i];
                ByType[def.Type] = def;
                ById[def.Id] = def;
            }
        }

        public static IReadOnlyList<ParcelExtensionDefinition> All => Definitions;

        public static ParcelExtensionDefinition GetByType(ParcelExtensionType type)
        {
            if (ByType.TryGetValue(type, out ParcelExtensionDefinition? def) && def != null)
            {
                return def;
            }

            throw new ArgumentOutOfRangeException(nameof(type), $"Unknown parcel extension type: {type}.");
        }

        public static bool TryGetById(string id, out ParcelExtensionDefinition? definition)
        {
            if (string.IsNullOrWhiteSpace(id))
            {
                definition = null;
                return false;
            }

            return ById.TryGetValue(id, out definition);
        }

        public static ParcelExtensionDefinition GetById(string id)
        {
            if (TryGetById(id, out ParcelExtensionDefinition? def) && def != null)
            {
                return def;
            }

            throw new KeyNotFoundException($"Unknown parcel extension id: '{id}'.");
        }

        public static IReadOnlyList<ParcelExtensionDefinition> GetEligibleForLotArea(int lotAreaSqm)
        {
            var result = new List<ParcelExtensionDefinition>();
            for (int i = 0; i < Definitions.Length; i++)
            {
                if (Definitions[i].MinLotAreaSqm <= lotAreaSqm)
                {
                    result.Add(Definitions[i]);
                }
            }

            return result;
        }

        public static ExtensionEffects AggregateEffects(IEnumerable<ParcelExtensionType> installedExtensions)
        {
            if (installedExtensions == null)
            {
                throw new ArgumentNullException(nameof(installedExtensions));
            }

            ExtensionEffects total = ExtensionEffects.Zero;
            foreach (ParcelExtensionType ext in installedExtensions)
            {
                total = total + GetByType(ext).Effects;
            }

            return total;
        }
    }
}
