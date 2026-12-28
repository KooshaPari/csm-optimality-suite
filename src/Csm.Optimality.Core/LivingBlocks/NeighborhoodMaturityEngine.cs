using System;
using System.Collections.Generic;
using Csm.Optimality.Core.Eras;
using Csm.Optimality.Core.Persistence;

namespace Csm.Optimality.Core.LivingBlocks
{
    /// <summary>
    /// Five-category neighborhood amenity coverage in basis points [0, 10_000].
    /// </summary>
    public readonly struct AmenityScoresBp
    {
        public int DailyNeedsBp { get; }
        public int MobilityBp { get; }
        public int CivicHealthBp { get; }
        public int CultureThirdPlacesBp { get; }
        public int EnvironmentalQualityBp { get; }

        public AmenityScoresBp(
            int dailyNeedsBp,
            int mobilityBp,
            int civicHealthBp,
            int cultureThirdPlacesBp,
            int environmentalQualityBp)
        {
            DailyNeedsBp = Math.Clamp(dailyNeedsBp, 0, 10000);
            MobilityBp = Math.Clamp(mobilityBp, 0, 10000);
            CivicHealthBp = Math.Clamp(civicHealthBp, 0, 10000);
            CultureThirdPlacesBp = Math.Clamp(cultureThirdPlacesBp, 0, 10000);
            EnvironmentalQualityBp = Math.Clamp(environmentalQualityBp, 0, 10000);
        }

        public int GetScore(AmenityCategory category)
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

        public int AverageBp =>
            (DailyNeedsBp + MobilityBp + CivicHealthBp + CultureThirdPlacesBp + EnvironmentalQualityBp) / 5;

        public int MinimumBp
        {
            get
            {
                int min = DailyNeedsBp;
                if (MobilityBp < min) min = MobilityBp;
                if (CivicHealthBp < min) min = CivicHealthBp;
                if (CultureThirdPlacesBp < min) min = CultureThirdPlacesBp;
                if (EnvironmentalQualityBp < min) min = EnvironmentalQualityBp;
                return min;
            }
        }

        public int CountCategoriesAtLeast(int thresholdBp)
        {
            int count = 0;
            if (DailyNeedsBp >= thresholdBp) count++;
            if (MobilityBp >= thresholdBp) count++;
            if (CivicHealthBp >= thresholdBp) count++;
            if (CultureThirdPlacesBp >= thresholdBp) count++;
            if (EnvironmentalQualityBp >= thresholdBp) count++;
            return count;
        }

        public AmenityScoresBp WithExtensionEffects(ExtensionEffects effects)
        {
            return new AmenityScoresBp(
                DailyNeedsBp + effects.DailyNeedsBp,
                MobilityBp + effects.MobilityBp,
                CivicHealthBp + effects.CivicHealthBp,
                CultureThirdPlacesBp + effects.CultureThirdPlacesBp,
                EnvironmentalQualityBp + effects.EnvironmentalQualityBp);
        }
    }

    public readonly struct MaturityInput
    {
        public int CurrentTier { get; }
        public int LandValueBp { get; }
        public AmenityScoresBp BaseAmenities { get; }
        public ExtensionEffects InstalledExtensionEffects { get; }
        public int StabilityMonths { get; }

        public MaturityInput(
            int currentTier,
            int landValueBp,
            AmenityScoresBp baseAmenities,
            ExtensionEffects installedExtensionEffects,
            int stabilityMonths)
        {
            CurrentTier = Math.Clamp(currentTier, 1, 5);
            LandValueBp = Math.Clamp(landValueBp, 0, 10000);
            BaseAmenities = baseAmenities;
            InstalledExtensionEffects = installedExtensionEffects;
            StabilityMonths = Math.Max(0, stabilityMonths);
        }
    }

    public sealed class MaturityTierGate
    {
        public int TargetTier { get; }
        public int MinLandValueBp { get; }
        public int MinDistinctCategoriesPassing { get; }
        public int CategoryThresholdBp { get; }
        public int MinAverageAmenityBp { get; }
        public int RequiredStabilityMonths { get; }

        public MaturityTierGate(
            int targetTier,
            int minLandValueBp,
            int minDistinctCategoriesPassing,
            int categoryThresholdBp,
            int minAverageAmenityBp,
            int requiredStabilityMonths)
        {
            TargetTier = Math.Clamp(targetTier, 2, 5);
            MinLandValueBp = Math.Clamp(minLandValueBp, 0, 10000);
            MinDistinctCategoriesPassing = Math.Clamp(minDistinctCategoriesPassing, 1, 5);
            CategoryThresholdBp = Math.Clamp(categoryThresholdBp, 0, 10000);
            MinAverageAmenityBp = Math.Clamp(minAverageAmenityBp, 0, 10000);
            RequiredStabilityMonths = Math.Max(0, requiredStabilityMonths);
        }
    }

    public sealed class MaturityEvaluationResult
    {
        public int CurrentTier { get; }
        public int RecommendedTier { get; }
        public bool CanTierUp { get; }
        public bool ShouldDegrade { get; }
        public int CompositeDesirabilityBp { get; }
        public AmenityScoresBp EffectiveAmenities { get; }
        public int DistinctCategoriesQualified { get; }
        public IReadOnlyList<AmenityCategory> MissingCategoriesForNextTier { get; }
        public string BlockingReason { get; }

        public MaturityEvaluationResult(
            int currentTier,
            int recommendedTier,
            bool canTierUp,
            bool shouldDegrade,
            int compositeDesirabilityBp,
            AmenityScoresBp effectiveAmenities,
            int distinctCategoriesQualified,
            IReadOnlyList<AmenityCategory> missingCategoriesForNextTier,
            string blockingReason)
        {
            CurrentTier = currentTier;
            RecommendedTier = recommendedTier;
            CanTierUp = canTierUp;
            ShouldDegrade = shouldDegrade;
            CompositeDesirabilityBp = Math.Clamp(compositeDesirabilityBp, 0, 10000);
            EffectiveAmenities = effectiveAmenities;
            DistinctCategoriesQualified = distinctCategoriesQualified;
            MissingCategoriesForNextTier = missingCategoriesForNextTier ?? Array.Empty<AmenityCategory>();
            BlockingReason = blockingReason ?? string.Empty;
        }
    }

    /// <summary>
    /// Farthest Frontier-style multi-category desirability and Tier 1..5 gate.
    /// Cures flat land-value tiering by requiring distinct amenity categories to advance.
    /// </summary>
    public static class NeighborhoodMaturityEngine
    {
        private static readonly AmenityCategory[] AllCategories = new AmenityCategory[]
        {
            AmenityCategory.DailyNeeds,
            AmenityCategory.Mobility,
            AmenityCategory.CivicHealth,
            AmenityCategory.CultureThirdPlaces,
            AmenityCategory.EnvironmentalQuality
        };

        private static readonly MaturityTierGate[] Gates = new MaturityTierGate[]
        {
            new MaturityTierGate(targetTier: 2, minLandValueBp: 2500, minDistinctCategoriesPassing: 2, categoryThresholdBp: 2500, minAverageAmenityBp: 2000, requiredStabilityMonths: 2),
            new MaturityTierGate(targetTier: 3, minLandValueBp: 4500, minDistinctCategoriesPassing: 3, categoryThresholdBp: 4500, minAverageAmenityBp: 4000, requiredStabilityMonths: 3),
            new MaturityTierGate(targetTier: 4, minLandValueBp: 6500, minDistinctCategoriesPassing: 4, categoryThresholdBp: 6500, minAverageAmenityBp: 6000, requiredStabilityMonths: 4),
            new MaturityTierGate(targetTier: 5, minLandValueBp: 8200, minDistinctCategoriesPassing: 5, categoryThresholdBp: 8000, minAverageAmenityBp: 8200, requiredStabilityMonths: 6)
        };

        public static IReadOnlyList<MaturityTierGate> TierGates => Gates;

        public static MaturityTierGate GetGateForTier(int targetTier)
        {
            if (targetTier < 2 || targetTier > 5)
            {
                throw new ArgumentOutOfRangeException(nameof(targetTier), "Target tier gate must be between 2 and 5.");
            }

            return Gates[targetTier - 2];
        }

        public static MaturityEvaluationResult Evaluate(MaturityInput input)
        {
            AmenityScoresBp effective = input.BaseAmenities.WithExtensionEffects(input.InstalledExtensionEffects);

            // Composite desirability weights balanced amenity coverage + weakest-link floor + land value.
            // Weights sum to 10_000 bp: 45% average amenities, 30% land value, 25% minimum (bottleneck) category.
            int composite = (int)(
                ((long)effective.AverageBp * 4500L +
                 (long)input.LandValueBp * 3000L +
                 (long)effective.MinimumBp * 2500L) / 10000L);
            composite = Math.Clamp(composite, 0, 10000);

            int currentTier = input.CurrentTier;
            bool shouldDegrade = false;

            // Check hysteresis for maintaining current tier (tier >= 2).
            // A lot degrades only if its amenities drop well below its current tier's maintenance band.
            if (currentTier >= 2)
            {
                MaturityTierGate currentGate = GetGateForTier(currentTier);
                int degradeThreshold = Math.Max(0, currentGate.CategoryThresholdBp - 1500);
                int maintainCategories = effective.CountCategoriesAtLeast(degradeThreshold);
                int maintainAverage = Math.Max(0, currentGate.MinAverageAmenityBp - 1500);
                if (maintainCategories < currentGate.MinDistinctCategoriesPassing ||
                    effective.AverageBp < maintainAverage)
                {
                    shouldDegrade = true;
                }
            }

            if (currentTier >= 5)
            {
                int tier5Qualified = effective.CountCategoriesAtLeast(GetGateForTier(5).CategoryThresholdBp);
                int recTier = shouldDegrade ? 4 : 5;
                return new MaturityEvaluationResult(
                    currentTier: 5,
                    recommendedTier: recTier,
                    canTierUp: false,
                    shouldDegrade: shouldDegrade,
                    compositeDesirabilityBp: composite,
                    effectiveAmenities: effective,
                    distinctCategoriesQualified: tier5Qualified,
                    missingCategoriesForNextTier: Array.Empty<AmenityCategory>(),
                    blockingReason: shouldDegrade ? "Amenity coverage fell below Tier 5 maintenance floor." : "Maximum tier reached.");
            }

            int nextTier = currentTier + 1;
            MaturityTierGate nextGate = GetGateForTier(nextTier);

            var missing = new List<AmenityCategory>();
            for (int i = 0; i < AllCategories.Length; i++)
            {
                AmenityCategory cat = AllCategories[i];
                if (effective.GetScore(cat) < nextGate.CategoryThresholdBp)
                {
                    missing.Add(cat);
                }
            }

            int qualified = 5 - missing.Count;
            bool meetsLandValue = input.LandValueBp >= nextGate.MinLandValueBp;
            bool meetsCategories = qualified >= nextGate.MinDistinctCategoriesPassing;
            bool meetsAverage = effective.AverageBp >= nextGate.MinAverageAmenityBp;
            bool meetsStability = input.StabilityMonths >= nextGate.RequiredStabilityMonths;

            bool canTierUp = !shouldDegrade && meetsLandValue && meetsCategories && meetsAverage && meetsStability;

            string blockingReason = string.Empty;
            if (!canTierUp)
            {
                if (shouldDegrade)
                {
                    blockingReason = $"Current Tier {currentTier} amenity floor is no longer satisfied.";
                }
                else if (!meetsCategories)
                {
                    blockingReason = $"Needs {nextGate.MinDistinctCategoriesPassing} distinct amenity categories >= {nextGate.CategoryThresholdBp} bp (has {qualified}).";
                }
                else if (!meetsAverage)
                {
                    blockingReason = $"Average amenity score {effective.AverageBp} bp below Tier {nextTier} requirement ({nextGate.MinAverageAmenityBp} bp).";
                }
                else if (!meetsLandValue)
                {
                    blockingReason = $"Land value {input.LandValueBp} bp below Tier {nextTier} requirement ({nextGate.MinLandValueBp} bp).";
                }
                else if (!meetsStability)
                {
                    blockingReason = $"Requires {nextGate.RequiredStabilityMonths} stable months (currently {input.StabilityMonths}).";
                }
            }

            int recommendedTier = currentTier;
            if (shouldDegrade)
            {
                recommendedTier = Math.Max(1, currentTier - 1);
            }
            else if (canTierUp)
            {
                recommendedTier = nextTier;
            }

            return new MaturityEvaluationResult(
                currentTier: currentTier,
                recommendedTier: recommendedTier,
                canTierUp: canTierUp,
                shouldDegrade: shouldDegrade,
                compositeDesirabilityBp: composite,
                effectiveAmenities: effective,
                distinctCategoriesQualified: qualified,
                missingCategoriesForNextTier: missing,
                blockingReason: blockingReason);
        }
    }
    /// <summary>City-owned lot history. UI reads never advance simulation time.</summary>
    public sealed class PersistentNeighborhoodMaturity
    {
        public sealed class LotProgress
        {
            public int Tier { get; internal set; } = 1;
            public int StabilityMonths { get; internal set; }
            public int LastMonth { get; internal set; } = -1;
        }
        private readonly Dictionary<int, LotProgress> _lots = new Dictionary<int, LotProgress>();
        public LotProgress Get(int lotId)
        {
            if (!_lots.TryGetValue(lotId, out var progress))
                _lots[lotId] = progress = new LotProgress();
            return progress;
        }
        public void Clear() => _lots.Clear();
        public void RetainLots(ISet<int> liveIds)
        {
            var removed = new List<int>();
            foreach (int id in _lots.Keys) if (!liveIds.Contains(id)) removed.Add(id);
            foreach (int id in removed) _lots.Remove(id);
        }
        public LotProgress Tick(int lotId, int month, MaturityInput conditions, EraProgressionSnapshot era)
        {
            var progress = Get(lotId);
            progress.Tier = era.CapDistrictMaturityTier(progress.Tier);
            if (month <= progress.LastMonth) return progress;
            bool consecutive = progress.LastMonth < 0 || month == progress.LastMonth + 1;
            progress.LastMonth = month;
            var qualifying = NeighborhoodMaturityEngine.Evaluate(new MaturityInput(
                progress.Tier, conditions.LandValueBp, conditions.BaseAmenities,
                conditions.InstalledExtensionEffects, int.MaxValue));
            if (!qualifying.CanTierUp || !consecutive) progress.StabilityMonths = 0;
            if (qualifying.CanTierUp)
                progress.StabilityMonths = Math.Min(1200, progress.StabilityMonths + 1);
            var evaluated = NeighborhoodMaturityEngine.Evaluate(new MaturityInput(
                progress.Tier, conditions.LandValueBp, conditions.BaseAmenities,
                conditions.InstalledExtensionEffects, progress.StabilityMonths));
            int next = era.CapDistrictMaturityTier(evaluated.RecommendedTier);
            if (next != progress.Tier) progress.StabilityMonths = 0;
            progress.Tier = next;
            return progress;
        }
        public void SaveToBlock(KeyedSaveBlock block)
        {
            foreach (var pair in _lots)
            {
                string prefix = "maturity.lot." + pair.Key + ".";
                block.SetInt32(prefix + "tier", pair.Value.Tier);
                block.SetInt32(prefix + "stable", pair.Value.StabilityMonths);
                block.SetInt32(prefix + "month", pair.Value.LastMonth);
            }
        }
        public void LoadFromBlock(KeyedSaveBlock block, EraProgressionSnapshot era)
        {
            Clear();
            const string prefix = "maturity.lot.";
            const string suffix = ".tier";
            foreach (var entry in block.Entries)
            {
                string key = entry.Key;
                if (!key.StartsWith(prefix, StringComparison.Ordinal) || !key.EndsWith(suffix, StringComparison.Ordinal)) continue;
                string idText = key.Substring(prefix.Length, key.Length - prefix.Length - suffix.Length);
                if (!int.TryParse(idText, out int id) || id < 0 || !block.TryGetInt32(key, out int tier)) continue;
                string stem = prefix + idText + ".";
                block.TryGetInt32(stem + "stable", out int stable);
                int month = block.TryGetInt32(stem + "month", out int savedMonth) ? savedMonth : -1;
                var progress = Get(id);
                progress.Tier = era.CapDistrictMaturityTier(tier);
                progress.StabilityMonths = Math.Clamp(stable, 0, 1200);
                progress.LastMonth = Math.Max(-1, month);
            }
        }
    }

}
