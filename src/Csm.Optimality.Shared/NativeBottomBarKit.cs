using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Csm.Optimality.Shared
{
    /// <summary>
    /// Fail-soft, reflection-only helper that installs native bottom-bar buttons and sub-bars
    /// for the CSM DLC tool mods. Game types are resolved by name, so this assembly has no
    /// compile-time dependency on the game's own assemblies. Every public method catches all
    /// exceptions and returns a status instead of throwing.
    /// </summary>
    public static class NativeBottomBarKit
    {
        private static Type? _toolManagerType;
        private static Type? _sgmUiType;
        private static Type? _estateUtilsType;
        private static readonly Dictionary<string, GameObject> _subBars = new Dictionary<string, GameObject>();
        private static Action? _onCloseAction;

        private static void Log(Action<string>? log, string message)
        {
            if (log == null) return;
            try { log("[NativeBottomBarKit] " + message); }
            catch { /* ignore logging failures */ }
        }

        private static Type? TypeByName(ref Type? cache, string name)
        {
            if (cache != null) return cache;
            try { cache = AccessTools.TypeByName(name); }
            catch (Exception) { cache = null; }
            return cache;
        }

        private static object? Singleton(Type? type)
        {
            if (type == null) return null;
            try { return AccessTools.Field(type, "_")?.GetValue(null); }
            catch (Exception) { return null; }
        }

        private static object? Field(object? instance, string name)
        {
            if (instance == null) return null;
            try { return AccessTools.Field(instance.GetType(), name)?.GetValue(instance); }
            catch (Exception) { return null; }
        }

        private static bool SetField(object? instance, string name, object? value)
        {
            if (instance == null) return false;
            try
            {
                FieldInfo? f = AccessTools.Field(instance.GetType(), name);
                if (f == null) return false;
                f.SetValue(instance, value);
                return true;
            }
            catch (Exception) { return false; }
        }

        private static object? Call(object? instance, string name, params object?[] args)
        {
            if (instance == null) return null;
            try
            {
                Type[] types = new Type[args.Length];
                for (int i = 0; i < args.Length; i++)
                    types[i] = args[i]?.GetType() ?? typeof(object);
                MethodInfo? m = AccessTools.Method(instance.GetType(), name, types)
                                ?? AccessTools.Method(instance.GetType(), name);
                if (m == null) return null;
                return m.Invoke(instance, args);
            }
            catch (Exception) { return null; }
        }

        private static void Highlight(GameObject go, bool selected, Action<string>? log)
        {
            try
            {
                Type? t = TypeByName(ref _sgmUiType, "SGModUIResources");
                object? inst = Singleton(t);
                Button? btn = go.GetComponent<Button>();
                if (inst == null || btn == null) return;
                MethodInfo? m = AccessTools.Method(inst.GetType(), "SetButtonColors");
                m?.Invoke(inst, new object[] { btn, selected });
            }
            catch (Exception ex) { Log(log, "Highlight failed: " + ex.Message); }
        }

        /// <summary>Installs one native bottom-bar button bound to <paramref name="toolId"/>.</summary>
        public static bool InstallBottomBarButton(string toolId, Sprite iconSprite, string label, Action<string>? log, int slot = 0)
        {
            try
            {
                object? manager = Singleton(TypeByName(ref _toolManagerType, "ToolManager"));
                if (manager == null) { Log(log, "ToolManager unavailable"); return false; }

                GameObject? bottomR = Field(manager, "bottom_R") as GameObject;
                if (bottomR == null) { Log(log, "bottom_R unavailable"); return false; }

                Button? template = bottomR.GetComponentInChildren<Button>(true);
                if (template == null) { Log(log, "no Button template in bottom_R"); return false; }

                GameObject go = UnityEngine.Object.Instantiate(template.gameObject, bottomR.transform);
                go.name = "CsmTool_" + toolId;

                Button? btn = go.GetComponent<Button>();
                foreach (Image icon in go.GetComponentsInChildren<Image>(true))
                {
                    if (icon.gameObject != go && icon != btn?.targetGraphic && iconSprite != null)
                    { icon.sprite = iconSprite; break; }
                }
                go.SetActive(true);

                TextMeshProUGUI? tmp = go.GetComponentInChildren<TextMeshProUGUI>(true);
                if (tmp != null) tmp.text = label;

                RectTransform? rect = go.GetComponent<RectTransform>();
                if (rect != null && bottomR.GetComponent<LayoutGroup>() == null)
                {
                    float minX = float.MaxValue;
                    float maxX = float.MinValue;
                    foreach (RectTransform child in bottomR.transform)
                    {
                        if (child == rect || child.name.StartsWith("CsmTool_", StringComparison.Ordinal)) continue;
                        minX = Mathf.Min(minX, child.anchoredPosition.x - child.rect.width * 0.5f);
                        maxX = Mathf.Max(maxX, child.anchoredPosition.x + child.rect.width * 0.5f);
                    }
                    float stride = Mathf.Max(104f, rect.rect.width + 8f);
                    if (minX == float.MaxValue) minX = 0f;
                    rect.anchoredPosition = new Vector2(minX - (slot + 1) * stride, rect.anchoredPosition.y);
                }

                if (btn != null)
                {
                    RegisterSpriteButton(manager, btn, template, toolId);
                    btn.onClick.RemoveAllListeners();
                    string captured = toolId;
                    btn.onClick.AddListener(() => Call(manager, "SwitchTool", captured));
                }

                Highlight(go, false, log);
                Log(log, "installed " + toolId);
                return true;
            }
            catch (Exception ex) { Log(log, "InstallBottomBarButton failed: " + ex.Message); return false; }
        }

        private static void RegisterSpriteButton(object manager, Button button, Button template, string toolId)
        {
            object? group = Field(manager, "toolsSpriteGroup");
            Array? old = Field(group, "buttons") as Array;
            Type? entryType = old?.GetType().GetElementType()
                ?? (group == null ? null : AccessTools.Field(group.GetType(), "buttons")?.FieldType.GetElementType());
            if (group == null || entryType == null) throw new InvalidOperationException("toolsSpriteGroup.buttons unavailable");
            object entry = Activator.CreateInstance(entryType)!;
            object? source = null;
            if (old != null)
                foreach (object candidate in old)
                    if (ReferenceEquals(Field(candidate, "button"), template)) { source = candidate; break; }
            SetField(entry, "buttonID", toolId);
            SetField(entry, "button", button);
            SetField(entry, "activeSprite", Field(source, "activeSprite") ?? template.image?.sprite);
            SetField(entry, "inactiveSprite", Field(source, "inactiveSprite") ?? template.image?.sprite);
            Array updated = Array.CreateInstance(entryType, (old?.Length ?? 0) + 1);
            if (old != null) Array.Copy(old, updated, old.Length);
            updated.SetValue(entry, updated.Length - 1);
            if (!SetField(group, "buttons", updated)) throw new InvalidOperationException("Cannot register tool sprite button");
        }

        /// <summary>Creates an empty vertical sub-bar parented to the native bottom-right area.</summary>
        public static GameObject? CreateSubBar(string name, Action<string>? log)
        {
            try
            {
                object? manager = Singleton(TypeByName(ref _toolManagerType, "ToolManager"));
                object? area = Field(manager, "bottomRight");
                GameObject? parent = area as GameObject ?? (area as Component)?.gameObject;
                if (parent == null) { Log(log, "bottomRight unavailable"); return null; }
                GameObject go = new GameObject(name, typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter), typeof(Image));
                go.transform.SetParent(parent.transform, false);
                RectTransform rect = go.GetComponent<RectTransform>();
                rect.anchoredPosition = Vector2.zero;
                ContentSizeFitter fitter = go.GetComponent<ContentSizeFitter>();
                fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
                fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
                go.GetComponent<Image>().color = new Color(0.08f, 0.08f, 0.08f, 0.95f);
                go.SetActive(false);
                Log(log, "created sub-bar " + name);
                return go;
            }
            catch (Exception ex) { Log(log, "CreateSubBar failed: " + ex.Message); return null; }
        }

        /// <summary>Clones a native button (or builds a fallback), labels it and wires <paramref name="onClick"/>.</summary>
        public static GameObject? AddClonedButton(Transform parent, string name, string label, float width, Action onClick, Action<string>? log)
        {
            try
            {
                Button[] all = parent.GetComponentsInChildren<Button>(true);
                GameObject go = all.Length > 0
                    ? UnityEngine.Object.Instantiate(all[0].gameObject, parent)
                    : new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
                go.name = name;

                TextMeshProUGUI? tmp = go.GetComponentInChildren<TextMeshProUGUI>(true);
                if (tmp != null) tmp.text = label;

                RectTransform rect = go.GetComponent<RectTransform>();
                rect.sizeDelta = new Vector2(width, rect.sizeDelta.y);
                LayoutElement? le = go.GetComponent<LayoutElement>();
                if (le == null) le = go.AddComponent<LayoutElement>();
                le.preferredWidth = width;

                Button? btn = go.GetComponent<Button>();
                if (btn != null)
                {
                    btn.onClick.RemoveAllListeners();
                    btn.onClick.AddListener(() => onClick());
                }

                Highlight(go, false, log);
                return go;
            }
            catch (Exception ex) { Log(log, "AddClonedButton failed: " + ex.Message); return null; }
        }

        private static void HideAllSubBars()
        {
            try
            {
                foreach (KeyValuePair<string, GameObject> kv in _subBars)
                    if (kv.Value != null) kv.Value.SetActive(false);
            }
            catch { /* ignore */ }
        }

        private static void SwitchToolPostfix(string buttonClicked)
        {
            try
            {
                foreach (KeyValuePair<string, GameObject> kv in _subBars)
                    if (kv.Value != null)
                    {
                        bool selected = string.Equals(kv.Key, buttonClicked, StringComparison.Ordinal);
                        if (selected) Call(Singleton(TypeByName(ref _toolManagerType, "ToolManager")), "OpenBottomRight", true);
                        kv.Value.SetActive(selected);
                    }
            }
            catch { /* ignore */ }
        }

        private static void DisableAllButtonGroupsPostfix() { HideAllSubBars(); }

        private static void CloseToolsPostfix()
        {
            HideAllSubBars();
            try { _onCloseAction?.Invoke(); }
            catch { /* ignore */ }
        }

        /// <summary>Patches ToolManager hooks so only the selected tool's sub-bar stays open.</summary>
        public static bool RegisterToolHooks(Harmony harmony, string toolId, GameObject subBarGo, Action? onClose, Action<string>? log)
        {
            int count = 0;
            try
            {
                if (harmony == null) return false;
                if (!string.IsNullOrEmpty(toolId)) _subBars[toolId] = subBarGo;
                _onCloseAction = onClose;

                Type? tm = TypeByName(ref _toolManagerType, "ToolManager");
                if (tm == null) { Log(log, "ToolManager unavailable"); return false; }

                MethodInfo? switchTool = AccessTools.Method(tm, "SwitchTool", new[] { typeof(string) });
                MethodInfo? switchPost = AccessTools.Method(typeof(NativeBottomBarKit), nameof(SwitchToolPostfix));
                if (switchTool != null && switchPost != null)
                { harmony.Patch(switchTool, postfix: new HarmonyMethod(switchPost)); count++; }

                MethodInfo? disable = AccessTools.Method(tm, "DisableAllButtonGroups", Type.EmptyTypes);
                MethodInfo? disablePost = AccessTools.Method(typeof(NativeBottomBarKit), nameof(DisableAllButtonGroupsPostfix));
                if (disable != null && disablePost != null)
                { harmony.Patch(disable, postfix: new HarmonyMethod(disablePost)); count++; }

                MethodInfo? close = AccessTools.Method(tm, "CloseTools", Type.EmptyTypes);
                MethodInfo? closePost = AccessTools.Method(typeof(NativeBottomBarKit), nameof(CloseToolsPostfix));
                if (close != null && closePost != null)
                { harmony.Patch(close, postfix: new HarmonyMethod(closePost)); count++; }

                Log(log, "patched " + count + " ToolManager hooks");
            }
            catch (Exception ex) { Log(log, "RegisterToolHooks failed: " + ex.Message); }
            return count > 0;
        }

        /// <summary>Counts ServiceTypeData entries whose estate is LEI with an empty locKey.</summary>
        public static int CountFreeServiceSlots(Action<string>? log)
        {
            int count = 0;
            try
            {
                Type? eu = TypeByName(ref _estateUtilsType, "EstateUtils");
                object? data = eu == null ? null : AccessTools.Field(eu, "serviceTypeData")?.GetValue(null);
                if (data is Array arr)
                {
                    foreach (object? entry in arr)
                    {
                        string? estateName = Field(entry, "estateType")?.ToString();
                        string? key = Field(entry, "locKey") as string;
                        if (string.Equals(estateName, "LEI", StringComparison.OrdinalIgnoreCase)
                            && string.IsNullOrEmpty(key)) count++;
                    }
                }
            }
            catch (Exception ex) { Log(log, "CountFreeServiceSlots failed: " + ex.Message); }
            return count;
        }

        /// <summary>Claims one free LEI service slot by writing a locKey, only if still empty.</summary>
        public static bool TryClaimServiceSlot(int slot, Action<string>? log)
        {
            try
            {
                Type? eu = TypeByName(ref _estateUtilsType, "EstateUtils");
                object? data = eu == null ? null : AccessTools.Field(eu, "serviceTypeData")?.GetValue(null);
                if (data is Array arr && slot >= 0 && slot < arr.Length)
                {
                    object? entry = arr.GetValue(slot);
                    string? estateName = Field(entry, "estateType")?.ToString();
                    string? key = Field(entry, "locKey") as string;
                    if (string.Equals(estateName, "LEI", StringComparison.OrdinalIgnoreCase)
                        && string.IsNullOrEmpty(key))
                        return SetField(entry, "locKey", "CsmDlcTool_" + slot);
                }
            }
            catch (Exception ex) { Log(log, "TryClaimServiceSlot failed: " + ex.Message); }
            return false;
        }
    }
}
