using System;
using System.Collections.Generic;
using Csm.Optimality.Core.Logistics;

namespace Csm.Optimality.Core.Eras
{
    /// <summary>
    /// Five historical eras available to a settlement. Era0 is the primitive encampment start used by
    /// medieval survival playsets (Manor Lords / Farthest Frontier); Era4 is the modern default that
    /// preserves 100% backward compatibility with existing saves when progression is disabled.
    /// </summary>
    public enum EraId
    {
        Era0_Encampment = 0,
        Era1_Medieval = 1,
        Era2_EarlyIndustrial = 2,
        Era3_Mid20th = 3,
        Era4_Contemporary = 4
    }

    /// <summary>
    /// Seven finer-grained settlement levels mapped monotonically onto the five eras.
    /// </summary>
    public enum SettlementLevel
    {
        Encampment = 0,
        Hamlet = 1,
        Village = 2,
        Town = 3,
        IndustrialCity = 4,
        Metropolis = 5,
        Megacity = 6
    }

    /// <summary>
    /// Immutable description of the raw material chain required to construct in a given era.
    /// <see cref="IsStarterBootstrap"/> marks the zero-soft-lock guarantee path used for the first
    /// N lots / depot (Era0/Era1) where only locally available raw materials are required.
    /// </summary>
    public sealed class EraMaterialRequirement
    {
        public EraId Era { get; }
        public IReadOnlyList<LogisticsGood> RequiredGoods { get; }
        public bool IsStarterBootstrap { get; }
        public string Label { get; }

        public EraMaterialRequirement(EraId era, IReadOnlyList<LogisticsGood> requiredGoods, bool isStarterBootstrap, string label)
        {
            Era = era;
            RequiredGoods = requiredGoods ?? Array.Empty<LogisticsGood>();
            IsStarterBootstrap = isStarterBootstrap;
            Label = label ?? string.Empty;
        }

        public bool Requires(LogisticsGood good)
        {
            for (int i = 0; i < RequiredGoods.Count; i++)
            {
                if (RequiredGoods[i] == good)
                {
                    return true;
                }
            }
            return false;
        }
    }

    /// <summary>
    /// Pure, testable era progression core with zero Unity dependency. Owns:
    /// - monotonic era / settlement-level advancement,
    /// - DLC 1 Outside Connections mode gating and era construction recipes with a zero-soft-lock bootstrap,
    /// - DLC 3 per-level floor caps intersected with the district maturity tier cap.
    /// All methods are deterministic and side-effect free so they can be unit tested directly.
    /// </summary>
    public static class EraProgressionEngine
    {
        public const int EraCount = 5;
        public const int SettlementLevelCount = 7;
        public const int StarterBootstrapLotCount = 8;

        private static readonly int[] LevelToEra =
        {
            0, // Encampment      -> Era0
            0, // Hamlet          -> Era0
            1, // Village         -> Era1
            2, // Town            -> Era2
            2, // IndustrialCity  -> Era2
            3, // Metropolis      -> Era3
            4  // Megacity        -> Era4
        };

        private static readonly int[] EraBaseFloorCap =
        {
            3,  // Era0 Encampment
            4,  // Era1 Medieval
            8,  // Era2 EarlyIndustrial
            14, // Era3 Mid20th
            24  // Era4 Contemporary
        };

        private static readonly int[] LevelFloorCap =
        {
            2,  // Encampment
            3,  // Hamlet
            4,  // Village
            8,  // Town
            14, // IndustrialCity
            24, // Metropolis
            60  // Megacity
        };

        private static readonly LogisticsGood[] Era0Goods = { LogisticsGood.Timber, LogisticsGood.Stone };
        private static readonly LogisticsGood[] Era1Goods = { LogisticsGood.Lumber, LogisticsGood.Stone, LogisticsGood.IronOre };
        private static readonly LogisticsGood[] Era2Goods = { LogisticsGood.Stone, LogisticsGood.Steel, LogisticsGood.Concrete };
        private static readonly LogisticsGood[] Era3Goods = { LogisticsGood.Steel, LogisticsGood.Concrete, LogisticsGood.ConstructionPrefabs };
        private static readonly LogisticsGood[] Era4Goods =
        {
            LogisticsGood.Steel,
            LogisticsGood.Concrete,
            LogisticsGood.ConstructionPrefabs,
            LogisticsGood.Machinery,
            LogisticsGood.ConsumerGoods
        };

        // Starter bootstrap chains deliberately use only raw, locally available materials so that the
        // first lots / depot can never soft-lock behind a refined input that does not yet exist.
        private static readonly LogisticsGood[] BootstrapGoods = { LogisticsGood.Timber, LogisticsGood.Stone };

        /// <summary>Normalizes any integer into the valid [Era0..Era4] range.</summary>
        public static EraId ClampEra(int era)
        {
            if (era <= (int)EraId.Era0_Encampment) return EraId.Era0_Encampment;
            if (era >= (int)EraId.Era4_Contemporary) return EraId.Era4_Contemporary;
            return (EraId)era;
        }

        /// <summary>Normalizes any integer into the valid [Encampment..Megacity] range.</summary>
        public static SettlementLevel ClampLevel(int level)
        {
            if (level <= (int)SettlementLevel.Encampment) return SettlementLevel.Encampment;
            if (level >= (int)SettlementLevel.Megacity) return SettlementLevel.Megacity;
            return (SettlementLevel)level;
        }

        /// <summary>The era whose ceiling contains the given settlement level.</summary>
        public static EraId EraForLevel(SettlementLevel level)
        {
            int idx = (int)ClampLevel((int)level);
            return (EraId)LevelToEra[idx];
        }

        /// <summary>Lowest settlement level that belongs to the given era (its monotonic floor).</summary>
        public static SettlementLevel MinLevelForEra(EraId era)
        {
            switch (ClampEra((int)era))
            {
                case EraId.Era1_Medieval: return SettlementLevel.Village;
                case EraId.Era2_EarlyIndustrial: return SettlementLevel.Town;
                case EraId.Era3_Mid20th: return SettlementLevel.Metropolis;
                case EraId.Era4_Contemporary: return SettlementLevel.Megacity;
                case EraId.Era0_Encampment:
                default: return SettlementLevel.Encampment;
            }
        }

        /// <summary>
        /// Resolves the effective starting era from settings. When progression is disabled the effective
        /// era is always Era4 so pre-existing saves behave identically; otherwise the player-selected
        /// era is honored.
        /// </summary>
        public static EraId ResolveStartingEra(bool enableErasProgression, int startingEra)
        {
            if (!enableErasProgression)
            {
                return EraId.Era4_Contemporary;
            }
            return ClampEra(startingEra);
        }

        /// <summary>
        /// Monotonically advances era and settlement level from the supplied metrics. The result can
        /// never be below the current era or its implied minimum level, guaranteeing no regression on
        /// reload, population dip, or industry loss.
        /// </summary>
        public static EraProgressionResult EvaluateEraAndLevel(
            EraId currentEra,
            int population,
            int maturityTier,
            int unlockedIndustriesCount)
        {
            EraId era = ClampEra((int)currentEra);
            int currentLevel = (int)MinLevelForEra(era);
            int level = currentLevel;

            int pop = Math.Max(0, population);
            int tier = Math.Max(0, maturityTier);
            int industries = Math.Max(0, unlockedIndustriesCount);

            if (pop >= 400000 && tier >= 4 && industries >= 12)
            {
                level = (int)SettlementLevel.Megacity;
            }
            else if (pop >= 120000 && tier >= 4 && industries >= 9)
            {
                level = (int)SettlementLevel.Metropolis;
            }
            else if (pop >= 40000 && tier >= 3 && industries >= 6)
            {
                level = (int)SettlementLevel.IndustrialCity;
            }
            else if (pop >= 12000 && tier >= 3 && industries >= 4)
            {
                level = (int)SettlementLevel.Town;
            }
            else if (pop >= 2500 && tier >= 2 && industries >= 2)
            {
                level = (int)SettlementLevel.Village;
            }
            else if (pop >= 300 && tier >= 1 && industries >= 1)
            {
                level = (int)SettlementLevel.Hamlet;
            }
            else
            {
                level = (int)SettlementLevel.Encampment;
            }

            // Monotonic: never regress below where the city already reached.
            if (level < currentLevel)
            {
                level = currentLevel;
            }

            EraId advancedEra = EraForLevel((SettlementLevel)level);
            if (advancedEra < era)
            {
                advancedEra = era;
            }

            return new EraProgressionResult(advancedEra, (SettlementLevel)level);
        }

        /// <summary>
        /// Evaluates progression while retaining the last achieved settlement level, including
        /// levels sharing an era (Hamlet and IndustrialCity). Use this overload for saved cities.
        /// </summary>
        public static EraProgressionResult EvaluateEraAndLevel(
            EraId currentEra,
            SettlementLevel currentLevel,
            int population,
            int maturityTier,
            int unlockedIndustriesCount)
        {
            EraId era = ClampEra((int)currentEra);
            SettlementLevel level = ClampLevel((int)currentLevel);
            EraId levelEra = EraForLevel(level);
            if (levelEra > era) era = levelEra;
            EraProgressionResult evaluated = EvaluateEraAndLevel(
                era, population, maturityTier, unlockedIndustriesCount);
            if (evaluated.Level > level) level = evaluated.Level;
            return new EraProgressionResult(evaluated.Era, level);
        }

        /// <summary>
        /// DLC 1 Outside Connections gate. Returns the six-mode allow-mask cumulative by era:
        /// Era0 Ped/Cart, Era1 +Ship/RiverQuay, Era2 +Train, Era3 +Vehicle/Highway +Plane,
        /// Era4 all six including Subway.
        /// </summary>
        public static IReadOnlyList<OutsideConnectionMode> GetAllowedOutsideModes(EraId era)
        {
            switch (ClampEra((int)era))
            {
                case EraId.Era0_Encampment:
                    return Array.AsReadOnly(new[]
                    {
                        OutsideConnectionMode.PedBikeBorderGate
                    });
                case EraId.Era1_Medieval:
                    return Array.AsReadOnly(new[]
                    {
                        OutsideConnectionMode.PedBikeBorderGate,
                        OutsideConnectionMode.ShorelineHarbor
                    });
                case EraId.Era2_EarlyIndustrial:
                    return Array.AsReadOnly(new[]
                    {
                        OutsideConnectionMode.PedBikeBorderGate,
                        OutsideConnectionMode.ShorelineHarbor,
                        OutsideConnectionMode.HeavyRailPortal
                    });
                case EraId.Era3_Mid20th:
                    return Array.AsReadOnly(new[]
                    {
                        OutsideConnectionMode.PedBikeBorderGate,
                        OutsideConnectionMode.ShorelineHarbor,
                        OutsideConnectionMode.HeavyRailPortal,
                        OutsideConnectionMode.HighwayCustoms,
                        OutsideConnectionMode.AirspaceCargoGateway
                    });
                case EraId.Era4_Contemporary:
                default:
                    return Array.AsReadOnly(new[]
                    {
                        OutsideConnectionMode.PedBikeBorderGate,
                        OutsideConnectionMode.ShorelineHarbor,
                        OutsideConnectionMode.HeavyRailPortal,
                        OutsideConnectionMode.HighwayCustoms,
                        OutsideConnectionMode.AirspaceCargoGateway,
                        OutsideConnectionMode.SubwayBorderPortal
                    });
            }
        }

        /// <summary>True when the given outside-connection mode is unlocked in the era.</summary>
        public static bool IsOutsideModeAllowed(EraId era, OutsideConnectionMode mode)
        {
            IReadOnlyList<OutsideConnectionMode> allowed = GetAllowedOutsideModes(era);
            for (int i = 0; i < allowed.Count; i++)
            {
                if (allowed[i] == mode)
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// DLC 1 era construction recipe. The first <see cref="StarterBootstrapLotCount"/> lots / depot
        /// (isStarterBootstrap == true) require only Timber and Stone so a fresh Era0/Era1 settlement can
        /// always bootstrap with zero soft-lock, regardless of floors.
        /// </summary>
        public static EraMaterialRequirement GetEraMaterialRequirement(EraId era, int floors, bool isStarterBootstrap)
        {
            EraId e = ClampEra((int)era);
            int f = Math.Max(1, floors);

            if (isStarterBootstrap && (e == EraId.Era0_Encampment || e == EraId.Era1_Medieval))
            {
                return new EraMaterialRequirement(
                    e,
                    Array.AsReadOnly(BootstrapGoods),
                    true,
                    $"{e} starter bootstrap ({f}F): Timber/Stone only (zero soft-lock)");
            }

            switch (e)
            {
                case EraId.Era0_Encampment:
                    return new EraMaterialRequirement(e, Array.AsReadOnly(Era0Goods), false, $"Era0 ({f}F): Timber/Stone");
                case EraId.Era1_Medieval:
                    return new EraMaterialRequirement(e, Array.AsReadOnly(Era1Goods), false, $"Era1 ({f}F): Planks/Brick/Iron");
                case EraId.Era2_EarlyIndustrial:
                    return new EraMaterialRequirement(e, Array.AsReadOnly(Era2Goods), false, $"Era2 ({f}F): Brick/Steel/Concrete");
                case EraId.Era3_Mid20th:
                    return new EraMaterialRequirement(e, Array.AsReadOnly(Era3Goods), false, $"Era3 ({f}F): Steel/Concrete/Prefabs");
                case EraId.Era4_Contemporary:
                default:
                    return new EraMaterialRequirement(e, Array.AsReadOnly(Era4Goods), false, $"Era4 ({f}F): full modern chain");
            }
        }

        /// <summary>
        /// DLC 3 maximum allowed floors by settlement level, intersected with the era ceiling and the
        /// district maturity tier cap when eras are enabled. Level caps are 2/3/4/8/14/24/60. When
        /// maturityTier is negative (unknown) no maturity cap is applied.
        /// </summary>
        public static int GetMaxAllowedFloors(EraId era, SettlementLevel level, int maturityTier)
        {
            int levelCap = LevelFloorCap[(int)ClampLevel((int)level)];
            int eraCap = EraBaseFloorCap[(int)ClampEra((int)era)];

            // The era ceiling never gates the top Megacity tier from reaching 60F in the modern era.
            int cap = Math.Min(levelCap, eraCap);
            if (level == SettlementLevel.Megacity && ClampEra((int)era) == EraId.Era4_Contemporary)
            {
                cap = levelCap;
            }

            if (maturityTier >= 0)
            {
                int maturityCap = MaturityTierFloorCap(maturityTier);
                if (maturityCap > 0)
                {
                    cap = Math.Min(cap, maturityCap);
                }
            }

            return Math.Max(1, cap);
        }

        /// <summary>
        /// Returns the effective max floors when progression is disabled: the modern era with no maturity
        /// intersection so legacy saves keep their prior unlimited-by-era floor behavior.
        /// </summary>
        public static int GetBackwardCompatibleMaxFloors(SettlementLevel level)
        {
            return LevelFloorCap[(int)ClampLevel((int)level)];
        }

        private static int MaturityTierFloorCap(int maturityTier)
        {
            if (maturityTier <= 0) return 3;
            if (maturityTier == 1) return 8;
            if (maturityTier == 2) return 14;
            if (maturityTier == 3) return 24;
            return 60;
        }
    }

    /// <summary>Immutable result of a monotonic era / settlement-level evaluation.</summary>
    public sealed class EraProgressionResult
    {
        public EraId Era { get; }
        public SettlementLevel Level { get; }

        public EraProgressionResult(EraId era, SettlementLevel level)
        {
            Era = era;
            Level = level;
        }
    }
}
