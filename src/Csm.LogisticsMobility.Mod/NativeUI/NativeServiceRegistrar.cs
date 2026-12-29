using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Csm.Optimality.Core.Logistics;
using Csm.Optimality.Core.Statecraft;
using HarmonyLib;

namespace Csm.LogisticsMobility.Mod.NativeUI
{
    /// <summary>
    /// Registers real simulation data for ten custom logistics services by cloning an existing
    /// vanilla EstateUtils.serviceTypeData entry and LotDesigner.servicePresets entry, then
    /// renaming them via reflection. Nothing is guessed: every member is looked up by name and a
    /// miss is logged, not written around. Physical ServiceType slots stay strictly below 32
    /// (World.GodLoop ceiling) and are allocated DYNAMICLY from the verified free LEI pool
    /// [23,24,25,26,4,5,7], never the colliding slots 16..22 (other DLCs) or 29/30 (Connected City).
    /// The logical slots 17..26 remain the stable service identity used by PackPrefabResolver and
    /// by tests: only the game-facing physical ServiceType slot is dynamic.
    /// LotData.serviceSubTo is int[16]; custom lots are tracked in CustomLotSlots keyed by lotIndex
    /// and serviceSubTo is never written at index 16 or above.
    ///
    /// Pack F/A custom prefab binding: when the pack is loaded, each slot's verified custom prop id
    /// is resolved through <see cref="PackPrefabResolver"/> and the registered prefab is looked up
    /// by SGModManager.ResolveProp / Assembly-CSharp.dll field reflection. If the pack is absent or
    /// the lookup misses, the vanilla cloned placeholder is preserved and logged as fallback.
    /// </summary>
    public sealed class NativeServiceRegistrar
    {
        public const int FirstSlot = 17;
        public const int LastSlot = 26;
        public const int ServiceSubToCapacity = 16;

        /// <summary>Verified free ServiceType pool (LEI entries, none owned by other DLCs).</summary>
        public static readonly int[] PreferredFreeSlots = { 23, 24, 25, 26, 4, 5, 7 };

        /// <summary>
        /// Slots DLC 1 must never claim: 16..22 (other DLCs), 29 (Connected City / Cell Towers),
        /// 30 (Connected City / Data Centers), and 27/28/31 (DLC 2 preferred pool). Excluding these makes DLC 1 skip
        /// rather than steal a slot another owned mod needs.
        /// </summary>
        public static bool IsCollisionSlot(int slot) =>
            CivicServiceSlotPolicy.IsReserved(slot) || CivicServiceSlotPolicy.IsCivicPreferred(slot);

        /// <summary>logical service slot (17..26) to dynamically chosen physical ServiceType slot.</summary>
        private readonly Dictionary<int, int> _logicalToPhysical = new Dictionary<int, int>();

        /// <summary>Returns the physical slot claimed for a logical service, or -1 when unallocated.</summary>
        public int PhysicalSlotFor(int logicalSlot) =>
            _logicalToPhysical.TryGetValue(logicalSlot, out int physical) ? physical : -1;

        /// <summary>Returns the logical service for a physical game ServiceType, or -1.</summary>
        public int LogicalSlotFor(int physicalSlot)
        {
            foreach (KeyValuePair<int, int> kv in _logicalToPhysical)
            {
                if (kv.Value == physicalSlot) return kv.Key;
            }

            return -1;
        }

        /// <summary>Tracks a lot placed with a physical ServiceType, mapping it back to logical service.</summary>
        public void TrackPhysicalLot(int lotIndex, int physicalSlot)
        {
            int logical = LogicalSlotFor(physicalSlot);
            if (logical >= 0) CustomLotSlots[lotIndex] = logical;
        }

        /// <summary>True when a ServiceTypeData entry is a free LEI slot (safe to claim).</summary>
        private static bool IsFreeLeiSlot(object? entry)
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

        /// <summary>
        /// Allocates one free physical slot per logical service from PreferredFreeSlots, skipping
        /// any slot that is not a free LEI entry at runtime. Falls back to any other free LEI slot
        /// below 32 when the preferred pool is exhausted. Never touches collision slots.
        /// </summary>
        private void AllocatePhysicalSlots(Array data, Action<string> log)
        {
            _logicalToPhysical.Clear();
            var used = new HashSet<int>();
            foreach (int candidate in PreferredFreeSlots)
            {
                if (candidate >= 0 && candidate < data.Length && !used.Contains(candidate)
                    && IsFreeLeiSlot(data.GetValue(candidate)) && !IsCollisionSlot(candidate))
                {
                    used.Add(candidate);
                }
            }

            for (int slot = 0; slot < Math.Min(data.Length, 32) && used.Count < (LastSlot - FirstSlot + 1); slot++)
            {
                if (IsCollisionSlot(slot) || used.Contains(slot)) continue;
                if (IsFreeLeiSlot(data.GetValue(slot))) used.Add(slot);
            }

            int index = 0;
            foreach (int physical in used)
            {
                if (index >= LastSlot - FirstSlot + 1) break;
                int logical = FirstSlot + index;
                _logicalToPhysical[logical] = physical;
                index++;
            }

            log($"[Service] dynamic slot map: {_logicalToPhysical.Count}/10 logical services allocated " +
                $"from free LEI pool (collision slots 16..22,29/30 and civic pool 27/28/31 excluded).");
        }

        /// <summary>lot.data.lotIndex to custom slot. Replaces serviceSubTo for custom slots.</summary>
        public Dictionary<int, int> CustomLotSlots { get; } = new Dictionary<int, int>();

        public ServicePlacementRoute PlacementRouteFor(int logicalSlot) =>
            ServicePlacementRoute.Resolve(logicalSlot, PhysicalSlotFor(logicalSlot), _loadedPropIds, _eraHintsLoaded);

        public string PlacementStatus
        {
            get
            {
                int props = 0;
                for (int slot = FirstSlot; slot <= LastSlot; slot++)
                    if (PlacementRouteFor(slot).Tool == "Props") props++;
                return $"{RegisteredData}/10 service lots, {props}/10 verified Props fallbacks, {10 - RegisteredData - props}/10 unavailable. Props are decorative, not simulated service lots.";
            }
        }

        public bool TryActivatePlacement(int logicalSlot, Action<string> log)
        {
            ServicePlacementRoute route = PlacementRouteFor(logicalSlot);
            string status;
            bool activated = false;
            try
            {
                if (ToolManager._ == null || LotTool._ == null || (route.Tool == "Depot" && LotDesigner._ == null))
                    throw new InvalidOperationException("Native placement tools are not ready");
                activated = route.TryActivate(
                    id =>
                    {
                        string candidate = id;
                        int index = SGModManager.ResolveProp(ref candidate, -1);
                        return string.Equals(candidate, id, StringComparison.Ordinal) ? index : -1;
                    },
                    tool => ToolManager._.SwitchTool(tool),
                    index =>
                    {
                        ToolManager._.propTool.enabled = true;
                        ToolManager._.propTool.SelectNewPropType(index);
                    },
                    physical =>
                    {
                        // ApplyServicePreset parses the button name as an enum, not a preset name.
                        var button = new UnityEngine.GameObject(physical.ToString());
                        try { LotDesigner._.ApplyServicePreset(button); }
                        finally { UnityEngine.Object.Destroy(button); }
                    });
                status = activated
                    ? (route.Tool == "Props"
                        ? $"Service {logicalSlot}: Props fallback selected {route.PropId}. Decorative prop only, not a simulated service lot."
                        : $"Service {logicalSlot}: Depot selected physical service {route.PhysicalSlot}.")
                    : $"Service {logicalSlot}: unavailable. No free service slot and matching verified loaded prop could not be selected. Enable the matching DLC 1 pack.";
            }
            catch (Exception ex)
            {
                status = $"Service {logicalSlot}: placement unavailable ({ex.GetType().Name}: {ex.Message}).";
            }
            log("[ServicePlacement] " + status);
            if (LotTool._ != null && LotTool._.constructionCostToolTip != null)
                LotTool._.constructionCostToolTip.ShowMessage(status, !activated, string.Empty);
            return activated;
        }

        public int RegisteredData { get; private set; }
        public int RegisteredPresets { get; private set; }
        public int BoundCustomPrefabs { get; private set; }
        public int FallbackVanillaPrefabs { get; private set; }

        /// <summary>
        /// Optional set of loaded custom prop content ids. In game this is populated by the host from
        /// SGModManager's loaded prefab table; tests can inject an empty set to verify fallback.
        /// Null means no Pack F/A props are available.
        /// </summary>
        private IReadOnlyCollection<string>? _loadedPropIds;
        private bool _eraHintsLoaded;

        public bool TryRegister(Action<string> log)
        {
            return TryRegister(log, null, false);
        }

        /// <summary>
        /// Registers service data/presets and then binds any available Pack F/A custom prefabs.
        /// <paramref name="loadedPropIds"/> is the verified set of prop ids exposed by the loaded pack;
        /// <paramref name="eraHintsLoaded"/> reports whether era-specific prefabs are present.
        /// </summary>
        public bool TryRegister(
            Action<string> log,
            IReadOnlyCollection<string>? loadedPropIds,
            bool eraHintsLoaded)
        {
            _logicalToPhysical.Clear();
            RegisteredData = 0;
            RegisteredPresets = 0;
            BoundCustomPrefabs = 0;
            FallbackVanillaPrefabs = 0;
            _loadedPropIds = loadedPropIds;
            _eraHintsLoaded = eraHintsLoaded;

            bool dataOk = RegisterServiceTypeData(log);
            bool presetOk = RegisterPresets(log);
            BindCustomPrefabs(log);
            log("[ServicePlacement] " + PlacementStatus);
            return dataOk || presetOk;
        }

        /// <summary>
        /// Verified runtime prop-catalog probe. Reads CSM's authoritative loaded-prop registry
        /// (SGModManager.propIDs: private static readonly List&lt;string&gt;, confirmed via ilspycmd on
        /// Assembly-CSharp.dll) by exact-name reflection. Each raw content id is normalized with
        /// PackPrefabResolver.NormalizePropId and filtered to the verified DLC 1 known-prop set, so a
        /// prop is only reported loaded when CSM actually registered it (disabled/missing packs never
        /// appear in propIDs). No folder scanning or pack-name guessing is performed. Never throws:
        /// any missing type/field or reflection fault returns an empty set and false era hints so the
        /// caller falls back cleanly to vanilla placeholders.
        /// </summary>
        public static bool TryCollectLoadedPropIds(
            Action<string> log,
            out IReadOnlyCollection<string> loadedPropIds,
            out bool eraHintsLoaded)
        {
            var ids = new HashSet<string>(StringComparer.Ordinal);
            loadedPropIds = ids;
            eraHintsLoaded = false;

            try
            {
                Type? managerType = AccessTools.TypeByName("SGModManager");
                FieldInfo? propIdsField = managerType == null
                    ? null
                    : AccessTools.Field(managerType, "propIDs");
                object? raw = propIdsField?.GetValue(null);

                if (!(raw is IEnumerable enumerable))
                {
                    log("[Service] SGModManager.propIDs unavailable; custom prefabs fall back to vanilla.");
                    return false;
                }

                foreach (object? item in enumerable)
                {
                    if (item == null)
                    {
                        continue;
                    }

                    string contentId = item.ToString();
                    string normalized = PackPrefabResolver.NormalizePropId(contentId);
                    if (PackPrefabResolver.IsKnownDlc1Prop(normalized))
                    {
                        // Keep the verbatim content id CSM registered: ResolveProp matches full ids.
                        ids.Add(contentId);
                    }
                }
            }
            catch (Exception ex)
            {
                log($"[Service] prop catalog probe fault ({ex.GetType().Name}); custom prefabs fall back to vanilla.");
                loadedPropIds = Array.Empty<string>();
                eraHintsLoaded = false;
                return false;
            }

            eraHintsLoaded = PackPrefabResolver.HasEraHints(ids);
            log($"[Service] runtime prop catalog: {ids.Count} verified DLC 1 prop(s) loaded; era hints {eraHintsLoaded}.");
            return true;
        }

        public void TrackLot(int lotIndex, int slot)
        {
            if (slot < FirstSlot || slot > LastSlot)
            {
                throw new ArgumentOutOfRangeException(nameof(slot));
            }

            CustomLotSlots[lotIndex] = slot;
        }

        public static string PresetNameFor(int slot) => "None" + slot.ToString();

        /// <summary>
        /// Defensive prefab binding. All game lookups are reflection-based: a missing type, field or
        /// prop id is logged as a vanilla fallback and never throws into the host mod.
        /// </summary>
        private void BindCustomPrefabs(Action<string> log)
        {
            for (int slot = FirstSlot; slot <= LastSlot; slot++)
            {
                PackPrefabBinding binding = PackPrefabResolver.Resolve(slot, _loadedPropIds, _eraHintsLoaded);
                if (!binding.IsCustom)
                {
                    FallbackVanillaPrefabs++;
                    log($"[Service] fallback vanilla prefab for {slot}");
                    continue;
                }

                bool resolved = TryResolveLoadedPrefab(binding.PropId);
                if (resolved)
                {
                    BoundCustomPrefabs++;
                    log($"[Service] custom prefab bound: {slot} -> {binding.PropId}");
                }
                else
                {
                    // The pack advertised the id but the prefab table did not resolve it: keep vanilla.
                    FallbackVanillaPrefabs++;
                    log($"[Service] fallback vanilla prefab for {slot}");
                }
            }
        }

        /// <summary>
        /// Verified game-facing lookup only. SGModManager.ResolveProp(ref string, int) is the same
        /// API used by Csm.LivingBlocks.Mod.TryResolveCourtyardProp. When unavailable, fall back to
        /// Assembly-CSharp.dll reflection over PropManager/ContentLoader-style prop tables by name.
        /// No field names are guessed: a miss returns false and the caller logs a vanilla fallback.
        /// </summary>
        private static bool TryResolveLoadedPrefab(string propId)
        {
            if (string.IsNullOrEmpty(propId))
            {
                return false;
            }

            try
            {
                Type? managerType = AccessTools.TypeByName("SGModManager");
                MethodInfo? resolve = managerType == null
                    ? null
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
                if (instance == null)
                {
                    return false;
                }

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
                if (field.FieldType != typeof(string))
                {
                    continue;
                }

                object? value = field.GetValue(instance);
                if (value is string text && string.Equals(text, propId, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        private bool RegisterServiceTypeData(Action<string> log)
        {
            Type? estate = AccessTools.TypeByName("EstateUtils");
            object? dataObj = estate == null ? null : AccessTools.Field(estate, "serviceTypeData")?.GetValue(null);
            if (!(dataObj is Array data))
            {
                log("[Service] EstateUtils.serviceTypeData not found; service data skipped.");
                return false;
            }

            object? template = FirstNonNull(data, ServiceSubToCapacity);
            if (template == null)
            {
                log("[Service] no template ServiceTypeData entry; service data skipped.");
                return false;
            }

            AllocatePhysicalSlots(data, log);

            for (int slot = FirstSlot; slot <= LastSlot; slot++)
            {
                int physical = PhysicalSlotFor(slot);
                if (physical < 0 || physical >= data.Length)
                {
                    log($"[Service] logical service {slot}: no free ServiceType slot; native Props fallback will select its verified loaded prop (decorative only).");
                    continue;
                }

                object clone = CloneObject(template);
                Type? typeField = FieldTypeOf(clone, "serviceType");
                if (typeField == null)
                {
                    log("[Service] ServiceTypeData.serviceType field not found; entry not written. See report TODO.");
                    continue;
                }

                object typed = typeField.IsEnum ? Enum.ToObject(typeField, physical) : (object)physical;
                SetFieldIfExists(clone, "serviceType", typed);
                SetFieldIfExists(clone, "locKey", "mod.logistics." + PresetNameFor(slot));
                data.SetValue(clone, physical);
                RegisteredData++;
            }

            log($"[Service] serviceTypeData slots written: {RegisteredData}/{LastSlot - FirstSlot + 1}.");
            return RegisteredData > 0;
        }

        private bool RegisterPresets(Action<string> log)
        {
            Type? designerType = AccessTools.TypeByName("LotDesigner");
            object? designer = designerType == null ? null : AccessTools.Field(designerType, "_")?.GetValue(null);
            object? presetsObj = designer == null ? null : AccessTools.Field(designerType!, "servicePresets")?.GetValue(designer);
            if (presetsObj is not IList list)
            {
                log("[Service] LotDesigner._.servicePresets not an IList; presets skipped.");
                return false;
            }

            object? template = list.Count > 0 ? list[0] : null;
            if (template == null)
            {
                log("[Service] no template preset; presets skipped.");
                return false;
            }

            var existing = new HashSet<string>();
            foreach (object? p in list)
            {
                string? n = p == null ? null : FieldValue(p, "presetName") as string;
                if (n != null)
                {
                    existing.Add(n);
                }
            }

            for (int slot = FirstSlot; slot <= LastSlot; slot++)
            {
                string name = PresetNameFor(slot);
                if (existing.Contains(name))
                {
                    continue;
                }

                object clone = CloneObject(template);
                if (!SetFieldIfExists(clone, "presetName", name))
                {
                    log("[Service] LotDesignerPreset.presetName not found; presets skipped.");
                    return RegisteredPresets > 0;
                }

                list.Add(clone);
                RegisteredPresets++;
            }

            log($"[Service] servicePresets added: {RegisteredPresets}/{LastSlot - FirstSlot + 1}.");
            return RegisteredPresets > 0;
        }

        private static object? FirstNonNull(Array data, int maxIndexExclusive)
        {
            int limit = Math.Min(maxIndexExclusive, data.Length);
            for (int i = 0; i < limit; i++)
            {
                object? v = data.GetValue(i);
                if (v != null)
                {
                    return v;
                }
            }

            return null;
        }

        private static object CloneObject(object source)
        {
            MethodInfo? mc = typeof(object).GetMethod("MemberwiseClone", BindingFlags.Instance | BindingFlags.NonPublic);
            return mc == null ? source : mc.Invoke(source, null)!;
        }

        private static object? FieldValue(object target, string name)
        {
            return AccessTools.Field(target.GetType(), name)?.GetValue(target);
        }

        private static Type? FieldTypeOf(object target, string name)
        {
            return AccessTools.Field(target.GetType(), name)?.FieldType;
        }

        private static bool SetFieldIfExists(object target, string name, object? value)
        {
            FieldInfo? f = AccessTools.Field(target.GetType(), name);
            if (f == null)
            {
                return false;
            }

            f.SetValue(target, value);
            return true;
        }
    }
}
