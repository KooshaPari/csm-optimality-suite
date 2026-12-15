using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Csm.CivisMetropolis.Mod.Adapters;
using Csm.CivisMetropolis.Mod.Data;
using Csm.CivisMetropolis.Mod.UI;
using Csm.CivisMetropolis.Mod.Visuals;
using Csm.Optimality.Shared;
using UnityEngine;
using Wsii.Civis.Core;
using Wsii.Civis.Core.Air;
using Wsii.Civis.Core.Naval;
using Wsii.Civis.Core.Planning;

namespace Csm.CivisMetropolis.Mod
{
    /// <summary>
    /// Mod 8: CSM: Civis Metropolis — Continuous Living-World Combined-Arms Warfare, Geopolitics,
    /// Road-Coupled Physical Convoys, WorldBox God Toolbar, WCON &amp; 4-Tier Direct Control Authority
    /// powered by host-neutral Wsii.Civis.Core (netstandard2.1).
    /// </summary>
    public sealed class CivisMetropolisMod : SGCodeMod
    {
        public const string ModId = "c4e8a2f19b6d4057a3c8e1d7f2096b54";
        public const string ModTitle = "CSM: Civis Metropolis";
        private const int TrafficSampleFrameStride = 30;

        public static CivisMetropolisMod? Instance { get; private set; }

        public CivisMetropolisSettings Settings { get; private set; } = new CivisMetropolisSettings();
        public PlaysetStatus Playset { get; private set; } = new PlaysetStatus(Array.Empty<Csm.Optimality.Core.CivicPulse.DetectedModInfo>(), false, false, false, false, false, "Initializing...");
        public LiveMapInfo MapInfo { get; private set; } = LiveMapInfo.DefaultVanilla;
        public CsmTerrainWorldSize? TerrainWorldSize { get; private set; }
        public ModernRosterCatalog Roster { get; private set; } = new ModernRosterCatalog();
        public TacticalAuthorityRegistry Tactical { get; } = new TacticalAuthorityRegistry();
        public CivisOverlayFlags Overlays { get; } = new CivisOverlayFlags();

        public CivisWorldState World { get; private set; } = new CivisWorldState();
        public LordAiPlannerSystem? Planner { get; private set; }
        public CivisBudgetApplySystem? BudgetApply { get; private set; }
        public CsmAirDefenseRegistrationSink AirDefenseSink { get; } = new CsmAirDefenseRegistrationSink();

        public float LatestRoadCongestionPercent { get; private set; }
        public string CoreVersion { get; private set; } = "0.0.0";
        public int ActiveUnitMeshes => _renderer?.ActivePooledUnitMeshes ?? 0;
        public int CulledUnitMeshes => _renderer?.CulledUnitCount ?? 0;
        public int ActiveVfxCount => _renderer?.ActiveVfxCount ?? 0;
        public int DroppedVfxCount => _renderer?.DroppedVfxCount ?? 0;

        private SGModKey? _toggleWindowKey;
        private CivisWarRoomUI? _ui;
        private PooledBattlefieldRenderer? _renderer;
        private GameObject? _runnerHost;
        private CivisSceneRunner? _runner;
        private Texture2D? _generatedIconTexture;
        private bool _eventsSubscribed;
        private bool _loadedFromDiskSave;
        private int _trafficFrameCounter;
        private int _commandSeq;
        private int _neighborSeedCounter;
        private int _fobCounter;
        private float _overlayRefreshAccum;

        public override void OnLoad()
        {
            Instance = this;
            Settings = SGModSettings.Load<CivisMetropolisSettings>(this) ?? new CivisMetropolisSettings();
            SyncOverlaysFromSettings();

            CoreVersion = typeof(CivisWorldState).Assembly.GetName().Version?.ToString(3) ?? "1.0.0";
            Playset = PlaysetDetector.Detect();
            LoadRosterCatalog();

            // Hotkey F11 avoids F7 (Mod Console), F8 (Sandbox Menu), F9 (Statecraft), F10 (Civic Pulse)
            _toggleWindowKey = SGModAPI.RegisterKey(this, "civis_metropolis_toggle", "Civis Metropolis War Room", KeyCode.F11);

            if (!_eventsSubscribed)
            {
                SGModAPI.DayPassed += OnDayPassed;
                SGModAPI.MonthStarted += OnMonthStarted;
                SGModAPI.TrafficUpdated += OnTrafficUpdated;
                SGModAPI.RoadNetworkChanged += OnRoadNetworkChanged;
                _eventsSubscribed = true;
            }

            Log($"{ModTitle} v{ModBuildInfo.Version} loaded (Wsii.Civis.Core v{CoreVersion}, Roster='{Roster.ActivePackId}' [{Roster.Count} units]). {Playset.SummaryLine}");
        }

        public override void OnSceneReady()
        {
            // Reset all per-city state before saved city load runs
            World = new CivisWorldState();
            Tactical.Clear();
            LatestRoadCongestionPercent = 0f;
            _loadedFromDiskSave = false;
            _trafficFrameCounter = 0;
            _commandSeq = 0;
            _neighborSeedCounter = 0;
            _fobCounter = 0;
            _overlayRefreshAccum = 0f;
            CivisCrossModPublisher.Clear();

            DisposeSceneResources();

            _renderer = new PooledBattlefieldRenderer(Settings.MaxActiveVfxCap)
            {
                UnitLodDistanceMeters = Settings.UnitLodDistanceMeters
            };
            _ui = new CivisWarRoomUI(this);

            _runnerHost = new GameObject("CsmCivisMetropolisSceneRunner");
            _runner = _runnerHost.AddComponent<CivisSceneRunner>();
            _runner.Bind(this);

            Sprite icon = ModUiHelpers.LoadOrCreateToolbarIcon(
                Folder,
                new Color(0.84f, 0.28f, 0.22f, 1f),
                new Color(0.98f, 0.82f, 0.34f, 1f),
                out _generatedIconTexture);
            SGModAPI.AddToolButton(icon, $"{ModTitle} (F11)", ToggleWindow);
        }

        public override void OnLoadData(string folder)
        {
            try
            {
                CivisWorldState? loaded = CivisWorldPersistence.LoadWorldOrNull(
                    folder,
                    CivisWorldPersistence.DefaultSaveFileName,
                    strictTagCheck: false);

                if (loaded != null)
                {
                    World = loaded;
                    _loadedFromDiskSave = true;
                    Log($"Loaded Civis world state from '{CivisWorldPersistence.DefaultSaveFileName}' (Tick={World.CurrentTick}, Polities={World.Polities.Count}, Sites={World.Sites.Count}, Units={World.Units.Count}).");
                }
            }
            catch (Exception ex)
            {
                LogWarning($"Failed to load Civis world save (starting fresh continuous world): {ex.Message}");
                World = new CivisWorldState();
                _loadedFromDiskSave = false;
            }
        }

        public override void OnCityReady(bool loadedFromSave)
        {
            MapInfo = MapBoundsResolver.ReadLive();
            Playset = PlaysetDetector.Detect();
            TerrainWorldSize = new CsmTerrainWorldSize(MapInfo);

            // Configure dynamic bounds (8.192 km vanilla or 27.648 km Meridian) without mutating existing loaded layouts
            TerrainWorldSize.DynamicSize.ConfigureWorld(World, recenterPlayerHq: !_loadedFromDiskSave);

            AttachDomainSystems();

            List<PostLoadFinding> findings = TerrainWorldSize.DynamicSize.ValidateWorldBounds(World);
            if (PostLoadValidation.HasErrors(findings))
            {
                LogWarning($"PostLoadValidation reported {findings.Count} finding(s) on map {MapInfo.WidthMeters:0}x{MapInfo.DepthMeters:0}m.");
            }

            ApplySettingsToWorldPolities();
            RedrawBattlefield();
            PublishWarfareBus();

            Log($"{ModTitle} city ready (loadedFromSave={loadedFromSave}, map={MapInfo.WidthMeters:0}x{MapInfo.DepthMeters:0}m, grid={World.GridDimension}x{World.GridDimension}, Meridian={MapInfo.IsMeridianScale}, polities={World.Polities.Count}).");
        }

        public override void OnSave(string folder)
        {
            try
            {
                World.PruneTransientState();
                CivisWorldPersistence.SaveWorldAtomic(folder, World, CivisWorldPersistence.DefaultSaveFileName);
            }
            catch (Exception ex)
            {
                LogWarning($"Failed to save Civis world state: {ex.Message}");
            }
        }

        public override void OnSceneUnloading()
        {
            CivisCrossModPublisher.Clear();
            DisposeSceneResources();
        }

        public override void OnSettingsUI(SGModSettingsUI ui)
        {
            ui.AddHeader($"{ModTitle} v{ModBuildInfo.Version} — Visual Load Proof");
            ui.AddText($"Status: LOADED OK  |  Wsii.Civis.Core: v{CoreVersion} (netstandard2.1)");
            ui.AddText($"Live Map Bounds: {MapInfo.WidthMeters:0}m x {MapInfo.DepthMeters:0}m ({World.GridDimension}x{World.GridDimension} grid, Meridian={MapInfo.IsMeridianScale})");
            ui.AddText($"Active Roster Pack: {Roster.ActivePackName} [{Roster.ActivePackId}] — {Roster.Count} combined-arms classes");
            ui.AddText($"Active Polities: {World.Polities.Count}  |  Sites: {World.Sites.Count}  |  Units: {World.Units.Count}  |  Soft-Stacking: {Playset.SummaryLine}");

            ui.AddHeader("Simulation & Economy Integration");
            ui.AddToggle("Apply Monthly Military Upkeep to City Budget (Budget._.Charge)", Settings.EnableBudgetUpkeepCharge, v =>
            {
                Settings.EnableBudgetUpkeepCharge = v;
                SGModSettings.Save(this, Settings);
            });
            ui.AddToggle("Enable Rule-Symmetric AI Autonomy (LordAiPlanner)", Settings.EnableAiAutonomy, v =>
            {
                SetAiAutonomy(v);
            });
            ui.AddToggle("God Infinite Supply (Sandbox God Toggle)", Settings.GodInfiniteSupply, v =>
            {
                SetGodInfiniteSupply(v);
            });

            ui.AddHeader("Rendering & VFX Pool Guardrails");
            ui.AddSlider("Hard Active VFX Cap (Explosion/Smoke Pool)", 4f, 64f, Settings.MaxActiveVfxCap, v =>
            {
                Settings.MaxActiveVfxCap = Math.Clamp(Mathf.RoundToInt(v), 4, 64);
                if (_renderer != null)
                {
                    _renderer.MaxActiveVfx = Settings.MaxActiveVfxCap;
                }

                SGModSettings.Save(this, Settings);
            }, wholeNumbers: true);

            ui.AddSlider("Unit Mesh LOD Distance (Meters)", 1000f, 8000f, Settings.UnitLodDistanceMeters, v =>
            {
                Settings.UnitLodDistanceMeters = Mathf.Clamp(v, 1000f, 8000f);
                if (_renderer != null)
                {
                    _renderer.UnitLodDistanceMeters = Settings.UnitLodDistanceMeters;
                }

                SGModSettings.Save(this, Settings);
            }, wholeNumbers: true);
        }

        public void ToggleWindow()
        {
            _ui?.Toggle();
        }

        internal void OnFrameUpdate(float deltaTime)
        {
            if (_toggleWindowKey != null && _toggleWindowKey.Down)
            {
                ToggleWindow();
            }

            _renderer?.TickVfx(deltaTime);

            _overlayRefreshAccum += deltaTime;
            if (_overlayRefreshAccum >= 1.5f)
            {
                _overlayRefreshAccum = 0f;
                if (global::World._ != null && global::World._.cityRunning)
                {
                    RedrawBattlefield();
                }
            }
        }

        // ---- WorldBox God Toolbar & Diplomacy Actions (all admitted via CivisCommandEnvelope) ----

        public void GodSpawnNeutralPolity()
        {
            DynamicTerrainWorldSize size = TerrainWorldSize?.DynamicSize ?? DynamicTerrainWorldSize.Vanilla8Km();
            TileCoord tile = size.PickOuterRingTile(_neighborSeedCounter++);

            string[] neutralNames = new[]
            {
                "Freehold of Valen",
                "Ironclad Directorate",
                "Northern March Commonwealth",
                "Sovereign Port League",
                "Highland Confederation",
                "Eastgate Syndicate"
            };
            string name = neutralNames[Math.Abs(_neighborSeedCounter - 1) % neutralNames.Length];

            PolityFlags flags = PolityFlags.TradeEnabled;
            if (Settings.EnableAiAutonomy)
            {
                flags |= PolityFlags.AiEnabled;
            }

            if (Settings.GodInfiniteSupply)
            {
                flags |= PolityFlags.InfiniteSupply;
            }

            var cmd = CreateCommand("god.spawn_polity", CommandActorKind.God);
            cmd.Name = name;
            cmd.PolityType = PolityType.Lord;
            cmd.TileX = tile.X;
            cmd.TileY = tile.Y;
            cmd.AggressionBp = Math.Clamp(Settings.DefaultLordAggressionPercent * 100, 0, CivisConstants.BasisPointsMax);
            cmd.PolityFlags = flags;
            cmd.TreasuryMinor = 60000000L;

            CommandAdmissionResult res = World.AdmitAndApply(cmd);
            if (res.Status == CommandAdmissionStatus.Accepted)
            {
                uint spawnedId = World.NextPolityId - 1;
                if (World.Polities.TryGetValue(spawnedId, out PolityState? polity) &&
                    World.Sites.TryGetValue(polity.HqSiteId, out BaseSiteState? hq))
                {
                    hq.WorldPosition = World.GetTileGrid().TileToWorldCenter(hq.Tile, 0f);
                    SeedPhysicalGenesisStock(spawnedId, hq.SiteId);
                    EnsureRouteBetweenPlayerHqAndSite(hq.SiteId);
                }

                ModUiHelpers.PublishHeadline("Civis", $"Neutral Polity Emerged: {name}", "Relations start peaceful and cooperative by default.");
                RedrawBattlefield();
                PublishWarfareBus();
                _ui?.RefreshIfOpen();
            }
        }

        public void GodSpawnPlayerFob()
        {
            if (!World.Polities.TryGetValue(0, out PolityState? player))
            {
                return;
            }

            int dim = Math.Max(8, World.GridDimension);
            int cx = dim / 2;
            int cy = dim / 2;
            int offset = Math.Max(2, dim / 6);
            int slot = _fobCounter++;
            TileCoord[] fobOffsets = new[]
            {
                new TileCoord(Math.Min(dim - 2, cx + offset), cy),
                new TileCoord(Math.Max(1, cx - offset), cy),
                new TileCoord(cx, Math.Min(dim - 2, cy + offset)),
                new TileCoord(cx, Math.Max(1, cy - offset))
            };
            TileCoord tile = fobOffsets[slot % fobOffsets.Length];

            var cmd = CreateCommand("god.place_base_site", CommandActorKind.God);
            cmd.SourcePolityId = 0;
            cmd.SiteType = SiteType.FOB;
            cmd.Name = "FOB-" + (_fobCounter).ToString(CultureInfo.InvariantCulture);
            cmd.TileX = tile.X;
            cmd.TileY = tile.Y;

            CommandAdmissionResult res = World.AdmitAndApply(cmd);
            if (res.Status == CommandAdmissionStatus.Accepted)
            {
                uint siteId = World.NextSiteId - 1;
                if (World.Sites.TryGetValue(siteId, out BaseSiteState? fob))
                {
                    fob.WorldPosition = World.GetTileGrid().TileToWorldCenter(fob.Tile, 0f);
                    fob.SupplyLevelBp = 0;
                    EnsureRouteBetweenPlayerHqAndSite(fob.SiteId);
                }

                SGModAPI.Notify($"[Civis] Deployed physical {cmd.Name} with road supply corridor from Player HQ.", 4f);
                RedrawBattlefield();
                PublishWarfareBus();
                _ui?.RefreshIfOpen();
            }
        }

        public void GodSpawnRaiderCamp()
        {
            DynamicTerrainWorldSize size = TerrainWorldSize?.DynamicSize ?? DynamicTerrainWorldSize.Vanilla8Km();
            TileCoord tile = size.PickOuterRingTile(_neighborSeedCounter++ + 4);

            var cmd = CreateCommand("god.spawn_polity", CommandActorKind.God);
            cmd.Name = "Peripheral Raider Band " + _neighborSeedCounter;
            cmd.PolityType = PolityType.Raider;
            cmd.TileX = tile.X;
            cmd.TileY = tile.Y;
            cmd.AggressionBp = 7500;
            cmd.PolityFlags = Settings.EnableAiAutonomy ? PolityFlags.AiEnabled : PolityFlags.None;
            cmd.TreasuryMinor = 15000000L;

            CommandAdmissionResult res = World.AdmitAndApply(cmd);
            if (res.Status == CommandAdmissionStatus.Accepted)
            {
                uint spawnedId = World.NextPolityId - 1;
                if (World.Polities.TryGetValue(spawnedId, out PolityState? raider) &&
                    World.Sites.TryGetValue(raider.HqSiteId, out BaseSiteState? camp))
                {
                    camp.WorldPosition = World.GetTileGrid().TileToWorldCenter(camp.Tile, 0f);
                    SeedPhysicalGenesisStock(spawnedId, camp.SiteId);
                }

                ModUiHelpers.PublishHeadline("Civis", $"Raider Camp Sighted: {cmd.Name}", "Hostile raiders spotted in outer borderlands.");
                RedrawBattlefield();
                PublishWarfareBus();
                _ui?.RefreshIfOpen();
            }
        }

        public void GodWhisperOfWar(uint sourcePolityId, uint targetPolityId)
        {
            if (sourcePolityId == targetPolityId ||
                !World.Polities.ContainsKey(sourcePolityId) ||
                !World.Polities.ContainsKey(targetPolityId))
            {
                SGModAPI.Notify("[Civis] Select a valid neighboring polity before using Whisper of War.", 4f);
                return;
            }

            var cmd = CreateCommand("god.whisper_of_war", CommandActorKind.God);
            cmd.SourcePolityId = sourcePolityId;
            cmd.TargetPolityId = targetPolityId;
            cmd.CasusBelli = CasusBelli.GodIntervention;

            World.AdmitAndApply(cmd);
            ModUiHelpers.PublishHeadline("Civis", "Whisper of War Ignites Conflict", $"Polity #{sourcePolityId} and Polity #{targetPolityId} have entered ActiveConflict.");
            RedrawBattlefield();
            PublishWarfareBus();
            _ui?.RefreshIfOpen();
        }

        public void GodForcePeace(uint sourcePolityId, uint targetPolityId)
        {
            if (sourcePolityId == targetPolityId ||
                !World.Polities.ContainsKey(sourcePolityId) ||
                !World.Polities.ContainsKey(targetPolityId))
            {
                SGModAPI.Notify("[Civis] Select a valid neighboring polity before using Force Peace.", 4f);
                return;
            }

            var cmd = CreateCommand("god.force_peace", CommandActorKind.God);
            cmd.SourcePolityId = sourcePolityId;
            cmd.TargetPolityId = targetPolityId;

            World.AdmitAndApply(cmd);
            ModUiHelpers.PublishHeadline("Civis", "Peace Treaty Enforced", $"Hostilities ceased between Polity #{sourcePolityId} and Polity #{targetPolityId}.");
            RedrawBattlefield();
            PublishWarfareBus();
            _ui?.RefreshIfOpen();
        }

        public void GodTriggerRebellion()
        {
            uint candidateSiteId = 0;
            foreach (BaseSiteState site in World.Sites.Values)
            {
                if (site.Type != SiteType.MainHQ)
                {
                    candidateSiteId = site.SiteId;
                    break;
                }
            }

            if (candidateSiteId == 0)
            {
                SGModAPI.Notify("[Civis] Place a non-HQ site (such as an FOB) before triggering a rebellion.", 4f);
                return;
            }

            var cmd = CreateCommand("god.trigger_rebellion", CommandActorKind.God);
            cmd.SiteId = candidateSiteId;
            World.AdmitAndApply(cmd);

            ModUiHelpers.PublishHeadline("Civis", "Local Rebellion Erupted!", $"Site #{candidateSiteId} broke away as a local rebel faction.");
            RedrawBattlefield();
            PublishWarfareBus();
            _ui?.RefreshIfOpen();
        }

        public void SignTreaty(uint polityA, uint polityB, TreatyType treatyType)
        {
            if (polityA == polityB)
            {
                return;
            }

            var cmd = CreateCommand("diplomacy.propose_treaty", CommandActorKind.Player);
            cmd.SourcePolityId = polityA;
            cmd.TargetPolityId = polityB;
            cmd.TreatyType = treatyType;
            cmd.MutualDefense = treatyType == TreatyType.DefensivePact || treatyType == TreatyType.Alliance;
            cmd.CivilianTransit = treatyType == TreatyType.Trade || treatyType == TreatyType.OpenBorders;

            World.AdmitAndApply(cmd);
            SGModAPI.Notify($"[Civis] Signed {treatyType} treaty between #{polityA} and #{polityB}.", 4f);
            PublishWarfareBus();
            _ui?.RefreshIfOpen();
        }

        public void SpawnPlayerBattalion(string rosterId)
        {
            if (!Roster.TryGetUnit(rosterId, out RosterUnitEntry? entry) || entry == null)
            {
                SGModAPI.Notify($"[Civis] Unknown roster unit '{rosterId}'.", 4f);
                return;
            }

            if (!World.Polities.TryGetValue(0, out PolityState? player))
            {
                return;
            }

            TileCoord spawnTile = new TileCoord(World.GridDimension / 2, World.GridDimension / 2);
            if (World.Sites.TryGetValue(player.HqSiteId, out BaseSiteState? hq))
            {
                spawnTile = hq.Tile;
            }

            var cmd = CreateCommand("god.spawn_unit", CommandActorKind.Player);
            cmd.SourcePolityId = 0;
            cmd.SiteId = player.HqSiteId;
            cmd.UnitClass = entry.UnitClass;
            cmd.TileX = spawnTile.X;
            cmd.TileY = spawnTile.Y;
            cmd.Order = UnitOrder.Hold;

            CommandAdmissionResult res = World.AdmitAndApply(cmd);
            if (res.Status == CommandAdmissionStatus.Accepted)
            {
                uint unitId = World.NextUnitId - 1;
                if (World.Units.TryGetValue(unitId, out UnitGroupState? unit))
                {
                    unit.ArchetypeId = entry.Id;
                    unit.WorldPosition = World.GetTileGrid().TileToWorldCenter(unit.Tile, 0f);
                }

                UnitTacticalState tac = Tactical.GetOrCreate(unitId, entry.Id);
                tac.RosterId = entry.Id;
                RegisterUnitInDomainSystem(unitId, entry);

                SGModAPI.Notify($"[Civis] Deployed {entry.DisplayName} (Unit #{unitId}, WCON={tac.Wcon}, Authority={tac.Authority}).", 4f);
                RedrawBattlefield();
                PublishWarfareBus();
                _ui?.RefreshIfOpen();
            }
        }

        public void DispatchQuickSupplyConvoy()
        {
            if (!World.Polities.TryGetValue(0, out PolityState? player))
            {
                return;
            }

            uint destSiteId = 0;
            foreach (BaseSiteState site in World.Sites.Values)
            {
                if (site.OwnerPolityId == 0 && site.SiteId != player.HqSiteId)
                {
                    destSiteId = site.SiteId;
                    break;
                }
            }

            if (destSiteId == 0)
            {
                SGModAPI.Notify("[Civis] Spawn a Player FOB first to dispatch a physical supply convoy.", 4f);
                return;
            }

            EnsureRouteBetweenPlayerHqAndSite(destSiteId);

            try
            {
                SliceConvoyState convoy = ConvoyService.DispatchSupplyConvoy(World, 0, player.HqSiteId, destSiteId, "food", 10);
                SGModAPI.Notify($"[Civis] Supply Convoy #{convoy.ConvoyId} dispatched (Escrow {ModUiHelpers.FormatMinorCurrency(convoy.EscrowMinor)}).", 4f);
                RedrawBattlefield();
                PublishWarfareBus();
                _ui?.RefreshIfOpen();
            }
            catch (Exception ex)
            {
                SGModAPI.Notify($"[Civis] Supply convoy blocked: {ex.Message}", 4f);
            }
        }

        public void DispatchQuickTradeConvoy(uint sellerPolityId, uint buyerPolityId)
        {
            if (!World.Polities.TryGetValue(sellerPolityId, out PolityState? seller) ||
                !World.Polities.TryGetValue(buyerPolityId, out PolityState? buyer))
            {
                return;
            }

            EnsureRouteBetweenSites(seller.HqSiteId, buyer.HqSiteId);

            try
            {
                SliceConvoyState convoy = ConvoyService.DispatchTradeConvoy(
                    World,
                    sellerPolityId,
                    buyerPolityId,
                    seller.HqSiteId,
                    buyer.HqSiteId,
                    "food",
                    10);
                SGModAPI.Notify($"[Civis] Trade Convoy #{convoy.ConvoyId} dispatched from {seller.Name} to {buyer.Name}.", 4f);
                RedrawBattlefield();
                PublishWarfareBus();
                _ui?.RefreshIfOpen();
            }
            catch (Exception ex)
            {
                SGModAPI.Notify($"[Civis] Trade convoy requires an active Trade Pact & stock: {ex.Message}", 4f);
            }
        }

        public void SetAiAutonomy(bool enabled)
        {
            Settings.EnableAiAutonomy = enabled;
            SGModSettings.Save(this, Settings);
            ApplySettingsToWorldPolities();
            _ui?.RefreshIfOpen();
        }

        public void SetGodInfiniteSupply(bool enabled)
        {
            Settings.GodInfiniteSupply = enabled;
            SGModSettings.Save(this, Settings);
            ApplySettingsToWorldPolities();
            _ui?.RefreshIfOpen();
        }

        public void SetAggressionPercent(int pct)
        {
            Settings.DefaultLordAggressionPercent = Math.Clamp(pct, 0, 100);
            SGModSettings.Save(this, Settings);
            ApplySettingsToWorldPolities();
            _ui?.RefreshIfOpen();
        }

        public void SetGlobalWcon(WeaponControlOrder wcon)
        {
            Tactical.SetGlobalWcon(wcon);
            PublishWarfareBus();
            _ui?.RefreshIfOpen();
        }

        public void SetUnitWcon(uint unitId, WeaponControlOrder wcon)
        {
            Tactical.SetUnitWcon(unitId, wcon);
            PublishWarfareBus();
            _ui?.RefreshIfOpen();
        }

        public void SetUnitAuthority(uint unitId, DirectControlAuthority authority)
        {
            Tactical.SetUnitAuthority(unitId, authority);
            RedrawBattlefield();
            PublishWarfareBus();
            _ui?.RefreshIfOpen();
        }

        public void SetOverlayFlag(bool? borders = null, bool? supplyRoutes = null, bool? radarRings = null, bool? units = null)
        {
            if (borders.HasValue)
            {
                Overlays.ShowBorders = borders.Value;
                Settings.ShowBordersOverlay = borders.Value;
            }

            if (supplyRoutes.HasValue)
            {
                Overlays.ShowSupplyRoutes = supplyRoutes.Value;
                Settings.ShowSupplyRoutesOverlay = supplyRoutes.Value;
            }

            if (radarRings.HasValue)
            {
                Overlays.ShowRadarRings = radarRings.Value;
                Settings.ShowRadarRingsOverlay = radarRings.Value;
            }

            if (units.HasValue)
            {
                Overlays.ShowUnits = units.Value;
                Settings.ShowUnitsOverlay = units.Value;
            }

            SGModSettings.Save(this, Settings);
            RedrawBattlefield();
            _ui?.RefreshIfOpen();
        }

        // ---- SGModAPI Event Handlers ----

        private void OnDayPassed()
        {
            try
            {
                World.CurrentTick = checked(World.CurrentTick + CivisConstants.DiplomacyCadenceTicks);

                // 1. Emergent 4-signal diplomacy cadence (no wave timers)
                World.RunDiplomacyCadence(force: false);

                // 2. Road-coupled physical convoy advancement (high traffic congestion slows travel ticks)
                int convoySteps = LatestRoadCongestionPercent >= 70f ? 1 : (LatestRoadCongestionPercent >= 35f ? 2 : 3);
                for (int i = 0; i < convoySteps; i++)
                {
                    ConvoyService.AdvanceTick(World);
                }

                // 3. Domain combat ticks (Land / Naval / Air)
                if (World.Combat != null)
                {
                    CombatTickResult landRes = World.Combat.Tick(World.CurrentTick);
                    if ((landRes.DirectShots > 0 || landRes.ArtilleryShots > 0) && _renderer != null)
                    {
                        SpawnCombatFeedbackVfx();
                    }
                }

                World.Navy?.Tick(World.CurrentTick);
                World.Air?.Tick(World.CurrentTick);

                // 4. Rule-symmetric Lord AI Planner
                if (Settings.EnableAiAutonomy && Planner != null)
                {
                    Planner.Tick(World.CurrentTick);
                }

                RedrawBattlefield();
                PublishWarfareBus();
                _ui?.RefreshIfOpen();
            }
            catch (Exception ex)
            {
                LogWarning($"DayPassed tick warning: {ex.Message}");
            }
        }

        private void OnMonthStarted()
        {
            try
            {
                if (BudgetApply == null)
                {
                    BudgetApply = new CivisBudgetApplySystem(World.Ledger);
                }

                long standingPayrollMinor = 0L;
                foreach (UnitGroupState unit in World.Units.Values)
                {
                    if (unit.PolityId != 0)
                    {
                        continue;
                    }

                    UnitTacticalState tac = Tactical.GetOrCreate(unit.UnitId);
                    if (Roster.TryGetUnit(tac.RosterId, out RosterUnitEntry? entry) && entry != null)
                    {
                        standingPayrollMinor += entry.UpkeepMinor;
                    }
                    else
                    {
                        standingPayrollMinor += 20000L;
                    }
                }

                long siteUpkeepMinor = 0L;
                foreach (BaseSiteState site in World.Sites.Values)
                {
                    if (site.OwnerPolityId == 0 && site.Type != SiteType.MainHQ)
                    {
                        siteUpkeepMinor += 15000L;
                    }
                }

                long netDeltaMinor = BudgetApply.ApplyUpkeep(
                    ownerId: "polity:0",
                    baseUpkeepMinor: 0L,
                    standingPayrollMinor: standingPayrollMinor,
                    siteUpkeepMinor: siteUpkeepMinor,
                    tradeRevenueMinor: 0L,
                    serviceLevelBp: CivisConstants.BasisPointsMax,
                    tick: World.CurrentTick,
                    memo: "monthly_defense_upkeep");

                if (World.Polities.TryGetValue(0, out PolityState? player))
                {
                    player.TreasuryMinor = World.Ledger.Balance("polity:0", "cash");
                }

                // Soft-guarded charge into Citystate Metropolis's Budget._.Charge(double)
                if (Settings.EnableBudgetUpkeepCharge && netDeltaMinor < 0L && Budget._ != null)
                {
                    double upkeepDollars = (-netDeltaMinor) / 100.0;
                    if (upkeepDollars > 0.0 && !double.IsNaN(upkeepDollars) && !double.IsInfinity(upkeepDollars))
                    {
                        Budget._.Charge(upkeepDollars);
                    }
                }

                PublishWarfareBus();
            }
            catch (Exception ex)
            {
                LogWarning($"MonthStarted upkeep warning: {ex.Message}");
            }
        }

        /// <summary>
        /// ONLY Burst-safe window to read TrafficManager.allNodeCongestion for road-coupled convoys.
        /// </summary>
        private void OnTrafficUpdated()
        {
            _trafficFrameCounter++;
            if ((_trafficFrameCounter % TrafficSampleFrameStride) != 0)
            {
                return;
            }

            try
            {
                float[]? congestion = TrafficManager.allNodeCongestion;
                if (congestion == null || congestion.Length == 0)
                {
                    LatestRoadCongestionPercent = 0f;
                    return;
                }

                int len = congestion.Length;
                int stride = len > 4096 ? (len / 2048) : 1;
                float sum = 0f;
                int sampled = 0;

                for (int i = 0; i < len; i += stride)
                {
                    float c = congestion[i];
                    if (float.IsNaN(c) || float.IsInfinity(c) || c <= 0f)
                    {
                        continue;
                    }

                    float pct = c <= 1.0f ? c * 100f : Math.Min(100f, c);
                    sum += pct;
                    sampled++;
                }

                LatestRoadCongestionPercent = sampled > 0 ? (sum / sampled) : 0f;
            }
            catch
            {
                // Never throw inside TrafficUpdated.
            }
        }

        private void OnRoadNetworkChanged()
        {
            try
            {
                // Refresh route travel times proportionally to live map scale without mutating roads
                foreach (RouteEdge edge in World.Routes.Edges.Values)
                {
                    if (World.Sites.TryGetValue(edge.FromSiteId, out BaseSiteState? a) &&
                        World.Sites.TryGetValue(edge.ToSiteId, out BaseSiteState? b))
                    {
                        int dist = Math.Max(1, TileGrid.ChebyshevDistance(a.Tile, b.Tile));
                        edge.TravelTicks = Math.Max(1, dist);
                    }
                }
            }
            catch
            {
                // Soft-guarded route refresh.
            }
        }

        // ---- Internal Helpers ----

        private void LoadRosterCatalog()
        {
            string? defaultPackPath = !string.IsNullOrEmpty(Folder)
                ? Path.Combine(Folder, "data", "packs", "modern-default", "roster.json")
                : null;
            string? userPacksDir = !string.IsNullOrEmpty(Folder)
                ? Path.Combine(Folder, "packs")
                : null;

            Roster = ModernRosterCatalog.LoadWithOverrides(defaultPackPath, userPacksDir);
            for (int i = 0; i < Roster.LoadWarnings.Count; i++)
            {
                LogWarning("[Roster] " + Roster.LoadWarnings[i]);
            }
        }

        private void AttachDomainSystems()
        {
            var heightField = new CsmTerrainHeightField();
            var urbanCover = new CsmUrbanCoverSampler();
            var flightAvoidance = new CsmTerrainFlightAvoidance(heightField);
            var waterDepth = new CsmNavalWaterDepth(heightField);
            var shoreline = new CsmShorelineSampler(heightField);

            World.AttachCombat(heightField, urbanCover, World.Inventory);

            int navDim = Math.Clamp(World.GridDimension, 16, 64);
            var navGrid = new WaterNavGrid(navDim, navDim, waterDepth, shoreline);
            World.AttachNavy(navGrid, World.Inventory);

            AirCombatSystem air = World.AttachAir(flightAvoidance);
            air.RegisterVendorApi(AirDefenseSink);

            Planner = new LordAiPlannerSystem(World);
            BudgetApply = new CivisBudgetApplySystem(World.Ledger);
        }

        private void RegisterUnitInDomainSystem(uint unitId, RosterUnitEntry entry)
        {
            try
            {
                if (entry.Domain == Domain.Land && World.Combat != null)
                {
                    World.Combat.EnsureUnit(unitId);
                    World.Combat.SampleCover(unitId);
                }
                else if (entry.Domain == Domain.Sea && World.Navy != null)
                {
                    World.Navy.EnsureUnit(unitId);
                }
                else if (entry.Domain == Domain.Air && World.Air != null)
                {
                    World.Air.EnsureSortie(unitId, UnitOrder.CAP);
                }
            }
            catch
            {
                // Keep unit spawning resilient if naval/air basing preconditions are not met yet.
            }
        }

        private void SeedPhysicalGenesisStock(uint polityId, uint hqSiteId)
        {
            if (World.Inventory == null)
            {
                return;
            }

            string ownerKey = "polity:" + polityId;
            string siteKey = "site:" + hqSiteId;
            World.Inventory.Add(ownerKey, siteKey, siteKey, "food", 80, 1200, World.CurrentTick);
            World.Inventory.Add(ownerKey, siteKey, siteKey, "small_arms_ammo", 60, 2500, World.CurrentTick);
            World.Ledger.Post(ownerKey, "inventory", "opening_equity", (80L * 1200L) + (60L * 2500L), "genesis_stock", World.CurrentTick);

            if (World.Sites.TryGetValue(hqSiteId, out BaseSiteState? site))
            {
                site.SupplyLevelBp = World.Inventory.ComputeSiteSupplyLevelBp(hqSiteId);
            }
        }

        private void EnsureRouteBetweenPlayerHqAndSite(uint targetSiteId)
        {
            if (World.Polities.TryGetValue(0, out PolityState? player))
            {
                EnsureRouteBetweenSites(player.HqSiteId, targetSiteId);
            }
        }

        private void EnsureRouteBetweenSites(uint fromSiteId, uint toSiteId)
        {
            if (fromSiteId == toSiteId)
            {
                return;
            }

            string edgeId = $"road_{Math.Min(fromSiteId, toSiteId)}_{Math.Max(fromSiteId, toSiteId)}";
            if (World.Routes.Edges.ContainsKey(edgeId))
            {
                return;
            }

            int ticks = 2;
            if (World.Sites.TryGetValue(fromSiteId, out BaseSiteState? a) &&
                World.Sites.TryGetValue(toSiteId, out BaseSiteState? b))
            {
                ticks = Math.Max(1, TileGrid.ChebyshevDistance(a.Tile, b.Tile));
            }

            World.Routes.AddEdge(edgeId, fromSiteId, toSiteId, ticks, isWaterRoute: false);
        }

        private void ApplySettingsToWorldPolities()
        {
            int aggrBp = Math.Clamp(Settings.DefaultLordAggressionPercent * 100, 0, CivisConstants.BasisPointsMax);
            foreach (PolityState p in World.Polities.Values)
            {
                if (Settings.GodInfiniteSupply)
                {
                    p.Flags |= PolityFlags.InfiniteSupply;
                }
                else
                {
                    p.Flags &= ~PolityFlags.InfiniteSupply;
                }

                if (p.Type != PolityType.Player)
                {
                    if (Settings.EnableAiAutonomy)
                    {
                        p.Flags |= PolityFlags.AiEnabled;
                    }
                    else
                    {
                        p.Flags &= ~PolityFlags.AiEnabled;
                    }

                    p.AggressionBp = aggrBp;
                }
            }
        }

        private void SpawnCombatFeedbackVfx()
        {
            if (_renderer == null)
            {
                return;
            }

            TileGrid grid = World.GetTileGrid();
            foreach (UnitGroupState u in World.Units.Values)
            {
                Vec3 c = grid.TileToWorldCenter(u.Tile, 0f);
                float y = CsmTerrainHeightField.SampleGroundHeightMeters(c.X, c.Z);
                _renderer.TrySpawnVfx(new Vector3(c.X, y + 6f, c.Z), isSmoke: false, durationSeconds: 1.2f, baseScale: 10f);
                break;
            }
        }

        private CivisCommandEnvelope CreateCommand(string type, CommandActorKind actorKind)
        {
            _commandSeq++;
            return new CivisCommandEnvelope
            {
                CityId = World.CityId,
                CommandId = $"csm_civis_{World.CurrentTick}_{_commandSeq}",
                ActorKind = actorKind,
                ActorId = actorKind == CommandActorKind.God ? "god_toolbar" : "mayor_0",
                ExpectedRevision = World.Commands.Revision,
                RequestedTick = World.CurrentTick,
                Type = type
            };
        }

        private void SyncOverlaysFromSettings()
        {
            Overlays.ShowBorders = Settings.ShowBordersOverlay;
            Overlays.ShowSupplyRoutes = Settings.ShowSupplyRoutesOverlay;
            Overlays.ShowRadarRings = Settings.ShowRadarRingsOverlay;
            Overlays.ShowUnits = Settings.ShowUnitsOverlay;
        }

        private void RedrawBattlefield()
        {
            _renderer?.Redraw(World, Roster, Tactical, Overlays);
        }

        private void PublishWarfareBus()
        {
            CivisCrossModPublisher.BuildAndPublish(
                World,
                Roster,
                Tactical,
                LatestRoadCongestionPercent,
                ModBuildInfo.Version,
                CoreVersion);
        }

        private void DisposeSceneResources()
        {
            _ui?.Dispose();
            _ui = null;

            _renderer?.Dispose();
            _renderer = null;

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

    internal sealed class CivisSceneRunner : MonoBehaviour
    {
        private CivisMetropolisMod? _mod;

        public void Bind(CivisMetropolisMod mod)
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
                _mod.OnFrameUpdate(Time.unscaledDeltaTime);
            }
            catch
            {
                // Keep Unity frame loop safe.
            }
        }
    }
}
