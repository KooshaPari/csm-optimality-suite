using System;
using Csm.Optimality.Core.Logistics;
using Csm.Optimality.Shared;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace Csm.LogisticsMobility.Mod.NativeUI
{
    /// <summary>
    /// Clones native service buttons into ToolManager parents for custom ServiceType slots 17..26.
    /// Slots stay strictly below 32 (World.GodLoop allocates new List&lt;LotUnit&gt;[32]).
    /// Game members are resolved by name at runtime; anything missing is logged and skipped.
    /// </summary>
    public sealed class NativeBuildBarRegistrar
    {
        public const int FirstSlot = 17;
        public const int LastSlot = 26;

        private static readonly string[] Labels =
        {
            "Highway Customs",
            "Ped/Bike Gate",
            "Shoreline Harbor",
            "Rail/Subway Portal",
            "Airspace Cargo",
            "Resource Extractor",
            "Refinery/Mill",
            "Warehouse",
            "W&R Distribution Office",
            "District Heating",
        };

        public int LastRegisteredCount { get; private set; }

        public static string GetSlotLabel(int slot)
        {
            if (slot < FirstSlot || slot > LastSlot)
            {
                throw new ArgumentOutOfRangeException(nameof(slot));
            }

            return Labels[slot - FirstSlot];
        }

        /// <summary>Transport parent for 17..21, utility parent for 22..26.</summary>
        public static string ParentFieldFor(int slot) => slot <= 21 ? "transportParent" : "utilityParent";

        public bool TryRegister(Action<string> log)
        {
            LastRegisteredCount = 0;
            Type? toolType = AccessTools.TypeByName("ToolManager");
            if (toolType == null)
            {
                log("[BuildBar] ToolManager type not found; build bar skipped.");
                return false;
            }

            object? tool = AccessTools.Field(toolType, "_")?.GetValue(null);
            if (tool == null)
            {
                log("[BuildBar] ToolManager._ is null; build bar skipped.");
                return false;
            }

            Type? designerType = AccessTools.TypeByName("LotDesigner");
            object? designer = designerType == null ? null : AccessTools.Field(designerType, "_")?.GetValue(null);

            for (int slot = FirstSlot; slot <= LastSlot; slot++)
            {
                GameObject? parent = ResolveParent(tool, ParentFieldFor(slot));
                if (parent == null)
                {
                    log($"[BuildBar] parent '{ParentFieldFor(slot)}' missing for slot {slot}.");
                    continue;
                }

                Button? template = parent.GetComponentInChildren<Button>(true);
                if (template == null)
                {
                    log($"[BuildBar] no template button under '{parent.name}' for slot {slot}.");
                    continue;
                }

                Button clone = UnityEngine.Object.Instantiate(template, parent.transform);
                clone.name = "None" + slot.ToString();
                clone.gameObject.SetActive(true);
                clone.onClick.RemoveAllListeners();
                int captured = slot;
                clone.onClick.AddListener(() => OnSlotClicked(tool, designer, clone.gameObject, captured, log));
                LastRegisteredCount++;
            }

            log($"[BuildBar] registered {LastRegisteredCount}/{LastSlot - FirstSlot + 1} custom service buttons.");
            return LastRegisteredCount > 0;
        }

        public static bool IsSlotAllowed(int slot)
        {
            OutsideConnectionMode? mode = slot switch
            {
                17 => OutsideConnectionMode.HighwayCustoms,
                18 => OutsideConnectionMode.PedBikeBorderGate,
                19 => OutsideConnectionMode.ShorelineHarbor,
                20 => OutsideConnectionMode.HeavyRailPortal,
                21 => OutsideConnectionMode.AirspaceCargoGateway,
                _ => null
            };
            return !mode.HasValue || CrossModBus.GetEraProgressionSnapshot().IsOutsideModeAllowed(mode.Value);
        }

        private static void OnSlotClicked(object tool, object? designer, GameObject button, int slot, Action<string> log)
        {
            if (!IsSlotAllowed(slot))
            {
                EraProgressionControls.ShowFeedback(button, "Locked outside connection. " + EraProgressionControls.Describe(), log);
                return;
            }
            try
            {
                if (designer != null)
                {
                    AccessTools.Method(designer.GetType(), "ApplyServicePreset", new[] { typeof(GameObject) })
                        ?.Invoke(designer, new object[] { button });
                }

                AccessTools.Method(tool.GetType(), "SwitchTool", new[] { typeof(string) })
                    ?.Invoke(tool, new object[] { "Depot" });
            }
            catch (Exception ex)
            {
                log($"[BuildBar] slot {slot} click failed: {ex.Message}");
            }
        }

        private static GameObject? ResolveParent(object tool, string fieldName)
        {
            object? value = AccessTools.Field(tool.GetType(), fieldName)?.GetValue(tool);
            if (value is GameObject go)
            {
                return go;
            }

            return (value as Component)?.gameObject;
        }
    }
}
