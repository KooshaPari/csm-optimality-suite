using System;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace Csm.LivingBlocks.Mod.NativeUI
{
    public enum NativeZoningAction
    {
        DistrictPolygonBrush,
        StampBlockPlatter,
        RotatePlatter15,
        StyleAmerican,
        StyleEuropean,
        StyleEastAsian,
        StyleMaturityGate,
    }

    /// <summary>
    /// DLC 3 native zoning/build toolbar integration. Clones compact CustomButton/IconButton-style
    /// entries into ToolManager._.zoningParent (resolved by reflection with defensive null guards so
    /// -modcheck / headless loads never throw). Exposes:
    ///   - District Polygon Brush (starts DLC 3 district painting)
    ///   - Stamp Block Platter + Rotate 15 degrees
    ///   - Quick Batch Style Painter (American / European / East Asian / Maturity Gate)
    /// The Ctrl+Shift+3 inspector continues to work in tandem (clicks only call back into the mod).
    /// ServiceType slots 17..29 belong to DLC 1/2 and are never touched.
    /// </summary>
    public sealed class NativeZoningRegistrar
    {
        public const string ZoningParentField = "zoningParent";

        private static Action<NativeZoningAction>? _actionHandler;
        private static Action<string>? _logger;

        private readonly Button[] _createdButtons = new Button[16];
        private int _createdCount;
        private bool _registered;

        public int RegisteredButtonCount => _createdCount;
        public bool IsRegistered => _registered;

        public static void Bind(Action<NativeZoningAction> handler, Action<string> logger)
        {
            _actionHandler = handler;
            _logger = logger;
        }

        public static void Unbind()
        {
            _actionHandler = null;
            _logger = null;
        }

        public bool TryRegister()
        {
            _createdCount = 0;
            _registered = false;

            Type? toolType = AccessTools.TypeByName("ToolManager");
            if (toolType == null)
            {
                Log("[ZoningBar] ToolManager type not found; native zoning bar skipped.");
                return false;
            }

            object? tool = AccessTools.Field(toolType, "_")?.GetValue(null);
            if (tool == null)
            {
                Log("[ZoningBar] ToolManager._ is null; native zoning bar skipped.");
                return false;
            }

            GameObject? parent = ResolveParent(tool, ZoningParentField);
            if (parent == null || parent.transform == null)
            {
                Log($"[ZoningBar] parent '{ZoningParentField}' missing; native zoning bar skipped.");
                return false;
            }

            Button? template = parent.GetComponentInChildren<Button>(true);
            if (template == null)
            {
                Log($"[ZoningBar] no template button under '{parent.name}'; native zoning bar skipped.");
                return false;
            }

            AddButton(parent.transform, template, "CsmDistrictPolygonBrush", "District Polygon Brush", NativeZoningAction.DistrictPolygonBrush);
            AddButton(parent.transform, template, "CsmStampBlockPlatter", "Stamp Block Platter", NativeZoningAction.StampBlockPlatter);
            AddButton(parent.transform, template, "CsmRotatePlatter15", "Rotate 15°", NativeZoningAction.RotatePlatter15);
            AddButton(parent.transform, template, "CsmBatchStyleAmerican", "Batch: American", NativeZoningAction.StyleAmerican);
            AddButton(parent.transform, template, "CsmBatchStyleEuropean", "Batch: European", NativeZoningAction.StyleEuropean);
            AddButton(parent.transform, template, "CsmBatchStyleEastAsian", "Batch: East Asian", NativeZoningAction.StyleEastAsian);
            AddButton(parent.transform, template, "CsmBatchStyleMaturityGate", "Batch: Maturity Gate", NativeZoningAction.StyleMaturityGate);

            _registered = _createdCount > 0;
            Log($"[ZoningBar] registered {_createdCount}/7 native zoning buttons (Ctrl+Shift+3 remains active).");
            return _registered;
        }

        public void Unregister()
        {
            for (int i = 0; i < _createdCount; i++)
            {
                Button? b = _createdButtons[i];
                if (b != null)
                {
                    UnityEngine.Object.Destroy(b.gameObject);
                }
            }

            _createdCount = 0;
            _registered = false;
        }

        private void AddButton(Transform parent, Button template, string name, string label, NativeZoningAction action)
        {
            try
            {
                Button clone = UnityEngine.Object.Instantiate(template, parent);
                clone.name = name;
                clone.gameObject.SetActive(true);

                Text? text = clone.GetComponentInChildren<Text>(true);
                if (text != null)
                {
                    text.text = label;
                }

                clone.onClick.RemoveAllListeners();
                clone.onClick.AddListener(() => OnClicked(action));
                if (_createdCount < _createdButtons.Length)
                {
                    _createdButtons[_createdCount++] = clone;
                }
            }
            catch (Exception ex)
            {
                Log($"[ZoningBar] failed to clone button '{name}': {ex.Message}");
            }
        }

        private static void OnClicked(NativeZoningAction action)
        {
            try
            {
                _actionHandler?.Invoke(action);
            }
            catch (Exception ex)
            {
                _logger?.Invoke($"[ZoningBar] action {action} failed: {ex.Message}");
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

        private static void Log(string message)
        {
            _logger?.Invoke(message);
        }
    }
}
