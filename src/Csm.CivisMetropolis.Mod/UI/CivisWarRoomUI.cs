using System;
using System.Collections.Generic;
using System.Globalization;
using Csm.CivisMetropolis.Mod.Data;
using Csm.Optimality.Shared;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Wsii.Civis.Core;

namespace Csm.CivisMetropolis.Mod.UI
{
    /// <summary>
    /// Native SGModUIResources 4-tab War Room window for CSM: Civis Metropolis (F11):
    ///   1. WorldBox God Toolbar (Spawn Neutral Polity/HQ, Spawn FOB, Spawn Raider Camp,
    ///      Whisper of War, Force Peace, Trigger Rebellion, AI Autonomy, Aggression Slider, God Infinite Supply)
    ///   2. Diplomacy &amp; Treaties (8-state FSM, bilateral friction/standing, Trade/NAP/Defense pacts, Ceasefires)
    ///   3. Combined Arms &amp; WCON (Cold War->Modern roster spawn, WCON Free/Tight/Hold, 4-tier Authority + Anti-X4, ConvoyService)
    ///   4. Overlay Toggles (Borders, Supply Routes, Radar/AA Rings, Units &amp; VFX telemetry)
    /// </summary>
    internal sealed class CivisWarRoomUI : IDisposable
    {
        private enum Tab
        {
            GodToolbar = 0,
            Diplomacy = 1,
            CombinedArms = 2,
            Overlays = 3
        }

        private const float WindowWidth = 1820f;
        private const float WindowHeight = 1240f;
        private const float Padding = 28f;

        private readonly CivisMetropolisMod _mod;
        private RectTransform? _windowRect;
        private RectTransform? _windowContent;
        private RectTransform? _bodyHost;
        private Button[]? _tabButtons;
        private Tab _activeTab = Tab.GodToolbar;
        private uint _selectedTargetPolityId;

        public bool IsOpen => _windowRect != null && _windowRect.gameObject.activeSelf;

        public CivisWarRoomUI(CivisMetropolisMod mod)
        {
            _mod = mod;
        }

        public void Toggle()
        {
            if (IsOpen)
            {
                Close();
            }
            else
            {
                Open();
            }
        }

        public void Open()
        {
            if (SGModUIResources._ == null)
            {
                return;
            }

            if (_windowRect == null)
            {
                BuildShell();
            }

            if (_windowRect != null)
            {
                _windowRect.gameObject.SetActive(true);
                RebuildActiveTab();
            }
        }

        public void Close()
        {
            if (_windowRect != null)
            {
                SGModUIResources.CloseWindow(_windowRect.gameObject, null);
                _windowRect = null;
                _windowContent = null;
                _bodyHost = null;
                _tabButtons = null;
            }
        }

        public void RefreshIfOpen()
        {
            if (IsOpen)
            {
                RebuildActiveTab();
            }
        }

        public void Dispose()
        {
            Close();
        }

        private void BuildShell()
        {
            SGModUIResources kit = SGModUIResources._;
            _windowRect = kit.CreateWindow(
                $"{CivisMetropolisMod.ModTitle}  v{ModBuildInfo.Version}",
                WindowWidth,
                WindowHeight,
                out _windowContent,
                OnWindowClosed);

            float contentW = WindowWidth - (Padding * 2f);
            float tabW = (contentW - 36f) / 4f;
            float tabY = 18f;

            string[] tabLabels = new[]
            {
                "WorldBox God Toolbar",
                "Diplomacy & Treaties",
                "Combined Arms & WCON",
                "Overlay Toggles"
            };

            _tabButtons = new Button[4];
            for (int i = 0; i < 4; i++)
            {
                int idx = i;
                _tabButtons[i] = kit.CreateButton(
                    _windowContent,
                    tabLabels[i],
                    Padding + (i * (tabW + 12f)),
                    tabY,
                    tabW,
                    64f,
                    () => SelectTab((Tab)idx),
                    26f);
            }

            _bodyHost = SGModUIResources.CreateContainer(
                _windowContent,
                "CivisWarRoomBody",
                Padding,
                tabY + 80f,
                contentW,
                WindowHeight - 200f);

            UpdateTabColors();
        }

        private void OnWindowClosed()
        {
            _windowRect = null;
            _windowContent = null;
            _bodyHost = null;
            _tabButtons = null;
        }

        private void SelectTab(Tab tab)
        {
            _activeTab = tab;
            UpdateTabColors();
            RebuildActiveTab();
        }

        private void UpdateTabColors()
        {
            if (_tabButtons == null || SGModUIResources._ == null)
            {
                return;
            }

            for (int i = 0; i < _tabButtons.Length; i++)
            {
                if (_tabButtons[i] != null)
                {
                    SGModUIResources._.SetButtonColors(_tabButtons[i], i == (int)_activeTab);
                }
            }
        }

        private void RebuildActiveTab()
        {
            if (_bodyHost == null || SGModUIResources._ == null)
            {
                return;
            }

            for (int i = _bodyHost.childCount - 1; i >= 0; i--)
            {
                UnityEngine.Object.Destroy(_bodyHost.GetChild(i).gameObject);
            }

            EnsureValidSelectedTargetPolity();

            switch (_activeTab)
            {
                case Tab.GodToolbar:
                    BuildGodToolbarTab(_bodyHost);
                    break;
                case Tab.Diplomacy:
                    BuildDiplomacyTab(_bodyHost);
                    break;
                case Tab.CombinedArms:
                    BuildCombinedArmsTab(_bodyHost);
                    break;
                case Tab.Overlays:
                    BuildOverlaysTab(_bodyHost);
                    break;
            }
        }

        private void EnsureValidSelectedTargetPolity()
        {
            if (_selectedTargetPolityId != 0 && _mod.World.Polities.ContainsKey(_selectedTargetPolityId))
            {
                return;
            }

            _selectedTargetPolityId = 0;
            foreach (PolityState p in _mod.World.Polities.Values)
            {
                if (p.PolityId != 0)
                {
                    _selectedTargetPolityId = p.PolityId;
                    return;
                }
            }
        }

        private void BuildGodToolbarTab(RectTransform host)
        {
            SGModUIResources kit = SGModUIResources._;
            float w = host.rect.width > 10f ? host.rect.width : (WindowWidth - (Padding * 2f));
            float h = host.rect.height > 10f ? host.rect.height : (WindowHeight - 200f);

            kit.CreatePanel(host, 0f, 0f, w, 128f, false);
            string mapTag = _mod.MapInfo.IsMeridianScale ? "Meridian Scale" : "Vanilla Scale";
            kit.CreateLabel(
                host,
                $"Living World (Zero Wave Timers — Neutral Lords By Default)  |  Tick: {_mod.World.CurrentTick}  |  Polities: {_mod.World.Polities.Count}  |  Sites: {_mod.World.Sites.Count}  |  Units: {_mod.World.Units.Count}",
                22f, 14f, w - 44f, 44f, 26f, TextAlignmentOptions.Left, false);
            kit.CreateLabel(
                host,
                $"Map Bounds: {_mod.MapInfo.WidthMeters:0}m x {_mod.MapInfo.DepthMeters:0}m ({_mod.World.GridDimension}x{_mod.World.GridDimension} grid, {mapTag})  |  Roster Pack: {_mod.Roster.ActivePackName} ({_mod.Roster.Count} classes)",
                22f, 66f, w - 44f, 42f, 23f, TextAlignmentOptions.Left, false);

            // WorldBox God Spawn Row
            float y = 144f;
            float btnW = (w - 36f) / 3f;
            kit.CreateButton(host, "Spawn Neutral Polity / HQ", 0f, y, btnW, 64f, () => _mod.GodSpawnNeutralPolity(), 25f);
            kit.CreateButton(host, "Spawn Player FOB (+Route)", btnW + 18f, y, btnW, 64f, () => _mod.GodSpawnPlayerFob(), 25f);
            kit.CreateButton(host, "Spawn Raider Camp", (btnW + 18f) * 2f, y, btnW, 64f, () => _mod.GodSpawnRaiderCamp(), 25f);

            // God Diplomacy & Rebellion Row
            y += 78f;
            string targetLabel = _selectedTargetPolityId != 0 && _mod.World.Polities.TryGetValue(_selectedTargetPolityId, out PolityState? tp)
                ? tp.Name
                : "(Spawn a Neighbor Polity First)";
            kit.CreateButton(host, $"Whisper of War -> {targetLabel}", 0f, y, btnW, 64f, () => _mod.GodWhisperOfWar(0, _selectedTargetPolityId), 23f);
            kit.CreateButton(host, $"Force Peace <-> {targetLabel}", btnW + 18f, y, btnW, 64f, () => _mod.GodForcePeace(0, _selectedTargetPolityId), 23f);
            kit.CreateButton(host, "Trigger Rebellion (Non-HQ Site)", (btnW + 18f) * 2f, y, btnW, 64f, () => _mod.GodTriggerRebellion(), 23f);

            // WorldBox Autonomy / Aggression / God Infinite Supply Panel
            y += 82f;
            kit.CreatePanel(host, 0f, y, w, 178f, false);
            kit.CreateToggle(host, "AI Autonomy Enabled (Rule-Symmetric LordAiPlanner)", _mod.Settings.EnableAiAutonomy, 22f, y + 16f, 760f, v => _mod.SetAiAutonomy(v));
            kit.CreateToggle(host, "God Infinite Supply (God-Only Sandbox Toggle)", _mod.Settings.GodInfiniteSupply, 820f, y + 16f, 760f, v => _mod.SetGodInfiniteSupply(v));

            kit.CreateLabel(host, $"Lord Aggression Slider: {_mod.Settings.DefaultLordAggressionPercent}% (Neutral default = 25%)", 22f, y + 74f, 680f, 40f, 24f, TextAlignmentOptions.Left, false);
            kit.CreateSlider(host, 0f, 100f, _mod.Settings.DefaultLordAggressionPercent, 22f, y + 118f, w - 44f, v => _mod.SetAggressionPercent(Mathf.RoundToInt(v)), wholeNumbers: true);

            // Active Polities Roster Selector
            y += 196f;
            kit.CreateLabel(host, "Active On-Map Polities (Click to select target for Whisper of War / Force Peace):", 0f, y, w, 38f, 24f, TextAlignmentOptions.Left, false);
            kit.CreateScrollList(host, 0f, y + 44f, w, h - (y + 52f), out RectTransform listContent, 10f);

            foreach (PolityState p in _mod.World.Polities.Values)
            {
                RectTransform row = SGModUIResources.AddRow(listContent, 78f);
                kit.CreatePanel(row, 0f, 0f, w - 36f, 74f, false);

                bool selected = p.PolityId == _selectedTargetPolityId;
                string flagsText = ((p.Flags & PolityFlags.AiEnabled) != 0 ? "AI" : "Manual") +
                    ((p.Flags & PolityFlags.InfiniteSupply) != 0 ? " | GOD-INF" : string.Empty);
                kit.CreateLabel(
                    row,
                    $"#{p.PolityId} {p.Name} [{p.Type}]  |  Tiles: {p.OwnedTiles.Count}  |  Treasury: {ModUiHelpers.FormatMinorCurrency(p.TreasuryMinor)}  |  Aggression: {p.AggressionBp / 100}%  |  {flagsText}",
                    18f, 16f, w - 280f, 44f, 23f, TextAlignmentOptions.Left, false);

                if (p.PolityId != 0)
                {
                    uint capturedId = p.PolityId;
                    Button btn = kit.CreateButton(row, selected ? "Targeted" : "Select", w - 230f, 12f, 175f, 50f, () =>
                    {
                        _selectedTargetPolityId = capturedId;
                        RebuildActiveTab();
                    }, 22f);
                    kit.SetButtonColors(btn, selected);
                }
            }
        }

        private void BuildDiplomacyTab(RectTransform host)
        {
            SGModUIResources kit = SGModUIResources._;
            float w = host.rect.width > 10f ? host.rect.width : (WindowWidth - (Padding * 2f));
            float h = host.rect.height > 10f ? host.rect.height : (WindowHeight - 200f);

            kit.CreateLabel(
                host,
                "8-State Emergent Diplomacy FSM (Cooperative -> Strained -> Sanctioned -> Escalating -> ActiveConflict -> Deescalating -> ColdWar -> Alliance)",
                0f, 6f, w, 44f, 23f, TextAlignmentOptions.Left, false);

            kit.CreateScrollList(host, 0f, 58f, w, h - 66f, out RectTransform listContent, 12f);

            if (_mod.World.Relations.Count == 0)
            {
                RectTransform emptyRow = SGModUIResources.AddRow(listContent, 90f);
                kit.CreateLabel(emptyRow, "No neighboring polities yet. Use 'Spawn Neutral Polity / HQ' in the WorldBox God Toolbar to seed peaceful neighbors.", 16f, 20f, w - 60f, 50f, 25f, TextAlignmentOptions.Left, true);
                return;
            }

            foreach (DiplomaticRelationState rel in _mod.World.Relations.Values)
            {
                string nameA = _mod.World.Polities.TryGetValue(rel.Pair.Lo, out PolityState? pa) ? pa.Name : ("Polity " + rel.Pair.Lo);
                string nameB = _mod.World.Polities.TryGetValue(rel.Pair.Hi, out PolityState? pb) ? pb.Name : ("Polity " + rel.Pair.Hi);

                RectTransform row = SGModUIResources.AddRow(listContent, 142f);
                kit.CreatePanel(row, 0f, 0f, w - 36f, 136f, false);

                string activeTreaties = FormatActiveTreaties(rel);
                kit.CreateLabel(
                    row,
                    $"{nameA}  <->  {nameB}   |   State: {rel.State}   |   Standing: {rel.Standing}   |   Border Tension: {rel.BorderTensionMilli}/1000   |   Warscore: {rel.WarscoreBp / 100}%",
                    18f, 10f, w - 72f, 40f, 24f, TextAlignmentOptions.Left, false);
                kit.CreateLabel(
                    row,
                    $"Treaties: {activeTreaties}   |   Casus Belli: {rel.ActiveCasusBelli}",
                    18f, 48f, w - 72f, 34f, 21f, TextAlignmentOptions.Left, false);

                uint lo = rel.Pair.Lo;
                uint hi = rel.Pair.Hi;
                float bx = 18f;
                kit.CreateButton(row, "Trade Pact", bx, 84f, 220f, 44f, () => _mod.SignTreaty(lo, hi, TreatyType.Trade), 21f);
                bx += 232f;
                kit.CreateButton(row, "Non-Aggression", bx, 84f, 250f, 44f, () => _mod.SignTreaty(lo, hi, TreatyType.NonAggression), 21f);
                bx += 262f;
                kit.CreateButton(row, "Defense Pact", bx, 84f, 240f, 44f, () => _mod.SignTreaty(lo, hi, TreatyType.DefensivePact), 21f);
                bx += 252f;
                kit.CreateButton(row, "Ceasefire / Peace", bx, 84f, 260f, 44f, () => _mod.GodForcePeace(lo, hi), 21f);
                bx += 272f;
                kit.CreateButton(row, "Send Trade Convoy", bx, 84f, 270f, 44f, () => _mod.DispatchQuickTradeConvoy(lo, hi), 21f);
            }
        }

        private void BuildCombinedArmsTab(RectTransform host)
        {
            SGModUIResources kit = SGModUIResources._;
            float w = host.rect.width > 10f ? host.rect.width : (WindowWidth - (Padding * 2f));
            float h = host.rect.height > 10f ? host.rect.height : (WindowHeight - 200f);

            // Global WCON & Anti-X4 Guarantee Header
            kit.CreatePanel(host, 0f, 0f, w, 134f, false);
            string directText = _mod.Tactical.ActiveDirectUnitId.HasValue
                ? $"Direct Control: Unit #{_mod.Tactical.ActiveDirectUnitId.Value}  (Anti-X4 Active: {_mod.Tactical.CountAutonomousSiblings(_mod.Tactical.ActiveDirectUnitId)} sibling formations autonomous)"
                : $"Direct Control: None  (All {_mod.Tactical.CountAutonomousSiblings()} formations executing AiDoctrine / PlayerRts)";
            kit.CreateLabel(host, $"Global WCON: {_mod.Tactical.GlobalDefaultWcon}   |   {directText}", 20f, 12f, w - 40f, 40f, 24f, TextAlignmentOptions.Left, false);

            Button wFree = kit.CreateButton(host, "WCON: FREE", 20f, 64f, 240f, 52f, () => _mod.SetGlobalWcon(WeaponControlOrder.Free), 22f);
            Button wTight = kit.CreateButton(host, "WCON: TIGHT", 276f, 64f, 240f, 52f, () => _mod.SetGlobalWcon(WeaponControlOrder.Tight), 22f);
            Button wHold = kit.CreateButton(host, "WCON: HOLD", 532f, 64f, 240f, 52f, () => _mod.SetGlobalWcon(WeaponControlOrder.Hold), 22f);
            kit.SetButtonColors(wFree, _mod.Tactical.GlobalDefaultWcon == WeaponControlOrder.Free);
            kit.SetButtonColors(wTight, _mod.Tactical.GlobalDefaultWcon == WeaponControlOrder.Tight);
            kit.SetButtonColors(wHold, _mod.Tactical.GlobalDefaultWcon == WeaponControlOrder.Hold);

            kit.CreateButton(host, "Dispatch Supply Convoy (HQ -> FOB)", 810f, 64f, 470f, 52f, () => _mod.DispatchQuickSupplyConvoy(), 22f);
            kit.CreateLabel(
                host,
                $"Convoys: {_mod.World.Convoys.Count}  |  Road Congestion: {_mod.LatestRoadCongestionPercent:0.0}%",
                1300f, 70f, w - 1320f, 40f, 22f, TextAlignmentOptions.Left, false);

            // Spawn Combined-Arms Battalions from Cold War -> Today's Modern Roster
            float y = 148f;
            kit.CreateLabel(host, $"Spawn Combined-Arms Battalion ({_mod.Roster.ActivePackName}):", 0f, y, w, 36f, 23f, TextAlignmentOptions.Left, false);
            y += 40f;

            string[] quickIds = new[]
            {
                "mbt_abrams_m1a2",
                "ifv_bradley_m2a4",
                "spg_pzh2000",
                "sam_patriot_pac3",
                "drone_loitering_strike",
                "air_interceptor_f16v",
                "nav_patrol_craft"
            };
            float qBtnW = (w - ((quickIds.Length - 1) * 10f)) / quickIds.Length;
            for (int i = 0; i < quickIds.Length; i++)
            {
                string rosterId = quickIds[i];
                string label = _mod.Roster.TryGetUnit(rosterId, out RosterUnitEntry? entry) && entry != null
                    ? $"+ {entry.Category}\n{ShortLabel(entry.DisplayName)}"
                    : "+ " + rosterId;
                kit.CreateButton(host, label, i * (qBtnW + 10f), y, qBtnW, 74f, () => _mod.SpawnPlayerBattalion(rosterId), 19f);
            }

            // Active Battalions List with per-unit WCON and 4-tier Authority selector
            y += 88f;
            kit.CreateScrollList(host, 0f, y, w, h - y - 8f, out RectTransform listContent, 10f);

            if (_mod.World.Units.Count == 0)
            {
                RectTransform emptyRow = SGModUIResources.AddRow(listContent, 84f);
                kit.CreateLabel(emptyRow, "No battalions deployed yet. Spawn an MBT, IFV, SPG, SAM, Drone, Interceptor, or Patrol Craft above.", 16f, 18f, w - 60f, 48f, 24f, TextAlignmentOptions.Left, true);
                return;
            }

            foreach (UnitGroupState unit in _mod.World.Units.Values)
            {
                UnitTacticalState tac = _mod.Tactical.GetOrCreate(unit.UnitId);
                string unitName = _mod.Roster.TryGetUnit(tac.RosterId, out RosterUnitEntry? entry) && entry != null
                    ? entry.DisplayName
                    : unit.Class.ToString();

                RectTransform row = SGModUIResources.AddRow(listContent, 114f);
                kit.CreatePanel(row, 0f, 0f, w - 36f, 108f, false);

                kit.CreateLabel(
                    row,
                    $"Unit #{unit.UnitId} [P{unit.PolityId}] {unitName} ({unit.Domain})  |  HP:{unit.HealthBp / 100}%  Ammo:{unit.AmmoBp / 100}%  Sup:{unit.SupplyBp / 100}%  Order:{unit.Order}",
                    18f, 10f, w - 64f, 38f, 22f, TextAlignmentOptions.Left, false);

                uint capturedUnitId = unit.UnitId;
                Button bAi = kit.CreateButton(row, "AiDoctrine", 18f, 54f, 190f, 44f, () => _mod.SetUnitAuthority(capturedUnitId, DirectControlAuthority.AiDoctrine), 20f);
                Button bRts = kit.CreateButton(row, "PlayerRts", 218f, 54f, 190f, 44f, () => _mod.SetUnitAuthority(capturedUnitId, DirectControlAuthority.PlayerRts), 20f);
                Button bDir = kit.CreateButton(row, "PlayerDirect", 418f, 54f, 210f, 44f, () => _mod.SetUnitAuthority(capturedUnitId, DirectControlAuthority.PlayerDirect), 20f);
                kit.SetButtonColors(bAi, tac.Authority == DirectControlAuthority.AiDoctrine);
                kit.SetButtonColors(bRts, tac.Authority == DirectControlAuthority.PlayerRts);
                kit.SetButtonColors(bDir, tac.Authority == DirectControlAuthority.PlayerDirect);

                Button uFree = kit.CreateButton(row, "Free", 664f, 54f, 130f, 44f, () => _mod.SetUnitWcon(capturedUnitId, WeaponControlOrder.Free), 20f);
                Button uTight = kit.CreateButton(row, "Tight", 804f, 54f, 130f, 44f, () => _mod.SetUnitWcon(capturedUnitId, WeaponControlOrder.Tight), 20f);
                Button uHold = kit.CreateButton(row, "Hold", 944f, 54f, 130f, 44f, () => _mod.SetUnitWcon(capturedUnitId, WeaponControlOrder.Hold), 20f);
                kit.SetButtonColors(uFree, tac.Wcon == WeaponControlOrder.Free);
                kit.SetButtonColors(uTight, tac.Wcon == WeaponControlOrder.Tight);
                kit.SetButtonColors(uHold, tac.Wcon == WeaponControlOrder.Hold);
            }
        }

        private void BuildOverlaysTab(RectTransform host)
        {
            SGModUIResources kit = SGModUIResources._;
            float w = host.rect.width > 10f ? host.rect.width : (WindowWidth - (Padding * 2f));

            kit.CreatePanel(host, 0f, 0f, w, 300f, false);
            kit.CreateLabel(host, "Tactical SGModDraw Overlay Toggles (Single-Draw-Call GPU Line Renderer)", 24f, 18f, w - 48f, 42f, 26f, TextAlignmentOptions.Left, false);

            kit.CreateToggle(host, "Polity Territory Borders & HQ/FOB Markers", _mod.Overlays.ShowBorders, 24f, 76f, 760f, v => _mod.SetOverlayFlag(borders: v));
            kit.CreateToggle(host, "Road-Coupled Supply & Trade Convoy Routes", _mod.Overlays.ShowSupplyRoutes, 24f, 130f, 760f, v => _mod.SetOverlayFlag(supplyRoutes: v));
            kit.CreateToggle(host, "Radar & Layered SAM / AA Coverage Rings", _mod.Overlays.ShowRadarRings, 24f, 184f, 760f, v => _mod.SetOverlayFlag(radarRings: v));
            kit.CreateToggle(host, "Pooled HDRP Units, Engagement Arcs & VFX", _mod.Overlays.ShowUnits, 24f, 238f, 760f, v => _mod.SetOverlayFlag(units: v));

            kit.CreatePanel(host, 0f, 322f, w, 340f, false);
            kit.CreateLabel(host, "Runtime Performance Guardrails & Core Telemetry", 24f, 340f, w - 48f, 42f, 26f, TextAlignmentOptions.Left, false);
            kit.CreateLabel(
                host,
                $"Wsii.Civis.Core Version: {_mod.CoreVersion}   |   Checksum: {_mod.World.ComputeStateChecksum()}\n" +
                $"Map Bounds: {_mod.MapInfo.WidthMeters:0}m x {_mod.MapInfo.DepthMeters:0}m ({_mod.MapInfo.TerrainsPerRow}x{_mod.MapInfo.TerrainsPerRow} terrain tiles, Meridian={_mod.MapInfo.IsMeridianScale})\n" +
                $"HDRP Unit Pool: {_mod.ActiveUnitMeshes} active / {_mod.CulledUnitMeshes} LOD-culled   |   VFX Pool: {_mod.ActiveVfxCount}/{_mod.Settings.MaxActiveVfxCap} cap ({_mod.DroppedVfxCount} capped/culled)\n" +
                $"Road Congestion (TrafficUpdated safe sample): {_mod.LatestRoadCongestionPercent:0.0}%   |   Playset: {_mod.Playset.SummaryLine}",
                24f, 396f, w - 48f, 230f, 23f, TextAlignmentOptions.Left, true);
        }

        private static string FormatActiveTreaties(DiplomaticRelationState rel)
        {
            if (rel.Treaties.Count == 0)
            {
                return "None";
            }

            var names = new List<string>();
            for (int i = 0; i < rel.Treaties.Count; i++)
            {
                if (rel.Treaties[i].Status == TreatyStatus.Active)
                {
                    names.Add(rel.Treaties[i].Type.ToString());
                }
            }

            return names.Count > 0 ? string.Join(", ", names) : "None";
        }

        private static string ShortLabel(string full)
        {
            if (string.IsNullOrWhiteSpace(full))
            {
                return string.Empty;
            }

            int paren = full.IndexOf('(');
            string trimmed = paren > 0 ? full.Substring(0, paren).Trim() : full.Trim();
            return trimmed.Length > 18 ? trimmed.Substring(0, 18) : trimmed;
        }
    }
}
