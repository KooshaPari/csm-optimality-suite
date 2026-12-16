using System;
using Csm.Optimality.Shared;
using HarmonyLib;
using UnityEngine;

namespace Csm.LivingBlocks.Mod.HarmonyShims
{
    /// <summary>
    /// Guarded 2A soft-stacking Harmony postfixes for CSM: District Placemaker &amp; Platter.
    /// Does NOT touch Budget, Economy, Research, or LotUtils QoL/LandValue (yielding cleanly to
    /// CSM Fair Budget, Research Tree, Plots Plus+, and CSM Smart Growth).
    /// </summary>
    internal static class LivingBlocksPatches
    {
        public static void RegisterAll(SafeHarmony safe)
        {
            safe.PatchPostfix(
                typeof(LotBuilding),
                nameof(LotBuilding.PickStyles),
                new[] { typeof(LotUnit), typeof(Vector2Int) },
                typeof(LivingBlocksPatches),
                nameof(LotBuilding_PickStyles_Postfix),
                Priority.Low);
        }

        [HarmonyPriority(Priority.Low)]
        private static void LotBuilding_PickStyles_Postfix(LotUnit lu)
        {
            LivingBlocksMod? mod = LivingBlocksMod.Instance;
            if (mod == null || !mod.Settings.AutoApplyStyleRulesOnLotBuilt || lu == null || lu.data == null)
            {
                return;
            }

            try
            {
                mod.TryApplyMatchingStyleRuleToLot(lu, callUpdateLot: false);
            }
            catch (Exception ex)
            {
                mod.SafeHarmony?.ThrottledLogError("LotBuilding.PickStyles", ex);
            }
        }
    }
}
