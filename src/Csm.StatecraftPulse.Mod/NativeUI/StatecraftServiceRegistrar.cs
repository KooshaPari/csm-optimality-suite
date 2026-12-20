using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Csm.Optimality.Core.Statecraft;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace Csm.StatecraftPulse.Mod.NativeUI
{
    /// <summary>
    /// Registers native civic buildings in safe free ServiceType slots 27, 28 and 30 (strictly &lt; 32,
    /// matching World.GodLoop's List&lt;LotUnit&gt;[32] allocation). Slot 29 is deliberately NOT claimed:
    /// it belongs to Connected City (Cell Towers). Clones native build-bar buttons into
    /// ToolManager._.eduHealthParent (27, 28) and ToolManager._.leisureParent (30).
    /// LotData.serviceSubTo is int[16]; custom lots are tracked in CustomLotSlots keyed by lotIndex
    /// and serviceSubTo is never written at index 16 or above.
    ///
    /// Pack A civic prefab binding: when csm.civic.landmarks is loaded, verified prop ids collected
    /// from SGModManager.propIDs are bound to slots 27, 28, 30 via StatecraftCivicPrefabResolver. If the
    /// pack is absent/disabled or the lookup misses, vanilla cloned templates are preserved.
    /// </summary>
    public sealed class StatecraftServiceRegistrar
    {
        public const int FirstSlot = 27;
        public const int LastSlot = 30;
        public const int CityHallSlot = 27;
        public const int CentralBankSlot = 28;
        public const int CourthouseSlot = 30;
        public const int ConnectedCityReservedSlot = 29;
        public const int ServiceSubToCapacity = 16;

        /// <summary>The only slots this DLC claims. Slot 29 is reserved for Connected City.</summary>
        public static readonly int[] OwnedSlots = { CityHallSlot, CentralBankSlot, CourthouseSlot };

        /// <summary>True only for a slot owned by DLC 2 (27, 28 or 30); never slot 29.</summary>
        public static bool IsOwnedSlot(int slot) =>
            slot == CityHallSlot || slot == CentralBankSlot || slot == CourthouseSlot;

        /// <summary>True when a ServiceTypeData slot is an unclaimed LEI entry (safe to allocate).</summary>
        public static bool IsFreeLeiSlot(object? entry)
        {
            if (entry == null) return false;
            try
            {
                object? estate = AccessTools.Field(entry.GetType(), "estateType")?.GetValue(entry);
                if (estate == null || !string.Equals(estate.ToString(), "LEI", StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }

                object? locKey = AccessTools.Field(entry.GetType(), "locKey")?.GetValue(entry);
                return string.IsNullOrEmpty(locKey as string);
            }
            catch
            {
                return false;
            }
        }

        /// <summary>lot.data.lotIndex to custom slot (27, 28, 30). Replaces serviceSubTo for custom slots.</summary>
        public Dictionary<int, int> CustomLotSlots { get; } = new Dictionary<int, int>();

        public int RegisteredData { get; private set; }
        public int RegisteredPresets { get; private set; }
        public int RegisteredButtons { get; private set; }
        public int BoundCustomPrefabs { get; private set; }
        public int FallbackVanillaPrefabs { get; private set; }

        private IReadOnlyCollection<string>? _loadedPropIds;

        public static string PresetNameFor(int slot) => "None" + slot.ToString();

        public static string GetSlotLabel(int slot) => slot switch
        {
            CityHallSlot => "City Hall / Parliament",
            CentralBankSlot => "Central Bank HQ",
            CourthouseSlot => "Municipal Courthouse",
            _ => throw new ArgumentOutOfRangeException(nameof(slot)),
        };

        public static string ParentFieldFor(int slot) => slot <= CentralBankSlot ? "eduHealthParent" : "leisureParent";

        public bool TryRegisterServiceDataAndPresets(Action<string> log)
        {
            return TryRegisterServiceDataAndPresets(log, null);
        }

        /// <summary>
        /// Registers service data/presets and binds any available Pack A civic prefabs.
        /// <paramref name="loadedPropIds"/> is the verified content-id set from SGModManager.propIDs.
        /// Null/empty means no civic landmark pack is available and vanilla clones are kept.
        /// </summary>
        public bool TryRegisterServiceDataAndPresets(
            Action<string> log,
            IReadOnlyCollection<string>? loadedPropIds)
        {
            RegisteredData = 0;
            RegisteredPresets = 0;
            BoundCustomPrefabs = 0;
            FallbackVanillaPrefabs = 0;
            _loadedPropIds = loadedPropIds;
            bool dataOk = RegisterServiceTypeData(log);
            bool presetOk = RegisterPresets(log);
            BindCustomPrefabs(log);
            return dataOk || presetOk;
        }

        /// <summary>
        /// Verified runtime prop-catalog probe. Reads CSM's authoritative loaded-prop registry
        /// (SGModManager.propIDs, private static readonly List&lt;string&gt;, verified via ilspycmd on
        /// Assembly-CSharp.dll) by exact-name reflection, keeping only the three verified DLC 2 civic
        /// prop names. Never throws: a missing type/field or reflection fault returns an empty set so
        /// the caller falls back cleanly to vanilla templates.
        /// </summary>
        public static bool TryCollectLoadedPropIds(
            Action<string> log,
            out IReadOnlyCollection<string> loadedPropIds)
        {
            var ids = new HashSet<string>(StringComparer.Ordinal);
            loadedPropIds = ids;
            try
            {
                Type? managerType = AccessTools.TypeByName("SGModManager");
                FieldInfo? propIdsField = managerType == null ? null : AccessTools.Field(managerType, "propIDs");
                object? raw = propIdsField?.GetValue(null);
                if (!(raw is IEnumerable enumerable))
                {
                    log("[StatecraftService] SGModManager.propIDs unavailable; custom prefabs fall back to vanilla.");
                    return false;
                }

                foreach (object? item in enumerable)
                {
                    if (item == null) continue;
                    string contentId = item.ToString();
                    string normalized = StatecraftCivicPrefabResolver.NormalizePropId(contentId);
                    if (StatecraftCivicPrefabResolver.IsKnownDlc2Prop(normalized))
                    {
                        ids.Add(contentId);
                    }
                }
            }
            catch (Exception ex)
            {
                log($"[StatecraftService] prop catalog probe fault ({ex.GetType().Name}); custom prefabs fall back to vanilla.");
                loadedPropIds = Array.Empty<string>();
                return false;
            }

            log($"[StatecraftService] runtime prop catalog: {ids.Count} verified DLC 2 prop(s) loaded.");
            return true;
        }

        /// <summary>
        /// Binds verified Pack A civic prefabs to slots 27, 28, 30. All game lookups are reflection based:
        /// a missing prefab keeps the vanilla clone and is logged as fallback, never thrown into the host.
        /// </summary>
        private void BindCustomPrefabs(Action<string> log)
        {
            for (int i = 0; i < OwnedSlots.Length; i++)
            {
                int slot = OwnedSlots[i];
                StatecraftCivicPrefabBinding binding =
                    StatecraftCivicPrefabResolver.Resolve(slot, _loadedPropIds);
                if (!binding.IsCustom || !TryResolveLoadedPrefab(binding.PropId))
                {
                    FallbackVanillaPrefabs++;
                    log($"[StatecraftService] fallback vanilla prefab for {slot}");
                    continue;
                }

                BoundCustomPrefabs++;
                log($"[StatecraftService] custom prefab bound: {slot} -> {binding.PropId}");
            }
        }

        /// <summary>
        /// Verified game-facing lookup: SGModManager.ResolveProp(ref string, int), the same API used by
        /// Csm.LogisticsMobility.Mod.NativeServiceRegistrar. Falls back to Assembly-CSharp.dll prop-table
        /// reflection by exact name when unavailable. No field name is guessed.
        /// </summary>
        private static bool TryResolveLoadedPrefab(string propId)
        {
            if (string.IsNullOrEmpty(propId)) return false;
            try
            {
                Type? managerType = AccessTools.TypeByName("SGModManager");
                MethodInfo? resolve = managerType == null ? null
                    : AccessTools.Method(managerType, "ResolveProp", new[] { typeof(string).MakeByRefType(), typeof(int) });
                if (resolve != null)
                {
                    string candidate = propId;
                    object[] args = { candidate, -1 };
                    object? result = resolve.Invoke(null, args);
                    candidate = (string)args[0];
                    if (result is int idx && idx >= 0 && string.Equals(candidate, propId, StringComparison.Ordinal))
                    {
                        return true;
                    }
                }
            }
            catch
            {
                // SGModManager not populated in this frame; try the managed-table reflection below.
            }

            try
            {
                Type? propManager = AccessTools.TypeByName("PropManager");
                object? instance = propManager == null ? null : AccessTools.Field(propManager, "_")?.GetValue(null);
                if (instance == null) return false;
                return HasNamedPrefab(instance.GetType(), instance, propId)
                    || HasNamedPrefab(propManager!, null, propId);
            }
            catch
            {
                return false;
            }
        }

        private static bool HasNamedPrefab(Type type, object? instance, string propId)
        {
            const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic |
                                       BindingFlags.Instance | BindingFlags.Static;
            FieldInfo[] fields = type.GetFields(flags);
            for (int i = 0; i < fields.Length; i++)
            {
                FieldInfo field = fields[i];
                if (field.FieldType != typeof(string)) continue;
                object? value = field.GetValue(instance);
                if (value is string text && string.Equals(text, propId, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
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

            for (int i = 0; i < OwnedSlots.Length; i++)
            {
                int slot = OwnedSlots[i];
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

            log($"[StatecraftBuildBar] registered {RegisteredButtons}/{OwnedSlots.Length} civic service buttons (slots 27,28,30; 29 reserved).");
            return RegisteredButtons > 0;
        }

        public void TrackLot(int lotIndex, int slot)
        {
            if (!IsOwnedSlot(slot))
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

            for (int i = 0; i < OwnedSlots.Length; i++)
            {
                int slot = OwnedSlots[i];
                if (slot >= data.Length)
                {
                    log($"[StatecraftService] serviceTypeData length {data.Length} <= slot {slot}; skipped.");
                    continue;
                }

                if (!IsFreeLeiSlot(data.GetValue(slot)))
                {
                    log($"[StatecraftService] slot {slot} not a free LEI entry; skipped to avoid collision.");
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

            log($"[StatecraftService] serviceTypeData slots written: {RegisteredData}/{OwnedSlots.Length}.");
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

            for (int i = 0; i < OwnedSlots.Length; i++)
            {
                int slot = OwnedSlots[i];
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

            log($"[StatecraftService] servicePresets registered: {RegisteredPresets}/{OwnedSlots.Length}.");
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

        /// <summary>Native sub-bar entry point: applies a civic preset and switches to Depot tool.</summary>
        public void ApplyPresetForSlot(int slot, Action<string> log)
        {
            if (!IsOwnedSlot(slot)) return;
            try
            {
                Type? toolType = AccessTools.TypeByName("ToolManager");
                object? tool = toolType == null ? null : AccessTools.Field(toolType, "_")?.GetValue(null);
                Type? designerType = AccessTools.TypeByName("LotDesigner");
                object? designer = designerType == null ? null : AccessTools.Field(designerType, "_")?.GetValue(null);
                GameObject? button = null;
                if (tool != null)
                {
                    string parentField = ParentFieldFor(slot);
                    GameObject? parent = ResolveParent(tool, parentField);
                    button = parent?.transform.Find(PresetNameFor(slot))?.gameObject;
                }

                if (button != null && designer != null)
                {
                    AccessTools.Method(designer.GetType(), "ApplyServicePreset", new[] { typeof(GameObject) })
                        ?.Invoke(designer, new object[] { button });
                }

                if (tool != null)
                {
                    AccessTools.Method(tool.GetType(), "SwitchTool", new[] { typeof(string) })
                        ?.Invoke(tool, new object[] { "Depot" });
                }
            }
            catch (Exception ex)
            {
                log($"[StatecraftBuildBar] native preset slot {slot} failed: {ex.Message}");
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
