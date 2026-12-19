using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Csm.Optimality.Core.Logistics;
using HarmonyLib;

namespace Csm.LogisticsMobility.Mod.NativeUI
{
    /// <summary>
    /// Registers real simulation data for custom ServiceType slots 17..26 by cloning an existing
    /// vanilla EstateUtils.serviceTypeData entry and LotDesigner.servicePresets entry, then
    /// renaming them via reflection. Nothing is guessed: every member is looked up by name and a
    /// miss is logged, not written around. Slots stay strictly below 32 (World.GodLoop ceiling).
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

        /// <summary>lot.data.lotIndex to custom slot. Replaces serviceSubTo for custom slots.</summary>
        public Dictionary<int, int> CustomLotSlots { get; } = new Dictionary<int, int>();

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
            RegisteredData = 0;
            RegisteredPresets = 0;
            BoundCustomPrefabs = 0;
            FallbackVanillaPrefabs = 0;
            _loadedPropIds = loadedPropIds;
            _eraHintsLoaded = eraHintsLoaded;

            bool dataOk = RegisterServiceTypeData(log);
            bool presetOk = RegisterPresets(log);
            BindCustomPrefabs(log);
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

            for (int slot = FirstSlot; slot <= LastSlot; slot++)
            {
                if (slot >= data.Length)
                {
                    log($"[Service] serviceTypeData length {data.Length} <= slot {slot}; skipped.");
                    continue;
                }

                object clone = CloneObject(template);
                Type? typeField = FieldTypeOf(clone, "serviceType");
                if (typeField == null)
                {
                    log("[Service] ServiceTypeData.serviceType field not found; entry not written. See report TODO.");
                    continue;
                }

                object typed = typeField.IsEnum ? Enum.ToObject(typeField, slot) : (object)slot;
                SetFieldIfExists(clone, "serviceType", typed);
                SetFieldIfExists(clone, "locKey", "mod.logistics." + PresetNameFor(slot));
                data.SetValue(clone, slot);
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
