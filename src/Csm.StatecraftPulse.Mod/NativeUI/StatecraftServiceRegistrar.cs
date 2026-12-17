using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace Csm.StatecraftPulse.Mod.NativeUI
{
    /// <summary>
    /// Registers native civic buildings in safe free ServiceType slots 27..29 (strictly &lt; 32,
    /// matching World.GodLoop's List&lt;LotUnit&gt;[32] allocation) and clones native build-bar buttons
    /// into ToolManager._.eduHealthParent (27, 28) and ToolManager._.leisureParent (29).
    /// LotData.serviceSubTo is int[16]; custom lots are tracked in CustomLotSlots keyed by lotIndex
    /// and serviceSubTo is never written at index 16 or above.
    /// </summary>
    public sealed class StatecraftServiceRegistrar
    {
        public const int FirstSlot = 27;
        public const int LastSlot = 29;
        public const int CityHallSlot = 27;
        public const int CentralBankSlot = 28;
        public const int CourthouseSlot = 29;
        public const int ServiceSubToCapacity = 16;

        private static readonly string[] Labels =
        {
            "City Hall / Parliament",
            "Central Bank HQ",
            "Municipal Courthouse",
        };

        /// <summary>lot.data.lotIndex to custom slot (27..29). Replaces serviceSubTo for custom slots.</summary>
        public Dictionary<int, int> CustomLotSlots { get; } = new Dictionary<int, int>();

        public int RegisteredData { get; private set; }
        public int RegisteredPresets { get; private set; }
        public int RegisteredButtons { get; private set; }

        public static string PresetNameFor(int slot) => "None" + slot.ToString();

        public static string GetSlotLabel(int slot)
        {
            if (slot < FirstSlot || slot > LastSlot)
            {
                throw new ArgumentOutOfRangeException(nameof(slot));
            }

            return Labels[slot - FirstSlot];
        }

        public static string ParentFieldFor(int slot) => slot <= CentralBankSlot ? "eduHealthParent" : "leisureParent";

        public bool TryRegisterServiceDataAndPresets(Action<string> log)
        {
            RegisteredData = 0;
            RegisteredPresets = 0;
            bool dataOk = RegisterServiceTypeData(log);
            bool presetOk = RegisterPresets(log);
            return dataOk || presetOk;
        }

        public bool TryRegisterBuildBarButtons(Action<string> log)
        {
            RegisteredButtons = 0;
            Type? toolType = AccessTools.TypeByName("ToolManager");
            if (toolType == null)
            {
                log("[StatecraftBuildBar] ToolManager type not found; build bar skipped.");
                return false;
            }

            object? tool = AccessTools.Field(toolType, "_")?.GetValue(null);
            if (tool == null)
            {
                log("[StatecraftBuildBar] ToolManager._ is null; build bar skipped.");
                return false;
            }

            Type? designerType = AccessTools.TypeByName("LotDesigner");
            object? designer = designerType == null ? null : AccessTools.Field(designerType, "_")?.GetValue(null);

            for (int slot = FirstSlot; slot <= LastSlot; slot++)
            {
                string parentField = ParentFieldFor(slot);
                GameObject? parent = ResolveParent(tool, parentField);
                if (parent == null)
                {
                    log($"[StatecraftBuildBar] parent '{parentField}' missing for slot {slot}.");
                    continue;
                }

                string expectedName = PresetNameFor(slot);
                if (parent.transform.Find(expectedName) != null)
                {
                    RegisteredButtons++;
                    continue;
                }

                Button? template = parent.GetComponentInChildren<Button>(true);
                if (template == null)
                {
                    log($"[StatecraftBuildBar] no template button under '{parent.name}' for slot {slot}.");
                    continue;
                }

                Button clone = UnityEngine.Object.Instantiate(template, parent.transform);
                clone.name = expectedName;
                clone.gameObject.SetActive(true);
                clone.onClick.RemoveAllListeners();
                int capturedSlot = slot;
                clone.onClick.AddListener(() => OnSlotClicked(tool, designer, clone.gameObject, capturedSlot, log));
                RegisteredButtons++;
            }

            log($"[StatecraftBuildBar] registered {RegisteredButtons}/{LastSlot - FirstSlot + 1} civic service buttons (slots 27..29).");
            return RegisteredButtons > 0;
        }

        public void TrackLot(int lotIndex, int slot)
        {
            if (slot < FirstSlot || slot > LastSlot)
            {
                return;
            }

            CustomLotSlots[lotIndex] = slot;
        }

        public void UntrackLot(int lotIndex)
        {
            CustomLotSlots.Remove(lotIndex);
        }

        public void ClearTrackedLots()
        {
            CustomLotSlots.Clear();
        }

        public int CountLotsInSlot(int slot)
        {
            int count = 0;
            foreach (KeyValuePair<int, int> kv in CustomLotSlots)
            {
                if (kv.Value == slot) count++;
            }

            return count;
        }

        private bool RegisterServiceTypeData(Action<string> log)
        {
            Type? estate = AccessTools.TypeByName("EstateUtils");
            object? dataObj = estate == null ? null : AccessTools.Field(estate, "serviceTypeData")?.GetValue(null);
            if (!(dataObj is Array data))
            {
                log("[StatecraftService] EstateUtils.serviceTypeData not found; service data skipped.");
                return false;
            }

            object? template = FirstNonNull(data, ServiceSubToCapacity);
            if (template == null)
            {
                log("[StatecraftService] no template ServiceTypeData entry; service data skipped.");
                return false;
            }

            for (int slot = FirstSlot; slot <= LastSlot; slot++)
            {
                if (slot >= data.Length)
                {
                    log($"[StatecraftService] serviceTypeData length {data.Length} <= slot {slot}; skipped.");
                    continue;
                }

                object clone = CloneObject(template);
                Type? typeField = FieldTypeOf(clone, "serviceType");
                if (typeField == null)
                {
                    log("[StatecraftService] ServiceTypeData.serviceType field not found; entry skipped.");
                    continue;
                }

                object typed = typeField.IsEnum ? Enum.ToObject(typeField, slot) : (object)slot;
                SetFieldIfExists(clone, "serviceType", typed);
                SetFieldIfExists(clone, "locKey", "mod.statecraft." + PresetNameFor(slot));
                data.SetValue(clone, slot);
                RegisteredData++;
            }

            log($"[StatecraftService] serviceTypeData slots written: {RegisteredData}/{LastSlot - FirstSlot + 1}.");
            return RegisteredData > 0;
        }

        private bool RegisterPresets(Action<string> log)
        {
            Type? designerType = AccessTools.TypeByName("LotDesigner");
            object? designer = designerType == null ? null : AccessTools.Field(designerType, "_")?.GetValue(null);
            object? presetsObj = designer == null ? null : AccessTools.Field(designerType!, "servicePresets")?.GetValue(designer);
            if (presetsObj is not IList list)
            {
                log("[StatecraftService] LotDesigner._.servicePresets not an IList; presets skipped.");
                return false;
            }

            object? template = list.Count > 0 ? list[0] : null;
            if (template == null)
            {
                log("[StatecraftService] no template preset; presets skipped.");
                return false;
            }

            for (int slot = FirstSlot; slot <= LastSlot; slot++)
            {
                string name = PresetNameFor(slot);
                if (ContainsPreset(list, name))
                {
                    RegisteredPresets++;
                    continue;
                }

                object clone = CloneObject(template);
                if (!SetFieldIfExists(clone, "presetName", name))
                {
                    log($"[StatecraftService] LotDesignerPreset.presetName missing for {name}; skipped.");
                    continue;
                }

                list.Add(clone);
                RegisteredPresets++;
            }

            log($"[StatecraftService] servicePresets registered: {RegisteredPresets}/{LastSlot - FirstSlot + 1}.");
            return RegisteredPresets > 0;
        }

        private static void OnSlotClicked(object tool, object? designer, GameObject button, int slot, Action<string> log)
        {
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
                log($"[StatecraftBuildBar] slot {slot} click failed: {ex.Message}");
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

        private static object? FirstNonNull(Array data, int maxIndex)
        {
            int limit = Math.Min(data.Length, maxIndex);
            for (int i = 0; i < limit; i++)
            {
                object? item = data.GetValue(i);
                if (item != null) return item;
            }

            return null;
        }

        private static bool ContainsPreset(IList list, string presetName)
        {
            foreach (object? item in list)
            {
                if (item == null) continue;
                FieldInfo? f = AccessTools.Field(item.GetType(), "presetName");
                if (f != null && Equals(f.GetValue(item), presetName))
                {
                    return true;
                }
            }

            return false;
        }

        private static object CloneObject(object source)
        {
            MethodInfo? cloneMethod = typeof(object).GetMethod("MemberwiseClone", BindingFlags.Instance | BindingFlags.NonPublic);
            return cloneMethod != null ? cloneMethod.Invoke(source, null)! : source;
        }

        private static Type? FieldTypeOf(object target, string fieldName)
        {
            return AccessTools.Field(target.GetType(), fieldName)?.FieldType;
        }

        private static bool SetFieldIfExists(object target, string fieldName, object value)
        {
            FieldInfo? f = AccessTools.Field(target.GetType(), fieldName);
            if (f == null) return false;
            f.SetValue(target, value);
            return true;
        }
    }
}
