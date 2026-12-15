using System;
using Csm.Optimality.Core.LivingBlocks;
using Csm.Optimality.Shared;
using HarmonyLib;
using UnityEngine;
namespace Csm.LivingBlocks.Mod.HarmonyShims
{
    /// <summary>
    /// Guarded 2A soft-stacking Harmony postfixes for CSM: Living Blocks.
    /// Every target is resolved via AccessTools.Method, runs at Priority.Low, applies additive deltas only,
    /// and catches all exceptions with throttled logging.
    /// </summary>
    internal static class LivingBlocksPatches
    {
        public static void RegisterAll(SafeHarmony safe)
        {
            safe.PatchPostfix(
                typeof(LotUtils),
                nameof(LotUtils.UpdateQualityOfLifeScore),
                new[] { typeof(LotUnit) },
                typeof(LivingBlocksPatches),
                nameof(LotUtils_UpdateQualityOfLifeScore_Postfix),
                Priority.Low);
            safe.PatchPostfix(
                typeof(LotUtils),
                nameof(LotUtils.UpdateRealtimeStats),
                new[] { typeof(LotUnit), typeof(Color) },
                typeof(LivingBlocksPatches),
                nameof(LotUtils_UpdateRealtimeStats_Postfix),
                Priority.Low);
            safe.PatchPostfix(
                typeof(Budget),
                nameof(Budget.CalculateMonthlyCashFlow),
                Type.EmptyTypes,
                typeof(LivingBlocksPatches),
                nameof(Budget_CalculateMonthlyCashFlow_Postfix),
                Priority.Low);
        }
        [HarmonyPriority(Priority.Low)]
        private static void LotUtils_UpdateQualityOfLifeScore_Postfix(LotUnit lu)
        {
            LivingBlocksMod? mod = LivingBlocksMod.Instance;
            if (mod == null || lu == null || lu.data == null)
            {
                return;
            }
            try
            {
                int qolBp = 0;
                if (mod.Settings.EnableParcelExtensionEffects)
                {
                    ExtensionEffects fx = mod.State.GetLotEffects(lu.data.lotIndex);
                    qolBp += fx.QoLBp;
                }
                if (mod.Settings.EnableUniversityRdAndMegaprojects)
                {
                    qolBp += mod.LatestRdBonuses.QoLBonusBp;
                }
                if (mod.Settings.EnableNeighborhoodMaturityBonuses)
                {
                    int tier = mod.GetTrackedLotTier(lu.data.lotIndex);
                    if (tier > 1)
                    {
                        qolBp += (tier - 1) * 150;
                    }
                }
                if (qolBp != 0)
                {
                    lu.realtime.qualityOfLife = Mathf.Clamp(lu.realtime.qualityOfLife + (qolBp / 100f), 0f, 100f);
                }
            }
            catch (Exception ex)
            {
                mod.SafeHarmony?.ThrottledLogError("LotUtils.UpdateQualityOfLifeScore", ex);
            }
        }
        [HarmonyPriority(Priority.Low)]
        private static void LotUtils_UpdateRealtimeStats_Postfix(LotUnit lu, Color areaData)
        {
            LivingBlocksMod? mod = LivingBlocksMod.Instance;
            if (mod == null || lu == null || lu.data == null)
            {
                return;
            }
            try
            {
                if (mod.Settings.EnableParcelExtensionEffects)
                {
                    ExtensionEffects fx = mod.State.GetLotEffects(lu.data.lotIndex);
                    if (!fx.IsZero)
                    {
                        if (fx.EnvironmentalQualityBp != 0)
                        {
                            float envDelta = fx.EnvironmentalQualityBp / 100f;
                            lu.realtime.environment = Mathf.Clamp(lu.realtime.environment + envDelta, 0f, 100f);
                            lu.realtime.parksNature = Mathf.Clamp(lu.realtime.parksNature + (envDelta * 0.6f), 0f, 100f);
                        }
                        if (fx.WalkabilityBp != 0)
                        {
                            lu.realtime.landscaping = Mathf.Clamp(lu.realtime.landscaping + (fx.WalkabilityBp / 150f), 0f, 100f);
                        }
                        if (fx.PowerOffsetBp != 0)
                        {
                            lu.realtime.powerProvision = Mathf.Clamp(lu.realtime.powerProvision + (fx.PowerOffsetBp / 100f), 0f, 100f);
                        }
                        if (fx.DensityBonusBp != 0)
                        {
                            lu.realtime.productivity = Mathf.Clamp(lu.realtime.productivity + (fx.DensityBonusBp / 200f), 0f, 100f);
                        }
                    }
                }
                if (mod.Settings.EnableUniversityRdAndMegaprojects && mod.LatestRdBonuses.PowerEfficiencyBp > 0)
                {
                    lu.realtime.powerProvision = Mathf.Clamp(
                        lu.realtime.powerProvision + (mod.LatestRdBonuses.PowerEfficiencyBp / 250f),
                        0f,
                        100f);
                }
            }
            catch (Exception ex)
            {
                mod.SafeHarmony?.ThrottledLogError("LotUtils.UpdateRealtimeStats", ex);
            }
        }
        [HarmonyPriority(Priority.Low)]
        private static void Budget_CalculateMonthlyCashFlow_Postfix(Budget __instance, ref double __result)
        {
            LivingBlocksMod? mod = LivingBlocksMod.Instance;
            if (mod == null || !mod.Settings.EnableFiscalUpkeepAndTaxBonus || __instance == null)
            {
                return;
            }
            try
            {
                double upkeepDollars = mod.Settings.EnableParcelExtensionEffects
                    ? mod.State.GetTotalMonthlyUpkeepMinor() / 100.0
                    : 0.0;
                double taxBonusDollars = 0.0;
                if (mod.Settings.EnableUniversityRdAndMegaprojects && mod.LatestRdBonuses.TaxYieldBonusBp > 0)
                {
                    double baseTax = Math.Max(0.0, __instance.totalTaxRevenue);
                    taxBonusDollars = baseTax * (mod.LatestRdBonuses.TaxYieldBonusBp / 10000.0);
                }
                double delta = taxBonusDollars - upkeepDollars;
                if (Math.Abs(delta) > 0.001)
                {
                    if (taxBonusDollars > 0.0)
                    {
                        __instance.totalTaxRevenue += taxBonusDollars;
                    }
                    if (upkeepDollars > 0.0)
                    {
                        __instance.totalExpenses += upkeepDollars;
                    }
                    __instance.monthlyCashFlow += delta;
                    __result += delta;
                }
            }
            catch (Exception ex)
            {
                mod.SafeHarmony?.ThrottledLogError("Budget.CalculateMonthlyCashFlow", ex);
            }
        }
    }
}