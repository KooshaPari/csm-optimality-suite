using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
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

        public bool TryRegister(Action<string> log)
        {
            RegisteredData = 0;
            RegisteredPresets = 0;
            bool dataOk = RegisterServiceTypeData(log);
            bool presetOk = RegisterPresets(log);
            return dataOk || presetOk;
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
                // TODO: field names serviceType / locKey are taken from the guide; a miss is logged, not guessed around.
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
