using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Csm.Optimality.Core.Eras;
using Csm.Optimality.Core.LivingBlocks;
using Csm.Optimality.Core.Persistence;
using Csm.Optimality.Shared;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Csm.StatecraftPulse.Mod
{
    /// <summary>Opt-in, main-thread assertions. Never synthesizes OS input or captures pixels.</summary>
    public sealed class AutomatedPlaytest : MonoBehaviour
    {
        [Serializable] public sealed class Check { public string name = ""; public bool passed; public string detail = ""; }
        [Serializable] public sealed class Report { public string status = "RUNNING"; public string save = "Praxis_CivisTest"; public List<Check> checks = new List<Check>(); }
        private static AutomatedPlaytest? _instance;
        private static string _folder = "";
        private readonly Report _report = new Report();
        private bool _sceneReady;
        private bool _cityReady;
        private int _nullReferences;
        private int _slotCollisions;
        private static bool Enabled => Environment.GetEnvironmentVariable("CSM_AUTO_PLAYTEST_SAVE") == "Praxis_CivisTest";

        public static void Install()
        {
            if (!Enabled || _instance != null) return;
            // Require an explicit per-run destination, avoiding writes during ordinary gameplay.
            string? output = Environment.GetEnvironmentVariable("CSM_AUTO_PLAYTEST_RESULTS");
            if (string.IsNullOrWhiteSpace(output) || !Path.IsPathRooted(output))
                throw new InvalidOperationException("E2E requires an absolute results path");
            string root = Path.Combine(Application.persistentDataPath, "Saves", "Praxis_CivisTest");
            _folder = Directory.GetDirectories(root).OrderByDescending(Directory.GetLastWriteTimeUtc)
                .FirstOrDefault(p => Directory.Exists(Path.Combine(p, "core")))
                ?? throw new InvalidOperationException("Praxis_CivisTest has no complete save folder");
            Application.runInBackground = true;
            // Do not let DataManager.FindMostRecentSave enumerate or recover the operator's city.
            new Harmony("csm.optimality.automated-playtest").Patch(
                AccessTools.Method(typeof(DataManager), "Initialize"),
                prefix: new HarmonyMethod(typeof(AutomatedPlaytest), nameof(SelectTestSave)));
            SelectTestSave();
            var host = new GameObject("CsmAutomatedPlaytest");
            DontDestroyOnLoad(host);
            _instance = host.AddComponent<AutomatedPlaytest>();
            Application.logMessageReceived += _instance.ObserveLog;
            _instance.StartCoroutine(_instance.Run());
        }
        private static void SelectTestSave()
        {
            DataManager.loadRequested = true;
            DataManager.loadSaveFolder = _folder;
            DataManager.skipAutomaticLaunchLoad = true;
        }
        public static void SceneReady() { if (_instance != null) _instance._sceneReady = true; }
        public static void CityReady() { if (_instance != null) _instance._cityReady = true; }
        private void ObserveLog(string message, string trace, LogType kind)
        {
            if ((message + trace).Contains("NullReferenceException")) _nullReferences++;
            if (message.Contains("Service slot None30 is already used")) _slotCollisions++;
        }
        private void CheckThat(string name, bool passed, string detail = "") =>
            _report.checks.Add(new Check { name = name, passed = passed, detail = detail });
        private static GameObject? Find(string name) => Resources.FindObjectsOfTypeAll<GameObject>()
            .FirstOrDefault(go => go.scene.IsValid() && go.name == name);
        private IEnumerator Run()
        {
            float deadline = Time.realtimeSinceStartup + 300f;
            while ((!_sceneReady || !_cityReady || TerrainMaskMap._ == null || !TerrainMaskMap._.WaterDataReady)
                   && Time.realtimeSinceStartup < deadline) yield return null;
            CheckThat("scene-city-water-ready", _sceneReady && _cityReady && TerrainMaskMap._ != null && TerrainMaskMap._.WaterDataReady);
            if (!_report.checks[0].passed) { Finish(); yield break; }
            // Scene/UI registrars may complete in their next frame.
            yield return null;
            try { AssertCity(); }
            catch (Exception ex) { CheckThat("assertion-exception", false, ex.ToString()); }
            yield return null;
            CheckThat("zero-null-reference-exceptions", _nullReferences == 0, _nullReferences.ToString());
            CheckThat("zero-None30-slot-collisions", _slotCollisions == 0, _slotCollisions.ToString());
            Finish();
        }
        private void AssertCity()
        {
            CheckThat("isolated-clone-loaded", DataManager._ != null &&
                string.Equals(Path.GetFullPath(DataManager._.saveFolder), Path.GetFullPath(_folder), StringComparison.OrdinalIgnoreCase));
            if (!_report.checks.Last().passed) return;
            string[] ids = { "CsmLogistics", "StatecraftCivic", "CsmPlacemaker" };
            string[] bars = { "CsmLogisticsBar", "CsmStatecraftCivicBar", "CsmPlacemakerBar" };
            var bottom = Find("bottom_R");
            Canvas.ForceUpdateCanvases();
            for (int i = 0; i < ids.Length; i++)
            {
                var button = Find("CsmTool_" + ids[i]);
                bool visible = button != null && button.activeInHierarchy && bottom != null && button.transform.IsChildOf(bottom.transform);
                if (visible)
                {
                    var corners = new Vector3[4];
                    var rect = button!.GetComponent<RectTransform>();
                    var canvas = button.GetComponentInParent<Canvas>();
                    visible = rect != null && canvas != null;
                    if (visible)
                    {
                        rect!.GetWorldCorners(corners);
                        Camera? camera = canvas!.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
                        var first = RectTransformUtility.WorldToScreenPoint(camera, corners[0]);
                        var last = RectTransformUtility.WorldToScreenPoint(camera, corners[2]);
                        visible = rect.rect.width > 0f && rect.rect.height > 0f && last.x > first.x && last.y > first.y && corners.All(c => { var p = RectTransformUtility.WorldToScreenPoint(camera, c); return p.x >= 0 && p.y >= 0 && p.x <= Screen.width && p.y <= Screen.height; });
                    }
                }
                CheckThat("bottom-button-" + ids[i], visible);
                CheckThat("subbar-canvas-" + ids[i], Find(bars[i])?.GetComponentInParent<Canvas>() != null);
                ToolManager._.SwitchTool(ids[i]);
                CheckThat("exclusive-subbar-" + ids[i], bars.Select((bar, index) => Find(bar)?.activeInHierarchy == (index == i)).All(v => v));
            }
            var savedEra = CrossModBus.GetEraProgressionSnapshot();
            try
            {
                var modeButton = Find("CsmStatecraftCivicBar")?.GetComponentsInChildren<Button>(true).FirstOrDefault(b => b.name == "EraMode");
                CheckThat("era-mode-button", modeButton != null);
                if (modeButton != null)
                {
                    for (int step = 0; step < 2; step++)
                    {
                        var before = CrossModBus.GetEraProgressionSnapshot().Mode;
                        long revision = CrossModBus.EraRevision;
                        modeButton.onClick.Invoke(); // In-process event only, no mouse/UIA/OS input.
                        CheckThat("era-toggle-" + step, CrossModBus.GetEraProgressionSnapshot().Mode != before && CrossModBus.EraRevision > revision);
                        for (int i = 0; i < bars.Length; i++)
                        {
                            ToolManager._.SwitchTool(ids[i]);
                            var syncs = Find(bars[i])!.GetComponentsInChildren<EraIndicatorRevisionSync>(true);
                            foreach (var sync in syncs) AccessTools.Method(typeof(EraIndicatorRevisionSync), "Refresh").Invoke(sync, null);
                            CheckThat("era-sync-" + step + "-" + ids[i], syncs.Length > 0 && syncs.All(s => s.GetComponentInChildren<TextMeshProUGUI>(true).text == EraProgressionControls.Describe()));
                        }
                    }
                }
                CrossModBus.PublishEraProgression(EraProgressionSnapshot.LegacyUnlocked);
                var logisticsType = AccessTools.TypeByName("Csm.LogisticsMobility.Mod.LogisticsMobilityMod");
                var logistics = logisticsType?.GetProperty("Instance")?.GetValue(null);
                var services = logisticsType?.GetProperty("Services")?.GetValue(logistics);
                var route = services == null ? null : AccessTools.Method(services.GetType(), "PlacementRouteFor").Invoke(services, new object[] { 25 });
                CheckThat("DLC1-25-Props-route", route?.GetType().GetProperty("Tool")?.GetValue(route)?.ToString() == "Props");
                bool activated = services != null && (bool)AccessTools.Method(services.GetType(), "TryActivatePlacement").Invoke(services, new object[] { 25, (Action<string>)(m => Debug.Log(m)) });
                CheckThat("DLC1-25-placement-activated", activated);
                var civic = StatecraftPulseMod.Instance!.Services;
                CheckThat("DLC2-three-service-slots", civic.RegisteredData == 3 && civic.RegisteredPresets == 3 && new[] { 27, 28, 30 }.All(s => civic.PhysicalSlotFor(s) >= 0));
                var coupled = new EraProgressionSnapshot(EraProgressionMode.EraCoupled, EraId.Era0_Encampment, SettlementLevel.Encampment);
                CheckThat("DLC3-era-style-policy", EraGrowableStylePolicy.Filter(coupled, "Modern") == null && EraGrowableStylePolicy.Filter(EraProgressionSnapshot.LegacyUnlocked, "Modern") == "Modern");
                var maturity = new PersistentNeighborhoodMaturity();
                var input = new MaturityInput(1, 10000, new AmenityScoresBp(10000,10000,10000,10000,10000), default, 0);
                maturity.Tick(42, 1, input, coupled);
                var block = new KeyedSaveBlock(); maturity.SaveToBlock(block);
                var restored = new PersistentNeighborhoodMaturity(); restored.LoadFromBlock(block, coupled);
                CheckThat("DLC3-persistent-maturity", restored.Get(42).Tier == 1 && restored.Get(42).LastMonth == 1);
                CheckThat("population-positive", CityMacroCollector.Collect().Macro.Population > 0);
            }
            finally { CrossModBus.PublishEraProgression(savedEra); ToolManager._.CloseTools(); }
        }
        private void Finish()
        {
            _report.status = _report.checks.All(c => c.passed) ? "PASS" : "FAIL";
            string path = Environment.GetEnvironmentVariable("CSM_AUTO_PLAYTEST_RESULTS")!;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path + ".tmp", JsonUtility.ToJson(_report, true));
            File.Move(path + ".tmp", path);
            Application.logMessageReceived -= ObserveLog;
        }
    }
}
