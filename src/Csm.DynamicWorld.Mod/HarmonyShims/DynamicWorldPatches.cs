using System;
using Csm.Optimality.Core.DynamicWorld;
using Csm.Optimality.Shared;
using HarmonyLib;
using UnityEngine;
namespace Csm.DynamicWorld.Mod.HarmonyShims
{
    /// <summary>
    /// Guarded 2A soft-stacking Harmony postfixes for CSM: Dynamic World.
    /// Applies active festival QoL lift and accumulated monthly festival tourism revenue additively at Priority.Low.
    /// </summary>
    internal static class DynamicWorldPatches
    {
        public static void RegisterAll(SafeHarmony safe)
        {
            safe.PatchPostfix(
                typeof(Budget),
                nameof(Budget.CalculateMonthlyCashFlow),
                Type.EmptyTypes,
                typeof(DynamicWorldPatches),
                nameof(Budget_CalculateMonthlyCashFlow_Postfix),
                Priority.Low);
            safe.PatchPostfix(
                typeof(LotUtils),
                nameof(LotUtils.UpdateQualityOfLifeScore),
                new[] { typeof(LotUnit) },
                typeof(DynamicWorldPatches),
                nameof(LotUtils_UpdateQualityOfLifeScore_Postfix),
                Priority.Low);
        }
        [HarmonyPriority(Priority.Low)]
        private static void Budget_CalculateMonthlyCashFlow_Postfix(Budget __instance, ref double __result)
        {
            DynamicWorldMod? mod = DynamicWorldMod.Instance;
            if (mod == null || !mod.Settings.EnableCivicFestivals || __instance == null)
            {
                return;
            }
            try
            {
                double festivalTourismDollars = mod.LastCompletedMonthFestivalTourismMinor / 100.0;
                if (festivalTourismDollars > 0.01)
                {
                    __instance.totalTaxRevenue += festivalTourismDollars;
                    __instance.monthlyCashFlow += festivalTourismDollars;
                    __result += festivalTourismDollars;
                }
            }
            catch (Exception ex)
            {
                mod.SafeHarmony?.ThrottledLogError("Budget.CalculateMonthlyCashFlow", ex);
            }
        }
        [HarmonyPriority(Priority.Low)]
        private static void LotUtils_UpdateQualityOfLifeScore_Postfix(LotUnit lu)
        {
            DynamicWorldMod? mod = DynamicWorldMod.Instance;
            if (mod == null || !mod.Settings.EnableCivicFestivals || lu == null || lu.data == null)
            {
                return;
            }
            try
            {
                ActiveFestivalEvent? fest = mod.LatestDayResult?.ActiveFestival;
                if (fest != null && fest.QoLBoostBp > 0)
                {
                    lu.realtime.qualityOfLife = Mathf.Clamp(lu.realtime.qualityOfLife + (fest.QoLBoostBp / 100f), 0f, 100f);
                }
            }
            catch (Exception ex)
            {
                mod.SafeHarmony?.ThrottledLogError("LotUtils.UpdateQualityOfLifeScore", ex);
            }
        }
    }
}