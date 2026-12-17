using System;
using Csm.Optimality.Shared;
using HarmonyLib;

namespace Csm.LogisticsMobility.Mod.HarmonyShims
{
    /// <summary>
    /// Coroutine-safe Harmony hooks for <see cref="NonMonetaryConstructionGate"/>.
    /// Targets non-coroutine methods called by <c>Economy.DevelopLot()</c>:
    /// - <c>Economy.FloorsToBuild</c> postfix: evaluates material readiness; returns <c>-1</c> to defer
    ///   construction without burning pass budget or removing the lot from future <c>World.GodLoop</c> passes.
    /// - <c>Economy.ReserveDemand</c> postfix: consumes FIFO physical material lots right before
    ///   <c>LotUnit.ConstructBuilding</c> starts.
    /// </summary>
    internal static class ConstructionGatePatches
    {
        public static void RegisterAll(SafeHarmony safe)
        {
            safe.PatchPostfix(
                typeof(Economy),
                "FloorsToBuild",
                new[] { typeof(LotUnit), typeof(EstateType), typeof(int).MakeByRefType() },
                typeof(ConstructionGatePatches),
                nameof(Economy_FloorsToBuild_Postfix),
                Priority.Low);

            safe.PatchPostfix(
                typeof(Economy),
                "ReserveDemand",
                new[] { typeof(LotUnit), typeof(EstateType), typeof(int) },
                typeof(ConstructionGatePatches),
                nameof(Economy_ReserveDemand_Postfix),
                Priority.Low);
        }

        [HarmonyPriority(Priority.Low)]
        private static void Economy_FloorsToBuild_Postfix(LotUnit chosen, EstateType estateToBuild, ref int __result)
        {
            if (__result <= 0 || chosen == null || chosen.data == null)
            {
                return;
            }

            LogisticsMobilityMod? mod = LogisticsMobilityMod.Instance;
            if (mod == null || !mod.Settings.EnableNonMonetaryConstructionGate)
            {
                return;
            }

            try
            {
                __result = mod.GateBridge.EvaluateLotDevelopment(
                    chosen.data.lotIndex,
                    estateToBuild.ToString(),
                    chosen.data.xSize,
                    chosen.data.zSize,
                    __result,
                    chosen.data.center.x,
                    chosen.data.center.z,
                    out _);
            }
            catch (Exception ex)
            {
                mod.SafeHarmony?.ThrottledLogError("Economy.FloorsToBuild", ex);
            }
        }

        [HarmonyPriority(Priority.Low)]
        private static void Economy_ReserveDemand_Postfix(LotUnit chosen)
        {
            if (chosen == null || chosen.data == null)
            {
                return;
            }

            LogisticsMobilityMod? mod = LogisticsMobilityMod.Instance;
            if (mod == null || !mod.Settings.EnableNonMonetaryConstructionGate)
            {
                return;
            }

            try
            {
                mod.GateBridge.CommitLotConstruction(chosen.data.lotIndex);
            }
            catch (Exception ex)
            {
                mod.SafeHarmony?.ThrottledLogError("Economy.ReserveDemand", ex);
            }
        }
    }
}
