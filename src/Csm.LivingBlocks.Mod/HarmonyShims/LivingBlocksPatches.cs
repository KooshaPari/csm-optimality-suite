using System;
using Csm.LivingBlocks.Mod.NativeUI;
using Csm.Optimality.Core.CrossDlc;
using Csm.Optimality.Core.Eras;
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
        public static void RegisterAll(SGCodeMod mod, SafeHarmony safe)
        {
            safe.PatchPostfix(
                typeof(LotBuilding),
                nameof(LotBuilding.PickStyles),
                new[] { typeof(LotUnit), typeof(Vector2Int) },
                typeof(LivingBlocksPatches),
                nameof(LotBuilding_PickStyles_Postfix),
                Priority.Low);

            // DLC 3 native 'CsmDistrictStyle' InfoView (Indicator 102) bars + decal restore.
            safe.PatchPostfix(
                typeof(Overlays),
                "GetBuildingBar",
                DistrictOverlayRegistrar.GetBuildingBarParameterTypes(),
                typeof(DistrictOverlayRegistrar),
                nameof(DistrictOverlayRegistrar.GetBuildingBar_Postfix),
                Priority.Low);

            safe.PatchPostfix(
                typeof(Census),
                nameof(Census.ShowLotData),
                new[] { typeof(LotUnit) },
                typeof(LivingBlocksPatches),
                nameof(Census_ShowLotData_Postfix),
                Priority.Low);

            RegisterTurnOffOverlaysPrefix(mod, safe);
        }

        private static void RegisterTurnOffOverlaysPrefix(SGCodeMod mod, SafeHarmony safe)
        {
            try
            {
                System.Reflection.MethodInfo? target =
                    AccessTools.Method(typeof(Overlays), nameof(Overlays.TurnOffAllOverlays), Type.EmptyTypes);
                System.Reflection.MethodInfo? prefix =
                    AccessTools.Method(typeof(DistrictOverlayRegistrar), nameof(DistrictOverlayRegistrar.TurnOffAllOverlays_Prefix));
                Harmony? harmony = mod.Harmony;
                if (harmony != null && target != null && prefix != null)
                {
                    harmony.Patch(target, prefix: new HarmonyMethod(prefix) { priority = Priority.Normal });
                }
            }
            catch (Exception ex)
            {
                safe.ThrottledLogError("Overlays.TurnOffAllOverlays prefix", ex);
            }
        }

        [HarmonyPriority(Priority.Low)]
        private static void Census_ShowLotData_Postfix(LotUnit lu)
        {
            LivingBlocksMod? mod = LivingBlocksMod.Instance;
            if (mod == null || lu == null || lu.data == null)
            {
                return;
            }

            // District/style info is surfaced through the native overlay bars; cache the score
            // so the inspected lot shows its district style dominance in the 3D bar.
            DistrictOverlayRegistrar.SetLotScore(
                lu.data.lotIndex,
                Mathf.Clamp((lu.data.buildingSetID ?? string.Empty).Length > 0 ? 100f : 50f, 0f, 100f),
                1);

            EraLogisticsBusSnapshot? era = CrossModBus.GetEraLogisticsSnapshot();
            string badge = era.HasValue
                ? CrossDlcFeedbackEngine.FormatEraBadgeText(true, era.Value.Era, SettlementLevel.Metropolis, 0, era.Value.DeferredLotCount)
                : CrossDlcFeedbackEngine.FormatEraBadgeText(false, EraId.Era4_Contemporary, SettlementLevel.Metropolis, 0, 0);
            SGModAPI.Notify("[Cross-DLC] " + badge, 3f);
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
