using System;
using Csm.Optimality.Shared;
using Csm.Optimality.Core.Eras;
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
    /// Civic identities 27/28/30 are logical only. Allocate physical free LEI slots below
    /// 32 at scene readiness, excluding other DLCs (16..22) and Connected City (29/30).
    /// Keep lot tracking and prop resolution logical, translating only at game boundaries.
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

        /// <summary>Stable logical identities, not physical ServiceType indices.</summary>
        public static readonly int[] OwnedSlots = { CityHallSlot, CentralBankSlot, CourthouseSlot };

        /// <summary>True only for a logical DLC 2 identity (27, 28 or 30).</summary>
        public static bool IsOwnedSlot(int slot) =>
            slot == CityHallSlot || slot == CentralBankSlot || slot == CourthouseSlot;

        private readonly Dictionary<int, int> _logicalToPhysical = new Dictionary<int, int>();

        public int PhysicalSlotFor(int logical) =>
            _logicalToPhysical.TryGetValue(logical, out int physical) ? physical : -1;

        public int LogicalSlotFor(int physical)
        {
            foreach (var pair in _logicalToPhysical)
                if (pair.Value == physical) return pair.Key;
            return -1;
        }

        private static bool IsOurEntry(object? entry, int logical) => entry != null &&
            Equals(AccessTools.Field(entry.GetType(), "locKey")?.GetValue(entry),
                "mod.statecraft." + PresetNameFor(logical));

        private void AllocatePhysicalSlots(Array data)
        {
            // Re-discover our own claims after scene/table recreation, without treating
            // another mod's occupied slot as ours or shuffling identities on repeated calls.
            _logicalToPhysical.Clear();
            foreach (int logical in OwnedSlots)
                for (int physical = 0; physical < Math.Min(data.Length, 32); physical++)
                    if (!CivicServiceSlotPolicy.IsReserved(physical) && IsOurEntry(data.GetValue(physical), logical))
                    {
                        _logicalToPhysical[logical] = physical;
                        break;
                    }
            int[] free = CivicServiceSlotPolicy.Discover(data.Length,
                slot => !_logicalToPhysical.ContainsValue(slot) && IsFreeLeiSlot(data.GetValue(slot)));
            int next = 0;
            foreach (int logical in OwnedSlots)
                if (!_logicalToPhysical.ContainsKey(logical) && next < free.Length)
                    _logicalToPhysical[logical] = free[next++];
        }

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

                int physical = PhysicalSlotFor(slot);
                if (physical < 0) continue;
                string expectedName = PresetNameFor(physical);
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

            log($"[StatecraftBuildBar] registered {RegisteredButtons}/{OwnedSlots.Length} civic service buttons (dynamic physical slots; 29/30 reserved).");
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

            AllocatePhysicalSlots(data);
            for (int i = 0; i < OwnedSlots.Length; i++)
            {
                int slot = OwnedSlots[i];
                int physical = PhysicalSlotFor(slot);
                if (physical < 0 || physical >= data.Length)
                {
                    log($"[StatecraftService] no free physical slot for logical service {slot}; skipped.");
                    continue;
                }

                if (IsOurEntry(data.GetValue(physical), slot))
                {
                    RegisteredData++;
                    continue;
                }
                if (!IsFreeLeiSlot(data.GetValue(physical)))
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

                object typed = typeField.IsEnum ? Enum.ToObject(typeField, physical) : (object)physical;
                SetFieldIfExists(clone, "serviceType", typed);
                SetFieldIfExists(clone, "locKey", "mod.statecraft." + PresetNameFor(slot));
                data.SetValue(clone, physical);
                log($"[StatecraftService] logical {slot} -> physical {physical}");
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
                int physical = PhysicalSlotFor(slot);
                if (physical < 0) continue;
                string name = PresetNameFor(physical);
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

        public static bool IsEraAllowed(int slot) => CrossModBus.GetEraProgressionSnapshot().IsInstitutionAllowed(
            EraCivicInstitution.TownHall) && (slot != CentralBankSlot ||
                CrossModBus.GetEraProgressionSnapshot().ActiveEra >= EraId.Era2_EarlyIndustrial);

        private static void OnSlotClicked(object tool, object? designer, GameObject button, int slot, Action<string> log)
        {
            if (!IsEraAllowed(slot))
            {
                EraProgressionControls.ShowFeedback(button, "Institution locked. " + EraProgressionControls.Describe(), log);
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
                log($"[StatecraftBuildBar] slot {slot} click failed: {ex.Message}");
            }
        }

        /// <summary>Native sub-bar entry point: applies a civic preset and switches to Depot tool.</summary>
        public void ApplyPresetForSlot(int slot, Action<string> log)
        {
            if (!IsOwnedSlot(slot)) return;
            if (!IsEraAllowed(slot))
            {
                var anchor = GameObject.Find("CsmStatecraftCivicBar");
                if (anchor != null) EraProgressionControls.ShowFeedback(anchor, "Institution locked. " + EraProgressionControls.Describe(), log);
                return;
            }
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
                    button = parent?.transform.Find(PresetNameFor(PhysicalSlotFor(slot)))?.gameObject;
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
