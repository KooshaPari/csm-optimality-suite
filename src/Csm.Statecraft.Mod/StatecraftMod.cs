using System;
using System.Collections.Generic;
using Csm.Optimality.Core.Persistence;
using Csm.Optimality.Core.Statecraft;
using Csm.Optimality.Shared;
using Csm.Statecraft.Mod.HarmonyShims;
using Csm.Statecraft.Mod.UI;
using UnityEngine;

namespace Csm.Statecraft.Mod
{
    /// <summary>
    /// Mod 1: CSM: Statecraft - Political Compass, 36 Policies, 5-Party Coalition Parliament,
    /// Capitol Custom Policy Forge (up to 8 laws), Central Bank Monetary Desk, Unrest,
    /// Census policy/voice integration, Spatial District Ordinances, and Semantic Complement Mode.
    /// </summary>
    public sealed class StatecraftMod : SGCodeMod
    {
        private const string SaveFileName = "statecraft.csmopt";

        public static StatecraftMod? Instance { get; private set; }

        public StatecraftSettings Settings { get; private set; } = new StatecraftSettings();
        public SafeHarmony? SafeHarmony { get; private set; }
        public PlaysetStatus Playset { get; private set; } = new PlaysetStatus(Array.Empty<Csm.Optimality.Core.CivicPulse.DetectedModInfo>(), false, false, false, true, false, "Initializing...");
        public LiveMapInfo MapInfo { get; private set; } = LiveMapInfo.DefaultVanilla;
        public StatecraftEngine Engine { get; private set; } = new StatecraftEngine(1UL);
        public StatecraftTickResult? LatestTickResult { get; private set; }
        public CityMacroInput LatestMacro { get; private set; }
        public int LastMoneyPrintMonthCredited { get; internal set; } = -1;

        public bool IsComplementModeActive => Settings.YieldFlatTaxMultipliers;

        public string ComplementModeStatus => Settings.YieldFlatTaxMultipliers
            ? (Playset.HasExternalPolicyOrTaxOverhaul
                ? "COMPLEMENT MODE (Auto-detected external policy/tax overhaul; flat tax/upkeep yielded, Central Bank/Parliament/Custom Forge/Spatial active)"
                : "COMPLEMENT MODE (User-enabled; flat tax/upkeep yielded)")
            : "FULL FISCAL MODE (All Statecraft tax, upkeep, and Central Bank levers active)";

        private SGModKey? _toggleWindowKey;
        private StatecraftUI? _ui;
        private SGModDraw? _districtDraw;
        private GameObject? _runnerHost;
        private StatecraftSceneRunner? _runner;
        private Texture2D? _generatedIconTexture;
        private bool _eventsSubscribed;
        private readonly List<Vec2> _draftPolygon = new List<Vec2>();
        public bool IsPaintingDistrict { get; private set; }

        public override void OnLoad()
        {
            Instance = this;
            Settings = SGModSettings.Load<StatecraftSettings>(this) ?? new StatecraftSettings();
            SafeHarmony = new SafeHarmony(this);

            StatecraftPatches.RegisterAll(SafeHarmony);
            Playset = PlaysetDetector.Detect();
            ApplyComplementModeDefaults();
            CrossModBus.RegisterStatecraftLoaded();

            _toggleWindowKey = SGModAPI.RegisterKey(this, "statecraft_toggle", "Statecraft Window", KeyCode.None);

            if (!_eventsSubscribed)
            {
                SGModAPI.MonthStarted += OnMonthStarted;
                SGModAPI.DayPassed += OnDayPassed;
                _eventsSubscribed = true;
            }

            Log($"{ModBuildInfo.StatecraftTitle} v{ModBuildInfo.Version} loaded. {SafeHarmony.GetSummaryLine()}. {ComplementModeStatus}. {Playset.SummaryLine}");
        }

        public override void OnSceneReady()
        {
            // Reset all per-city state before saved city rebuilds
            Engine = new StatecraftEngine(ComputeInitialSeed());
            LatestTickResult = null;
            LatestMacro = default;
            LastMoneyPrintMonthCredited = -1;
            _draftPolygon.Clear();
            IsPaintingDistrict = false;
            CrossModBus.ClearCityStatecraft();

            DisposeSceneResources();

            _districtDraw = new SGModDraw
            {
                visible = Settings.ShowDistrictOverlays
            };

            _ui = new StatecraftUI(this);

            _runnerHost = new GameObject("CsmStatecraftSceneRunner");
            _runner = _runnerHost.AddComponent<StatecraftSceneRunner>();
            _runner.Bind(this);

            Sprite icon = ModUiHelpers.LoadOrCreateToolbarIcon(
                Folder,
                new Color(0.84f, 0.65f, 0.22f, 1f),
                new Color(0.98f, 0.92f, 0.62f, 1f),
                out _generatedIconTexture);
            SGModAPI.AddToolButton(icon, "CSM: Statecraft (Ctrl+Shift+1)", ToggleWindow);
        }

        public override void OnLoadData(string folder)
        {
            try
            {
                KeyedSaveBlock? block = ModSaveStore.ReadSaveBlockOrNull(folder, SaveFileName, SaveReadMode.LenientProduction);
                if (block != null)
                {
                    Engine.LoadFromBlock(block, SaveReadMode.LenientProduction);
                    Log($"Loaded Statecraft save ({Engine.State.CountActiveNonNeutralPolicies()} active policies, {Engine.State.CustomPolicies.Count} custom laws, {Engine.State.Districts.Count} districts).");
                }
            }
            catch (Exception ex)
            {
                LogWarning($"Failed to load Statecraft save data (falling back to fresh state): {ex.Message}");
                Engine = new StatecraftEngine(ComputeInitialSeed());
            }
        }

        public override void OnCityReady(bool loadedFromSave)
        {
            MapInfo = MapBoundsResolver.ReadLive();
            Playset = PlaysetDetector.Detect();
            ApplyComplementModeDefaults();

            ExtendedCityTelemetry telemetry = CityMacroCollector.Collect();
            LatestMacro = telemetry.Macro;

            if (!loadedFromSave || LatestTickResult == null)
            {
                LatestTickResult = Engine.StepMonth(LatestMacro);
                LastMoneyPrintMonthCredited = LatestMacro.MonthIndex;
            }

            PublishBusSnapshot();
            RedrawDistrictOverlays();
            _ui?.RefreshIfOpen();

            Log($"City ready (loadedFromSave={loadedFromSave}, map={MapInfo.WidthMeters:0}x{MapInfo.DepthMeters:0}m, Meridian={MapInfo.IsMeridianScale}, gov={PoliticalCompass.GetDisplayName(Engine.State.Compass.GovernmentType)}, complementMode={IsComplementModeActive}).");
        }

        public override void OnSave(string folder)
        {
            try
            {
                KeyedSaveBlock block = Engine.SaveToBlock();
                ModSaveStore.WriteSaveBlockAtomic(folder, SaveFileName, block);
            }
            catch (Exception ex)
            {
                LogError($"Failed to save Statecraft data: {ex.Message}");
            }
        }

        public override void OnSceneUnloading()
        {
            IsPaintingDistrict = false;
            _draftPolygon.Clear();
            CrossModBus.ClearCityStatecraft();
            DisposeSceneResources();
        }

        public override void OnSettingsUI(SGModSettingsUI ui)
        {
            ui.AddHeader($"{ModBuildInfo.StatecraftTitle} v{ModBuildInfo.Version}");
            ui.AddText($"Hotkey: Ctrl+Shift+1 (rebindable)  |  Soft-Stacking Mode (2A): {Playset.SummaryLine}");
            ui.AddText($"Fiscal Mode: {ComplementModeStatus}");
            if (SafeHarmony != null)
            {
                ui.AddText(SafeHarmony.GetSummaryLine());
                IReadOnlyList<PatchRecord> records = SafeHarmony.GetRecords();
                for (int i = 0; i < records.Count; i++)
                {
                    PatchRecord r = records[i];
                    string badge = r.Applied ? "[OK]" : "[SKIP]";
                    ui.AddText($"  {badge} {r.TargetName} - {r.StatusMessage}");
                }
            }

            ui.AddHeader("Simulation Systems");
            ui.AddToggle("Policy Fiscal Effects (Central Bank Bond Spreads, Printing, & Policy Budget)", Settings.EnablePolicyFiscalEffects, v =>
            {
                Settings.EnablePolicyFiscalEffects = v;
                SGModSettings.Save(this, Settings);
            });
            ui.AddToggle("Complement Mode: Yield Flat Tax/Upkeep Multipliers (Auto-ON with Transitional Gov / Civic Charter / City Admin / Fair Budget / Economy Tuning)", Settings.YieldFlatTaxMultipliers, v =>
            {
                Settings.YieldFlatTaxMultipliers = v;
                Settings.HasExplicitYieldFlatTaxPreference = true;
                SGModSettings.Save(this, Settings);
                _ui?.RefreshIfOpen();
            });
            ui.AddToggle("Demand, Mobility & Lot Modifiers", Settings.EnableDemandAndMobilityEffects, v =>
            {
                Settings.EnableDemandAndMobilityEffects = v;
                SGModSettings.Save(this, Settings);
            });
            ui.AddToggle("Social Unrest, Strikes & Protests", Settings.EnableUnrestAndStrikes, v =>
            {
                Settings.EnableUnrestAndStrikes = v;
                SGModSettings.Save(this, Settings);
            });
            ui.AddToggle("Populate Dormant Census.policies Inspector Field", Settings.EnableCensusPolicyDisplay, v =>
            {
                Settings.EnableCensusPolicyDisplay = v;
                SGModSettings.Save(this, Settings);
            });
            ui.AddToggle("Append Citizen Political Voice to CensusAgent", Settings.EnableCitizenPoliticalVoice, v =>
            {
                Settings.EnableCitizenPoliticalVoice = v;
                SGModSettings.Save(this, Settings);
            });
            ui.AddToggle("Launch Election Fireworks", Settings.EnableElectionFireworks, v =>
            {
                Settings.EnableElectionFireworks = v;
                SGModSettings.Save(this, Settings);
            });
            ui.AddToggle("Render World District Polygon Overlays", Settings.ShowDistrictOverlays, v =>
            {
                Settings.ShowDistrictOverlays = v;
                SGModSettings.Save(this, Settings);
                if (_districtDraw != null)
                {
                    _districtDraw.visible = v;
                }
            });
        }

        private void ApplyComplementModeDefaults()
        {
            if (!Settings.HasExplicitYieldFlatTaxPreference && Playset.HasExternalPolicyOrTaxOverhaul)
            {
                Settings.YieldFlatTaxMultipliers = true;
            }
        }

        public void ToggleWindow()
        {
            _ui?.Toggle();
        }

        public PolicyEnactResult EnactPolicy(string policyId, int stanceIndex)
        {
            PolicyEnactResult res = Engine.EnactPolicy(policyId, stanceIndex);
            if (res.Success && res.Changed)
            {
                if (res.GeneratedEvent != null)
                {
                    ModUiHelpers.PublishHeadline("Statecraft", res.GeneratedEvent.Title, res.GeneratedEvent.Body);
                }

                PublishBusSnapshot();
                _ui?.RefreshIfOpen();
            }

            return res;
        }

        public void SetCentralBankPolicyRate(int policyRateBp)
        {
            Engine.SetCentralBankPolicyRate(policyRateBp);
            PublishBusSnapshot();
            _ui?.RefreshIfOpen();
        }

        public void SetMonthlyMoneyPrint(long monthlyPrintMinor)
        {
            Engine.SetMonthlyMoneyPrint(monthlyPrintMinor);
            PublishBusSnapshot();
            _ui?.RefreshIfOpen();
        }

        public void CallSnapElection()
        {
            if (Engine.State.IsAutocracy)
            {
                SGModAPI.Notify("[Statecraft] Elections are suspended under an autocratic regime.", 4f);
                return;
            }

            ExtendedCityTelemetry telemetry = CityMacroCollector.Collect();
            LatestMacro = telemetry.Macro;
            NewsEvent? snapNews = Engine.CallSnapElection(LatestMacro);
            if (snapNews != null)
            {
                ModUiHelpers.PublishHeadline("Statecraft", snapNews.Title, snapNews.Body);
            }

            PublishBusSnapshot();
            _ui?.RefreshIfOpen();
        }

        public bool TryAddCustomPolicy(CustomPolicySpec spec, out string? error)
        {
            bool ok = Engine.TryAddOrUpdateCustomPolicy(spec, out error);
            if (ok)
            {
                SGModAPI.Notify($"[Statecraft] Enacted custom law {spec.Name}.", 4f);
                PublishBusSnapshot();
                _ui?.RefreshIfOpen();
            }
            else if (!string.IsNullOrEmpty(error))
            {
                SGModAPI.Notify($"[Statecraft] {error}", 4f);
            }

            return ok;
        }

        public void SetCustomPolicyEnabled(string policyId, bool enabled)
        {
            if (Engine.SetCustomPolicyEnabled(policyId, enabled))
            {
                PublishBusSnapshot();
                _ui?.RefreshIfOpen();
            }
        }

        public void RemoveCustomPolicy(string policyId)
        {
            if (Engine.RemoveCustomPolicy(policyId))
            {
                SGModAPI.Notify("[Statecraft] Custom law repealed.", 3f);
                PublishBusSnapshot();
                _ui?.RefreshIfOpen();
            }
        }

        public void StartDistrictPainting()
        {
            _draftPolygon.Clear();
            IsPaintingDistrict = true;
            SGModAPI.Notify("[Statecraft] District Painter active: Left-click terrain to add 3+ corners, Right-click or Finish button to save.", 5f);
            RedrawDistrictOverlays();
            _ui?.RefreshIfOpen();
        }

        public void CancelDistrictPainting()
        {
            IsPaintingDistrict = false;
            _draftPolygon.Clear();
            RedrawDistrictOverlays();
            _ui?.RefreshIfOpen();
        }

        public int DraftVertexCount => _draftPolygon.Count;

        public void AddDraftVertex(Vector3 worldPos)
        {
            if (!IsPaintingDistrict)
            {
                return;
            }

            _draftPolygon.Add(new Vec2(worldPos.x, worldPos.z));
            RedrawDistrictOverlays();
            _ui?.RefreshIfOpen();
        }

        public bool CommitDraftDistrict(string name)
        {
            if (_draftPolygon.Count < 3)
            {
                SGModAPI.Notify("[Statecraft] Place at least 3 terrain vertices before finishing a district.", 4f);
                return false;
            }

            string cleanName = string.IsNullOrWhiteSpace(name)
                ? $"District {Engine.State.Districts.Count + 1}"
                : name.Trim();
            string id = "dist_" + Guid.NewGuid().ToString("N").Substring(0, 8);
            var district = new DistrictDefinition(id, cleanName, _draftPolygon.ToArray(), new DistrictOrdinances());
            Engine.AddOrReplaceDistrict(district);

            IsPaintingDistrict = false;
            _draftPolygon.Clear();
            RedrawDistrictOverlays();
            PublishBusSnapshot();
            SGModAPI.Notify($"[Statecraft] District {cleanName} created.", 4f);
            _ui?.RefreshIfOpen();
            return true;
        }

        public void CreateQuickDistrictAtCamera(string name)
        {
            Vector3 center = Vector3.zero;
            if (Raycaster.mainCamera != null)
            {
                Vector3 camPos = Raycaster.mainCamera.transform.position;
                Vector3 fwd = Raycaster.mainCamera.transform.forward;
                if (Math.Abs(fwd.y) > 0.05f)
                {
                    float t = -camPos.y / fwd.y;
                    if (t > 0f && t < 3000f)
                    {
                        center = camPos + (fwd * t);
                    }
                    else
                    {
                        center = new Vector3(camPos.x, 0f, camPos.z);
                    }
                }
                else
                {
                    center = new Vector3(camPos.x, 0f, camPos.z);
                }
            }

            float half = 180f;
            var poly = new Vec2[]
            {
                new Vec2(center.x - half, center.z - half),
                new Vec2(center.x + half, center.z - half),
                new Vec2(center.x + half, center.z + half),
                new Vec2(center.x - half, center.z + half)
            };

            string cleanName = string.IsNullOrWhiteSpace(name)
                ? $"District {Engine.State.Districts.Count + 1}"
                : name.Trim();
            string id = "dist_" + Guid.NewGuid().ToString("N").Substring(0, 8);
            Engine.AddOrReplaceDistrict(new DistrictDefinition(id, cleanName, poly, new DistrictOrdinances()));
            RedrawDistrictOverlays();
            PublishBusSnapshot();
            SGModAPI.Notify($"[Statecraft] Created quick district {cleanName}.", 4f);
            _ui?.RefreshIfOpen();
        }

        public void RemoveDistrict(string districtId)
        {
            if (Engine.RemoveDistrict(districtId))
            {
                RedrawDistrictOverlays();
                PublishBusSnapshot();
                _ui?.RefreshIfOpen();
            }
        }

        public void NotifyDistrictOrdinancesChanged()
        {
            RedrawDistrictOverlays();
            PublishBusSnapshot();
            _ui?.RefreshIfOpen();
        }

        public void RedrawDistrictOverlays()
        {
            if (_districtDraw == null)
            {
                return;
            }

            _districtDraw.Clear();
            _districtDraw.visible = Settings.ShowDistrictOverlays || IsPaintingDistrict;
            if (!_districtDraw.visible)
            {
                return;
            }

            List<DistrictDefinition> districts = Engine.State.Districts;
            for (int i = 0; i < districts.Count; i++)
            {
                DistrictDefinition d = districts[i];
                if (d.Polygon.Count < 3)
                {
                    continue;
                }

                var pts = new List<Vector3>(d.Polygon.Count);
                float sumX = 0f;
                float sumZ = 0f;
                for (int p = 0; p < d.Polygon.Count; p++)
                {
                    Vec2 v = d.Polygon[p];
                    float y = SampleTerrainY(v.X, v.Z) + 1.5f;
                    pts.Add(new Vector3(v.X, y, v.Z));
                    sumX += v.X;
                    sumZ += v.Z;
                }

                Color col = PickDistrictColor(i, d.Ordinances);
                _districtDraw.Polyline(pts, col, 4f, closed: true);

                float cx = sumX / d.Polygon.Count;
                float cz = sumZ / d.Polygon.Count;
                float cy = SampleTerrainY(cx, cz) + 8f;
                _districtDraw.Label(new Vector3(cx, cy, cz), d.Name, col);
            }

            if (IsPaintingDistrict && _draftPolygon.Count > 0)
            {
                var draftPts = new List<Vector3>(_draftPolygon.Count);
                Color draftColor = new Color(0.98f, 0.86f, 0.24f, 1f);
                for (int i = 0; i < _draftPolygon.Count; i++)
                {
                    Vec2 v = _draftPolygon[i];
                    Vector3 pt = new Vector3(v.X, SampleTerrainY(v.X, v.Z) + 2f, v.Z);
                    draftPts.Add(pt);
                    _districtDraw.Marker(pt, draftColor, 8f);
                }

                if (draftPts.Count >= 2)
                {
                    _districtDraw.Polyline(draftPts, draftColor, 3f, closed: draftPts.Count >= 3);
                }
            }
        }

        internal void OnFrameUpdate()
        {
            bool combo = ModUiHelpers.IsCtrlShiftHotkeyDown(KeyCode.Alpha1);
            bool rebound = _toggleWindowKey != null && _toggleWindowKey.key != KeyCode.None && _toggleWindowKey.Down;
            if (combo || rebound)
            {
                ToggleWindow();
            }

            if (IsPaintingDistrict && !Raycaster.overUI)
            {
                if (Input.GetMouseButtonDown(0))
                {
                    Vector3 pos = Raycaster.hit.point;
                    if (Raycaster.targetTerrain != null || pos.sqrMagnitude > 0.01f)
                    {
                        AddDraftVertex(pos);
                    }
                }
                else if (Input.GetMouseButtonDown(1))
                {
                    if (_draftPolygon.Count >= 3)
                    {
                        CommitDraftDistrict(string.Empty);
                    }
                    else
                    {
                        CancelDistrictPainting();
                    }
                }
            }
        }

        private void OnMonthStarted()
        {
            ExtendedCityTelemetry telemetry = CityMacroCollector.Collect();
            LatestMacro = telemetry.Macro;
            LatestTickResult = Engine.StepMonth(LatestMacro);
            DispatchTickEvents(LatestTickResult);
            PublishBusSnapshot();
            _ui?.RefreshIfOpen();
        }

        private void OnDayPassed()
        {
            ExtendedCityTelemetry telemetry = CityMacroCollector.Collect();
            LatestMacro = telemetry.Macro;
            PublishBusSnapshot();
            if (_ui != null && _ui.IsOpen)
            {
                _ui.RefreshIfOpen();
            }
        }

        private void DispatchTickEvents(StatecraftTickResult tick)
        {
            for (int i = 0; i < tick.GeneratedNews.Count; i++)
            {
                NewsEvent ev = tick.GeneratedNews[i];
                ModUiHelpers.PublishHeadline("Statecraft", ev.Title, ev.Body);

                if (ev.Category == NewsEventCategory.ElectionHeld && Settings.EnableElectionFireworks)
                {
                    try
                    {
                        if (Fireworks._ != null)
                        {
                            int stars = tick.Approval.TotalApprovalBp >= 6500 ? 5 : (tick.Approval.TotalApprovalBp >= 4500 ? 3 : 2);
                            Fireworks._.Launch(stars);
                        }
                    }
                    catch (Exception ex)
                    {
                        LogWarning($"Election fireworks launch skipped: {ex.Message}");
                    }
                }
            }
        }

        private void PublishBusSnapshot()
        {
            CrossModBus.PublishStatecraft(Engine.State, LatestTickResult, LatestMacro);
        }

        private void DisposeSceneResources()
        {
            _ui?.Dispose();
            _ui = null;

            if (_districtDraw != null)
            {
                _districtDraw.Dispose();
                _districtDraw = null;
            }

            if (_runnerHost != null)
            {
                UnityEngine.Object.Destroy(_runnerHost);
                _runnerHost = null;
                _runner = null;
            }

            if (_generatedIconTexture != null)
            {
                UnityEngine.Object.Destroy(_generatedIconTexture);
                _generatedIconTexture = null;
            }
        }

        private static float SampleTerrainY(float x, float z)
        {
            try
            {
                if (Raycaster._ != null)
                {
                    return Raycaster._.GetTerrainHeightAt(new Vector3(x, 0f, z));
                }

                return SGModEdit.GroundHeight(new Vector3(x, 0f, z));
            }
            catch
            {
                return 42f;
            }
        }

        private static Color PickDistrictColor(int index, DistrictOrdinances ord)
        {
            if (ord.SpecialEconomicZone) return new Color(0.24f, 0.84f, 0.56f, 0.95f);
            if (ord.HistoricPreservation) return new Color(0.92f, 0.72f, 0.25f, 0.95f);
            if (ord.RentControl) return new Color(0.32f, 0.68f, 0.96f, 0.95f);
            if (ord.QuietPolicingOrdinance) return new Color(0.76f, 0.52f, 0.95f, 0.95f);

            Color[] palette = new Color[]
            {
                new Color(0.28f, 0.78f, 0.88f, 0.95f),
                new Color(0.92f, 0.54f, 0.26f, 0.95f),
                new Color(0.56f, 0.86f, 0.34f, 0.95f),
                new Color(0.88f, 0.42f, 0.66f, 0.95f)
            };
            return palette[Math.Abs(index) % palette.Length];
        }

        private static ulong ComputeInitialSeed()
        {
            string seedSource = DataManager._ != null && !string.IsNullOrEmpty(DataManager._.saveFolder)
                ? DataManager._.saveFolder
                : "csm-statecraft-city";
            ulong hashed = Csm.Optimality.Core.Determinism.SplitMix64.HashString64(seedSource);
            return hashed == 0UL ? 1UL : hashed;
        }
    }

    internal sealed class StatecraftSceneRunner : MonoBehaviour
    {
        private StatecraftMod? _mod;

        public void Bind(StatecraftMod mod)
        {
            _mod = mod;
        }

        private void Update()
        {
            if (_mod == null)
            {
                return;
            }

            try
            {
                _mod.OnFrameUpdate();
            }
            catch
            {
                // Keep Unity frame loop safe.
            }
        }
    }
}
