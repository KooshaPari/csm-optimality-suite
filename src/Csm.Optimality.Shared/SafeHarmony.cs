using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

namespace Csm.Optimality.Shared
{
    public readonly struct PatchRecord
    {
        public string TargetName { get; }
        public bool Applied { get; }
        public string StatusMessage { get; }
        public int Priority { get; }

        public PatchRecord(string targetName, bool applied, string statusMessage, int priority)
        {
            TargetName = targetName;
            Applied = applied;
            StatusMessage = statusMessage;
            Priority = priority;
        }
    }

    /// <summary>
    /// Guarded 2A soft-stacking Harmony helper:
    /// - Resolves every target via AccessTools.Method with null-check guard (never crashes OnLoad if EA renames a method).
    /// - Applies Priority.Low postfixes for clean additive stacking alongside other economy/budget mods.
    /// - Tracks a live patch status table for OnSettingsUI and F7 Mod Console diagnostics.
    /// - Provides throttled exception logging for try/catch guards inside patch bodies.
    /// </summary>
    public sealed class SafeHarmony
    {
        private readonly SGCodeMod _mod;
        private readonly object _gate = new object();
        private readonly List<PatchRecord> _records = new List<PatchRecord>();
        private readonly Dictionary<string, long> _lastErrorTicksByKey = new Dictionary<string, long>(StringComparer.Ordinal);
        private static readonly long ErrorThrottleTicks = TimeSpan.FromSeconds(15).Ticks;

        public SafeHarmony(SGCodeMod mod)
        {
            _mod = mod ?? throw new ArgumentNullException(nameof(mod));
        }

        public bool PatchPostfix(
            Type targetType,
            string methodName,
            Type[]? parameterTypes,
            Type patchType,
            string postfixMethodName,
            int priority = Priority.Low)
        {
            string label = $"{targetType.Name}.{methodName}";
            try
            {
                Harmony? harmony = _mod.Harmony;
                if (harmony == null)
                {
                    Record(label, false, "Mod Harmony instance is null", priority);
                    _mod.LogWarning($"[SafeHarmony] Skipping {label}: Harmony instance is null.");
                    return false;
                }

                MethodInfo? target = parameterTypes == null
                    ? AccessTools.Method(targetType, methodName)
                    : AccessTools.Method(targetType, methodName, parameterTypes);

                if (target == null)
                {
                    Record(label, false, "Target method not found (degraded gracefully)", priority);
                    _mod.LogWarning($"[SafeHarmony] Target method not found: {label} — degrading gracefully.");
                    return false;
                }

                MethodInfo? postfix = AccessTools.Method(patchType, postfixMethodName);
                if (postfix == null)
                {
                    Record(label, false, $"Postfix {patchType.Name}.{postfixMethodName} not found", priority);
                    _mod.LogWarning($"[SafeHarmony] Postfix method not found: {patchType.Name}.{postfixMethodName}");
                    return false;
                }

                var harmonyMethod = new HarmonyMethod(postfix)
                {
                    priority = priority
                };

                harmony.Patch(target, postfix: harmonyMethod);
                Record(label, true, $"OK (Postfix, Priority={priority})", priority);
                return true;
            }
            catch (Exception ex)
            {
                Record(label, false, $"Patch failed: {ex.GetType().Name}: {ex.Message}", priority);
                _mod.LogWarning($"[SafeHarmony] Failed to patch {label}: {ex.Message}");
                return false;
            }
        }

        public IReadOnlyList<PatchRecord> GetRecords()
        {
            lock (_gate)
            {
                return Array.AsReadOnly(_records.ToArray());
            }
        }

        public string GetSummaryLine()
        {
            lock (_gate)
            {
                int applied = 0;
                for (int i = 0; i < _records.Count; i++)
                {
                    if (_records[i].Applied) applied++;
                }

                return $"Harmony patches: {applied}/{_records.Count} active (Priority.Low additive postfixes)";
            }
        }

        public void ThrottledLogError(string patchKey, Exception ex)
        {
            long now = DateTime.UtcNow.Ticks;
            lock (_gate)
            {
                if (_lastErrorTicksByKey.TryGetValue(patchKey, out long lastTicks) && (now - lastTicks) < ErrorThrottleTicks)
                {
                    return;
                }

                _lastErrorTicksByKey[patchKey] = now;
            }

            try
            {
                _mod.LogError($"[Patch:{patchKey}] {ex.GetType().Name}: {ex.Message}");
            }
            catch
            {
                // Never allow logging failure to escape a Harmony patch.
            }
        }

        private void Record(string targetName, bool applied, string statusMessage, int priority)
        {
            lock (_gate)
            {
                _records.Add(new PatchRecord(targetName, applied, statusMessage, priority));
            }
        }
    }
}
