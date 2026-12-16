using System;
using System.Collections.Generic;
using Csm.DynamicWorld.Mod.HarmonyShims;
using Csm.DynamicWorld.Mod.UI;
using Csm.Optimality.Core.DynamicWorld;
using Csm.Optimality.Core.Persistence;
using Csm.Optimality.Core.Statecraft;
using Csm.Optimality.Shared;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace Csm.DynamicWorld.Mod
{
    /// <summary>
    /// Mod 6: CSM: Dynamic World - 24h rush-hour schedule synced read-only to Sun._.hour (Meridian-safe),
    /// deterministic 4-season weather with auto-yielding HDRP VolumetricClouds/Fog integration
    /// (yields automatically to Weather Effects &amp; Vibrancy), annual civic festivals, and opt-in urban incidents.
    /// </summary>
    public sealed class DynamicWorldMod : SGCodeMod
    {
        private const string SaveFileName = "dynamicworld.csmopt";

        public static DynamicWorldMod? Instance { get; private set; }
        public DynamicWorldSettings Settings { get; private set; } = new DynamicWorldSettings();
        public SafeHarmony? SafeHarmony { get; private set; }
        public PlaysetStatus Playset { get; private set; } = new PlaysetStatus(
            Array.Empty<Csm.Optimality.Core.CivicPulse.DetectedModInfo>(),
            false, false, false, false, false, "Initializing...");
        public LiveMapInfo MapInfo { get; private set; } = LiveMapInfo.DefaultVanilla;
        public DynamicWorldEngine Engine { get; private set; } = new DynamicWorldEngine(1UL, disastersEnabled: false);
        public HourlyScheduleProfile LatestSchedule { get; private set; } = DynamicWorldEngine.EvaluateScheduleAtSunHourHundredths(900);
        public DynamicWorldDayResult? LatestDayResult { get; private set; }
        public string HdrpSyncStatus { get; private set; } = "Fallback (not yet synced)";
        public bool IsMeridianSunRange { get; private set; }
        public bool IsHdrpVisualYielded => Playset.HasWeatherVisualMods || !Settings.EnableHdrpAtmosphereSync;
        public long CurrentMonthFestivalTourismMinor { get; private set; }
        public long LastCompletedMonthFestivalTourismMinor { get; private set; }

        private readonly List<UrbanDisasterEvent> _activeDisasters = new List<UrbanDisasterEvent>();
        private SGModKey? _rebindableKey;
        private DynamicWorldUI? _ui;
        private SGModDraw? _disasterDraw;
        private GameObject? _runnerHost;
        private DynamicWorldSceneRunner? _runner;
        private Texture2D? _generatedIconTexture;
        private bool _eventsSubscribed;
        private float _clockPollTimer;
        private string _lastAnnouncedFestivalKey = string.Empty;
        private bool _appliedHdrpOverridesInScene;

        public IReadOnlyList<UrbanDisasterEvent> ActiveDisasters => _activeDisasters;

        public override void OnLoad()
        {
            Instance = this;
            Settings = SGModSettings.Load<DynamicWorldSettings>(this) ?? new DynamicWorldSettings();
            SafeHarmony = new SafeHarmony(this);
            DynamicWorldPatches.RegisterAll(SafeHarmony);
            Playset = PlaysetDetector.Detect();
            _rebindableKey = SGModAPI.RegisterKey(this, "dynamic_world_toggle", "Dynamic World Window", KeyCode.None);

            if (!_eventsSubscribed)
            {
                SGModAPI.DayPassed += OnDayPassed;
                SGModAPI.MonthStarted += OnMonthStarted;
                _eventsSubscribed = true;
            }

            HdrpVisualPolicy policy = DynamicWorldEngine.ResolveHdrpVisualPolicy(Playset.HasWeatherVisualMods, Settings.EnableHdrpAtmosphereSync);
            string sha = ModBuildInfo.ResolveGitSha(typeof(DynamicWorldMod).Assembly);
            Log($"{ModBuildInfo.DynamicWorldTitle} v{ModBuildInfo.Version} ({sha}) loaded (Sun._.hour=READ-ONLY, HDRP={policy.StatusReason}, Opt-In Disasters={Settings.EnableOptInDisasters}). {SafeHarmony.GetSummaryLine()}. {Playset.SummaryLine}");
        }

        public override void OnSceneReady()
        {
            Engine = new DynamicWorldEngine(ComputeInitialSeed(), disastersEnabled: Settings.EnableOptInDisasters);
            LatestSchedule = DynamicWorldEngine.EvaluateScheduleAtSunHourHundredths(ReadSunHourHundredths());
            LatestDayResult = null;
            CurrentMonthFestivalTourismMinor = 0L;
            LastCompletedMonthFestivalTourismMinor = 0L;
            _activeDisasters.Clear();
            _lastAnnouncedFestivalKey = string.Empty;
            _clockPollTimer = 0f;
            _appliedHdrpOverridesInScene = false;
            IsMeridianSunRange = ReadIsMeridianSunSpan();
            HdrpSyncStatus = Playset.HasWeatherVisualMods
                ? "Auto-Yielded (Weather Effects / Vibrancy detected; simulation curves active)"
                : "Waiting for city ready";
            CrossModBus.ClearCityDynamicWorld();
            DisposeSceneResources();

            _disasterDraw = new SGModDraw
            {
                visible = Settings.ShowDisasterOverlays
            };
            _ui = new DynamicWorldUI(this);
            _runnerHost = new GameObject("CsmDynamicWorldSceneRunner");
            _runner = _runnerHost.AddComponent<DynamicWorldSceneRunner>();
            _runner.Bind(this);

            Sprite icon = ModUiHelpers.LoadOrCreateToolbarIcon(
                Folder,
                new Color(0.20f, 0.56f, 0.92f, 1f),
                new Color(0.98f, 0.86f, 0.30f, 1f),
                out _generatedIconTexture);
            SGModAPI.AddToolButton(icon, "CSM: Dynamic World (Ctrl+Shift+6)", ToggleWindow);
        }

        public override void OnLoadData(string folder)
        {
            try
            {
                KeyedSaveBlock? block = ModSaveStore.ReadSaveBlockOrNull(folder, SaveFileName, SaveReadMode.LenientProduction);
                if (block != null)
                {
                    Engine.LoadFromBlock(block, SaveReadMode.LenientProduction);
                    Settings.EnableOptInDisasters = Engine.DisastersEnabled;
                    Log($"Loaded Dynamic World save (Season={Engine.CurrentSeason}, Weather={Engine.CurrentWeather}, DisastersEnabled={Engine.DisastersEnabled}).");
                }
            }
            catch (Exception ex)
            {
                LogWarning($"Failed to load Dynamic World save data (falling back to fresh state): {ex.Message}");
                Engine = new DynamicWorldEngine(ComputeInitialSeed(), disastersEnabled: Settings.EnableOptInDisasters);
            }
        }

        public override void OnCityReady(bool loadedFromSave)
        {
            MapInfo = MapBoundsResolver.ReadLive();
            Playset = PlaysetDetector.Detect();
            Engine.DisastersEnabled = Settings.EnableOptInDisasters;
            IsMeridianSunRange = ReadIsMeridianSunSpan();
            RefreshSunSchedule();

            if (LatestDayResult == null)
            {
                EvaluateCurrentDay();
            }
            else
            {
                SyncHdrpPolicyForCurrentWeather(LatestDayResult.Weather);
            }

            RedrawDisasterOverlays();
            _ui?.RefreshIfOpen();
            Log($"City ready (loadedFromSave={loadedFromSave}, {ModBuildInfo.FormatMapSummary(MapInfo)}, SunReadOnly=True, MeridianClock={IsMeridianSunRange}, HdrpStatus={HdrpSyncStatus}, Season={Engine.CurrentSeason}, Weather={Engine.CurrentWeather}).");
        }

        public override void OnSave(string folder)
        {
            try
            {
                Engine.DisastersEnabled = Settings.EnableOptInDisasters;
                KeyedSaveBlock block = Engine.SaveToBlock();
                ModSaveStore.WriteSaveBlockAtomic(folder, SaveFileName, block);
            }
            catch (Exception ex)
            {
                LogError($"Failed to save Dynamic World data: {ex.Message}");
            }
        }

        public override void OnSceneUnloading()
        {
            CrossModBus.ClearCityDynamicWorld();
            DisposeSceneResources();
        }

        public override void OnSettingsUI(SGModSettingsUI ui)
        {
            string sha = ModBuildInfo.ResolveGitSha(typeof(DynamicWorldMod).Assembly);
            ui.AddHeader($"{ModBuildInfo.DynamicWorldTitle} v{ModBuildInfo.Version} (git {sha}) - Load Proof");
            ui.AddText($"Status: LOADED OK  |  Hotkey: Ctrl+Shift+6  |  {ModBuildInfo.FormatMapSummary(MapInfo)}");
            ui.AddText($"Soft-Stacking (2A): {Playset.SummaryLine}");
            ui.AddText($"Sun._.hour Mode: STRICTLY READ-ONLY (Meridian 24h compatible; MeridianClock={IsMeridianSunRange})");
            ui.AddText($"HDRP Atmosphere Sync: {HdrpSyncStatus}");

            if (SafeHarmony != null)
            {
                ui.AddText(SafeHarmony.GetSummaryLine());
                IReadOnlyList<PatchRecord> records = SafeHarmony.GetRecords();
                for (int i = 0; i < records.Count; i++)
                {
                    PatchRecord r = records[i];
                    ui.AddText($"  [{(r.Applied ? "OK" : "SKIP")}] {r.TargetName} - {r.StatusMessage}");
                }
            }

            ui.AddHeader("Subsystem Toggles");
            ui.AddToggle("Enable 24h Rush-Hour Schedule Curves (reads Sun._.hour read-only)", Settings.Enable24hScheduleCurves, v =>
            {
                Settings.Enable24hScheduleCurves = v;
                SGModSettings.Save(this, Settings);
            });
            ui.AddToggle("Enable 4-Season Deterministic Weather Engine", Settings.EnableSeasonsAndWeather, v =>
            {
                Settings.EnableSeasonsAndWeather = v;
                SGModSettings.Save(this, Settings);
            });
            string hdrpToggleLabel = Playset.HasWeatherVisualMods
                ? "Enable Safe HDRP VolumetricClouds & Fog Sync (AUTO-YIELDED to Weather Effects / Vibrancy)"
                : "Enable Safe HDRP VolumetricClouds & Fog Sync";
            ui.AddToggle(hdrpToggleLabel, Settings.EnableHdrpAtmosphereSync, v =>
            {
                Settings.EnableHdrpAtmosphereSync = v;
                SGModSettings.Save(this, Settings);
                if (LatestDayResult != null)
                {
                    SyncHdrpPolicyForCurrentWeather(LatestDayResult.Weather);
                }
                _ui?.RefreshIfOpen();
            });
            ui.AddToggle("Enable Annual Civic Festivals (Tourism & QoL Boost)", Settings.EnableCivicFestivals, v =>
            {
                Settings.EnableCivicFestivals = v;
                SGModSettings.Save(this, Settings);
            });
            ui.AddToggle("Launch Fireworks During Opening Day of Civic Festivals", Settings.EnableFestivalFireworks, v =>
            {
                Settings.EnableFestivalFireworks = v;
                SGModSettings.Save(this, Settings);
            });
            ui.AddToggle("OPT-IN: Enable Urban Disasters (Disabled by Default)", Settings.EnableOptInDisasters, v =>
            {
                SetOptInDisasters(v);
            });
            ui.AddToggle("Render SGModDraw Disaster Alert Markers", Settings.ShowDisasterOverlays, v =>
            {
                Settings.ShowDisasterOverlays = v;
                SGModSettings.Save(this, Settings);
                RedrawDisasterOverlays();
            });
        }

        public void ToggleWindow()
        {
            _ui?.Toggle();
        }

        public void SetOptInDisasters(bool enabled)
        {
            Settings.EnableOptInDisasters = enabled;
            Engine.DisastersEnabled = enabled;
            SGModSettings.Save(this, Settings);
            if (!enabled)
            {
                _activeDisasters.Clear();
                RedrawDisasterOverlays();
            }

            SGModAPI.Notify($"[Dynamic World] Opt-in urban disasters {(enabled ? "ENABLED" : "DISABLED")}.", 3.5f);
            _ui?.RefreshIfOpen();
        }

        public void TriggerOptInDisasterDrill(UrbanDisasterType type)
        {
            if (!Settings.EnableOptInDisasters)
            {
                SGModAPI.Notify("[Dynamic World] Enable Opt-In Disasters first before running a disaster event.", 4f);
                return;
            }

            World? world = World._;
            int totalMonths = world != null ? Math.Max(0, world.totalMonths) : 0;
            int year = 2025 + (totalMonths / 12);
            int month1To12 = (totalMonths % 12) + 1;
            int pop = world != null ? Math.Max(500, world.population) : 5000;

            UrbanDisasterEvent? evt = Engine.TriggerDisaster(type, severityBp: 6500, year, month1To12, pop, MapInfo.Bounds);
            if (evt != null)
            {
                RegisterDisaster(evt);
                _ui?.RefreshIfOpen();
            }
        }

        public void RepairAllDisasters()
        {
            if (_activeDisasters.Count == 0)
            {
                return;
            }

            long totalCostMinor = 0L;
            for (int i = 0; i < _activeDisasters.Count; i++)
            {
                totalCostMinor += _activeDisasters[i].EstimatedRepairCostMinor;
            }

            ModUiHelpers.TryChargeTreasuryMinor(totalCostMinor);
            int cleared = _activeDisasters.Count;
            _activeDisasters.Clear();
            RedrawDisasterOverlays();
            SGModAPI.Notify($"[Dynamic World] Repaired {cleared} disaster zone(s) for {ModUiHelpers.FormatMinorCurrency(totalCostMinor)}.", 4f);
            _ui?.RefreshIfOpen();
        }

        public void LaunchCelebrationFireworks()
        {
            try
            {
                Fireworks._?.Launch(4);
                SGModAPI.Notify("[Dynamic World] Civic fireworks launched!", 3f);
            }
            catch (Exception ex)
            {
                LogWarning($"Fireworks launch skipped: {ex.Message}");
            }
        }

        internal void OnFrameUpdate(float deltaTime)
        {
            bool combo = ModUiHelpers.IsCtrlShiftHotkeyDown(KeyCode.Alpha6);
            bool rebound = _rebindableKey != null && _rebindableKey.key != KeyCode.None && _rebindableKey.Down;
            if (combo || rebound)
            {
                ToggleWindow();
            }

            _clockPollTimer += deltaTime;
            if (_clockPollTimer >= 0.5f)
            {
                _clockPollTimer = 0f;
                RefreshSunSchedule();
            }
        }

        private void OnDayPassed()
        {
            EvaluateCurrentDay();
        }

        private void OnMonthStarted()
        {
            LastCompletedMonthFestivalTourismMinor = CurrentMonthFestivalTourismMinor;
            CurrentMonthFestivalTourismMinor = 0L;
            _ui?.RefreshIfOpen();
        }

        private void EvaluateCurrentDay()
        {
            try
            {
                World? world = World._;
                int totalMonths = world != null ? Math.Max(0, world.totalMonths) : 0;
                int year = 2025 + (totalMonths / 12);
                int month1To12 = (totalMonths % 12) + 1;
                int dayOfMonth = world != null ? Math.Clamp(world.day + 1, 1, 30) : 1;
                int pop = world != null ? Math.Max(0, world.population) : 0;
                Engine.DisastersEnabled = Settings.EnableOptInDisasters;

                LivingBlocksBusSnapshot lb = CrossModBus.GetLivingBlocksSnapshot();
                DynamicWorldDayResult dayRes = Engine.StepDay(
                    year: year,
                    month1To12: month1To12,
                    dayOfMonth: dayOfMonth,
                    population: pop,
                    mapBounds: MapInfo.Bounds,
                    megaprojectPrestigeBp: lb.PrestigeBonusBp);
                LatestDayResult = dayRes;

                // Publish weather telemetry to CrossModBus for Mod 4 (Lifelines) & Mod 5 (Signal Control)
                if (Settings.EnableSeasonsAndWeather)
                {
                    int weatherWearBp = 1500 + (dayRes.Weather.PrecipitationIntensityBp / 4);
                    CrossModBus.PublishDynamicWorld(new DynamicWorldBusSnapshot(
                        seasonalPowerLoadMultiplierBp: dayRes.Weather.CombinedUtilityLoadMultiplierBp,
                        seasonalWaterLoadMultiplierBp: dayRes.Weather.CoolingLoadMultiplierBp,
                        weatherRoadSpeedMultiplierBp: dayRes.Weather.RoadSpeedMultiplierBp,
                        weatherWearBp: Math.Clamp(weatherWearBp, 1000, 7500)));

                    SyncHdrpPolicyForCurrentWeather(dayRes.Weather);
                }

                // Handle annual civic festivals
                if (Settings.EnableCivicFestivals && dayRes.ActiveFestival != null)
                {
                    CurrentMonthFestivalTourismMinor += dayRes.ActiveFestival.DailyTourismRevenueBurstMinor;
                    string key = $"{year}_{dayRes.ActiveFestival.Type}";
                    if (dayRes.ActiveFestival.OpeningHeadline != null && !string.Equals(_lastAnnouncedFestivalKey, key, StringComparison.Ordinal))
                    {
                        _lastAnnouncedFestivalKey = key;
                        ModUiHelpers.PublishHeadline(
                            "Dynamic World",
                            dayRes.ActiveFestival.OpeningHeadline.Title,
                            dayRes.ActiveFestival.OpeningHeadline.Body);

                        if (Settings.EnableFestivalFireworks)
                        {
                            try { Fireworks._?.Launch(4); } catch { }
                        }
                    }
                }

                // Handle opt-in urban disasters
                if (Settings.EnableOptInDisasters && dayRes.TriggeredDisaster != null)
                {
                    RegisterDisaster(dayRes.TriggeredDisaster);
                }

                _ui?.RefreshIfOpen();
            }
            catch (Exception ex)
            {
                LogWarning($"Dynamic World daily tick warning: {ex.Message}");
            }
        }

        private void RegisterDisaster(UrbanDisasterEvent evt)
        {
            _activeDisasters.Add(evt);
            if (_activeDisasters.Count > 12)
            {
                _activeDisasters.RemoveAt(0);
            }

            ModUiHelpers.PublishHeadline("Dynamic World", evt.Headline.Title, evt.Headline.Body, 6f);
            RedrawDisasterOverlays();
        }

        private void RefreshSunSchedule()
        {
            if (!Settings.Enable24hScheduleCurves)
            {
                return;
            }

            IsMeridianSunRange = ReadIsMeridianSunSpan();
            int hundredths = ReadSunHourHundredths();
            LatestSchedule = DynamicWorldEngine.EvaluateScheduleAtSunHourHundredths(hundredths);
        }

        /// <summary>
        /// Strictly read-only inspection of Sun._.hour. Never mutates Sun._, _SGSunDirection, or sky exposure.
        /// </summary>
        private static int ReadSunHourHundredths()
        {
            try
            {
                if (Sun._ != null && !float.IsNaN(Sun._.hour) && !float.IsInfinity(Sun._.hour))
                {
                    float wrapped = Sun._.hour % 24f;
                    if (wrapped < 0f) wrapped += 24f;
                    return Math.Clamp((int)Math.Round(wrapped * 100f), 0, 2400);
                }
            }
            catch
            {
                // Fallback to 09:00 if Sun singleton is unavailable.
            }

            return 900;
        }

        /// <summary>
        /// Strictly read-only check of Sun._.minHour / maxHour to distinguish Meridian 0..24h from vanilla 9..17.15h.
        /// </summary>
        private static bool ReadIsMeridianSunSpan()
        {
            try
            {
                if (Sun._ != null &&
                    !float.IsNaN(Sun._.minHour) && !float.IsInfinity(Sun._.minHour) &&
                    !float.IsNaN(Sun._.maxHour) && !float.IsInfinity(Sun._.maxHour))
                {
                    int minH = Math.Clamp((int)Math.Round(Sun._.minHour * 100f), 0, 2400);
                    int maxH = Math.Clamp((int)Math.Round(Sun._.maxHour * 100f), 0, 2400);
                    return DynamicWorldEngine.IsMeridianFullDaySpan(minH, maxH);
                }
            }
            catch
            {
                // Fallback to false if Sun singleton is unavailable.
            }

            return false;
        }

        private void SyncHdrpPolicyForCurrentWeather(WeatherEffects weather)
        {
            HdrpVisualPolicy policy = DynamicWorldEngine.ResolveHdrpVisualPolicy(
                Playset.HasWeatherVisualMods,
                Settings.EnableHdrpAtmosphereSync);

            if (!policy.ShouldApplyHdrpOverrides)
            {
                ReleaseHdrpOverridesIfPreviouslyApplied();
                HdrpSyncStatus = policy.StatusReason;
                return;
            }

            ApplyHdrpAtmosphere(weather);
        }

        private void ReleaseHdrpOverridesIfPreviouslyApplied()
        {
            if (!_appliedHdrpOverridesInScene)
            {
                return;
            }

            _appliedHdrpOverridesInScene = false;
            try
            {
                PlayerSettings? ps = PlayerSettings._;
                Volume? volume = ps != null ? ps.m_Volume : null;
                VolumeProfile? profile = volume != null ? volume.profile : null;
                if (profile == null) return;

                if (profile.TryGet<VolumetricClouds>(out VolumetricClouds clouds) && clouds != null)
                {
                    clouds.densityMultiplier.overrideState = false;
                    clouds.sunLightDimmer.overrideState = false;
                }

                if (profile.TryGet<Fog>(out Fog fog) && fog != null)
                {
                    fog.meanFreePath.overrideState = false;
                }
            }
            catch
            {
                // Best-effort release only.
            }
        }

        private void ApplyHdrpAtmosphere(WeatherEffects weather)
        {
            // Double-guard: never write HDRP VolumetricClouds or Fog when Weather Effects or Vibrancy is loaded.
            if (Playset.HasWeatherVisualMods)
            {
                ReleaseHdrpOverridesIfPreviouslyApplied();
                HdrpSyncStatus = "Auto-Yielded (Weather Effects / Vibrancy detected; simulation curves active)";
                return;
            }

            try
            {
                PlayerSettings? ps = PlayerSettings._;
                Volume? volume = ps != null ? ps.m_Volume : null;
                VolumeProfile? profile = volume != null ? volume.profile : null;
                if (profile == null)
                {
                    HdrpSyncStatus = "Fallback (HDRP Volume unavailable)";
                    return;
                }

                bool touched = false;
                if (profile.TryGet<VolumetricClouds>(out VolumetricClouds clouds) && clouds != null)
                {
                    float cover = Mathf.Clamp01(weather.CloudCoverBp / 10000f);
                    clouds.densityMultiplier.overrideState = true;
                    clouds.densityMultiplier.value = Mathf.Lerp(0.18f, 0.88f, cover);
                    clouds.sunLightDimmer.overrideState = true;
                    clouds.sunLightDimmer.value = Mathf.Lerp(1.0f, 0.55f, cover);
                    touched = true;
                }

                if (profile.TryGet<Fog>(out Fog fog) && fog != null)
                {
                    float fogRatio = Mathf.Clamp01(weather.FogDensityBp / 10000f);
                    fog.meanFreePath.overrideState = true;
                    fog.meanFreePath.value = Mathf.Lerp(2800f, 380f, fogRatio);
                    touched = true;
                }

                _appliedHdrpOverridesInScene = touched;
                HdrpSyncStatus = touched
                    ? $"HDRP Active (Clouds {weather.CloudCoverBp / 100}%, Fog {weather.FogDensityBp / 100}%)"
                    : "Fallback (No VolumetricClouds/Fog components in VolumeProfile)";
            }
            catch (Exception ex)
            {
                HdrpSyncStatus = $"Fallback ({ex.GetType().Name})";
            }
        }

        public void RedrawDisasterOverlays()
        {
            if (_disasterDraw == null) return;
            _disasterDraw.Clear();
            _disasterDraw.visible = Settings.ShowDisasterOverlays && Settings.EnableOptInDisasters && _activeDisasters.Count > 0;
            if (!_disasterDraw.visible) return;

            Color redAlert = new Color(1.0f, 0.22f, 0.18f, 1f);
            for (int i = 0; i < _activeDisasters.Count; i++)
            {
                UrbanDisasterEvent d = _activeDisasters[i];
                for (int k = 0; k < d.AffectedCoordinates.Count; k++)
                {
                    Vec2 pt = d.AffectedCoordinates[k];
                    float y = ModUiHelpers.SampleTerrainY(pt.X, pt.Z) + 3f;
                    Vector3 worldPos = new Vector3(pt.X, y, pt.Z);
                    _disasterDraw.Circle(worldPos, 35f, redAlert, 3.5f);
                    _disasterDraw.Marker(worldPos, redAlert, 10f);
                    if (k == 0)
                    {
                        _disasterDraw.Label(worldPos + new Vector3(0f, 10f, 0f), $"ALERT: {d.Type} (Repair {ModUiHelpers.FormatMinorCurrency(d.EstimatedRepairCostMinor)})", redAlert);
                    }
                }
            }
        }

        private static ulong ComputeInitialSeed()
        {
            try
            {
                string seedSource = DataManager._ != null && !string.IsNullOrEmpty(DataManager._.saveFolder)
                    ? DataManager._.saveFolder
                    : "csm-dynamic-world-city";
                ulong hashed = Csm.Optimality.Core.Determinism.SplitMix64.HashString64(seedSource);
                return hashed == 0UL ? 1UL : hashed;
            }
            catch
            {
                return 42UL;
            }
        }

        private void DisposeSceneResources()
        {
            _ui?.Dispose();
            _ui = null;

            if (_disasterDraw != null)
            {
                _disasterDraw.Clear();
                _disasterDraw.Dispose();
                _disasterDraw = null;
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
    }

    internal sealed class DynamicWorldSceneRunner : MonoBehaviour
    {
        private DynamicWorldMod? _mod;
        public void Bind(DynamicWorldMod mod) => _mod = mod;
        private void Update() => _mod?.OnFrameUpdate(Time.unscaledDeltaTime);
    }
}
