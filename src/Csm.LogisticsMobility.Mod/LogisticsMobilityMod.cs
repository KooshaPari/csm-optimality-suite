using System;
using System.Collections.Generic;
using System.IO;
using Csm.LogisticsMobility.Mod.Construction;
using Csm.LogisticsMobility.Mod.HarmonyShims;
using Csm.LogisticsMobility.Mod.NativeUI;
using Csm.Optimality.Core.Logistics;
using Csm.Optimality.Core.Persistence;
using Csm.Optimality.Shared;

namespace Csm.LogisticsMobility.Mod
{
    /// <summary>
    /// DLC 1 fused module. Hosts the Outside Connections engine, coroutine-safe NonMonetaryConstructionGate
    /// bridge, KeyedSaveCodec persistence (save version 1), native build-bar buttons (service slots 17..26),
    /// and Overlays.GetBuildingBar integration.
    /// </summary>
    public sealed class LogisticsMobilityMod : SGCodeMod
    {
        public const string DisplayTitle = "CSM: Logistics & Mobility (DLC 1)";
        private const string OutsideSaveFile = "logisticsmobility.outside.csmopt";
        private const string GateSaveFile = "logisticsmobility.gate.csmopt";

        public static LogisticsMobilityMod? Instance { get; private set; }

        public LogisticsMobilitySettings Settings { get; private set; } = new LogisticsMobilitySettings();
        public OutsideConnectionsEngine Outside { get; } = new OutsideConnectionsEngine();
        public NonMonetaryConstructionGate Gate { get; } = new NonMonetaryConstructionGate();
        public NonMonetaryConstructionGateBridge GateBridge { get; }
        public NativeBuildBarRegistrar BuildBar { get; } = new NativeBuildBarRegistrar();
        public NativeServiceRegistrar Services { get; } = new NativeServiceRegistrar();
        public SafeHarmony? SafeHarmony { get; private set; }

        private bool _eventsSubscribed;
        private long _passTick;
        private readonly List<int> _lotIdBuffer = new List<int>(64);

        public LogisticsMobilityMod()
        {
            GateBridge = new NonMonetaryConstructionGateBridge(Gate, Outside);
        }

        public override void OnLoad()
        {
            Instance = this;
            Settings = SGModSettings.Load<LogisticsMobilitySettings>(this) ?? new LogisticsMobilitySettings();
            SyncGateSettings();

            SafeHarmony = new SafeHarmony(this);
            SafeHarmony.PatchPostfix(
                typeof(Overlays),
                "GetBuildingBar",
                NativeOverlaysRegistrar.TargetParameterTypes(),
                typeof(NativeOverlaysRegistrar),
                nameof(NativeOverlaysRegistrar.GetBuildingBar_Postfix));
            SafeHarmony.PatchPostfix(
                typeof(Overlays),
                "TurnOffAllOverlays",
                Type.EmptyTypes,
                typeof(NativeOverlaysRegistrar),
                nameof(NativeOverlaysRegistrar.TurnOffAllOverlays_Postfix));
            SafeHarmony.PatchPostfix(
                typeof(Census),
                "ShowLotData",
                new[] { typeof(LotUnit) },
                typeof(NativeOverlaysRegistrar),
                nameof(NativeOverlaysRegistrar.ShowLotData_Postfix));
            ConstructionGatePatches.RegisterAll(SafeHarmony);

            if (!_eventsSubscribed)
            {
                SGModAPI.LotBuilt += OnLotBuiltForScores;
                SGModAPI.LotRemoved += OnLotRemovedForScores;
                SGModAPI.TrafficUpdated += OnTrafficUpdatedForScores;
                SGModAPI.PassCompleted += OnPassCompletedForGate;
                _eventsSubscribed = true;
            }

            Log(SafeHarmony.GetSummaryLine());
            Log(GateBridge.GetStatusLine());
            Log($"{DisplayTitle} loaded.");
        }

        public override void OnSceneReady()
        {
            Outside.Clear();
            Gate.Clear();
            GateBridge.Clear();
            _passTick = 0L;
            SyncGateSettings();
            Services.CustomLotSlots.Clear();
            NativeOverlaysRegistrar.ClearScores();
            NativeOverlaysRegistrar.SetVisualizationSources(
                () => Services.CustomLotSlots.Keys,
                () => GateBridge.GetDeferredLotIds(),
                Log);
            if (Settings.EnableBuildBar)
            {
                Services.TryRegister(Log);
                BuildBar.TryRegister(Log);
            }
            NativeOverlaysRegistrar.TryRegisterOverlayButton(Log);
        }

        public override void OnSettingsUI(SGModSettingsUI ui)
        {
            string sha = ModBuildInfo.ResolveGitSha(typeof(LogisticsMobilityMod).Assembly);
            ui.AddHeader($"{DisplayTitle} v{ModBuildInfo.Version} (git {sha})");
            ui.AddText($"Status: LOADED OK  |  {GateBridge.GetStatusLine()}");

            if (SafeHarmony != null)
            {
                ui.AddText(SafeHarmony.GetSummaryLine());
                IReadOnlyList<PatchRecord> records = SafeHarmony.GetRecords();
                for (int i = 0; i < records.Count; i++)
                {
                    PatchRecord r = records[i];
                    ui.AddText($"  [{(r.Applied ? "OK" : "SKIP")}] {r.TargetName} -> {r.StatusMessage}");
                }
            }

            ui.AddHeader("Construction & Build Bar");
            ui.AddToggle(
                "Enable Non-Monetary Construction Material Gate (Lumber / Concrete / Steel / Prefabs)",
                Settings.EnableNonMonetaryConstructionGate,
                v =>
                {
                    Settings.EnableNonMonetaryConstructionGate = v;
                    SyncGateSettings();
                    SGModSettings.Save(this, Settings);
                });
            ui.AddToggle(
                "Enable Native Build-Bar Custom Service Slots (17..26)",
                Settings.EnableBuildBar,
                v =>
                {
                    Settings.EnableBuildBar = v;
                    SGModSettings.Save(this, Settings);
                });
        }

        private void SyncGateSettings()
        {
            GateBridge.GateEnabled = Settings.EnableNonMonetaryConstructionGate;
        }

        private void OnPassCompletedForGate()
        {
            _passTick++;
            try
            {
                GateBridge.TryDispatchFromOutsideConnections(_passTick);
            }
            catch (Exception ex)
            {
                SafeHarmony?.ThrottledLogError("PassCompleted.GateDispatch", ex);
            }
        }

        private void OnLotBuiltForScores(LotUnit lot)
        {
            if (lot == null || lot.data == null)
            {
                return;
            }

            int service = lot.data.service;
            if (service >= NativeServiceRegistrar.FirstSlot && service <= NativeServiceRegistrar.LastSlot)
            {
                Services.TrackLot(lot.data.lotIndex, service);
                PublishScore(lot);
            }
        }

        private void OnLotRemovedForScores(LotUnit lot)
        {
            if (lot == null || lot.data == null)
            {
                return;
            }

            GateBridge.OnLotRemoved(lot.data.lotIndex);
            Services.CustomLotSlots.Remove(lot.data.lotIndex);
            NativeOverlaysRegistrar.RemoveLotScore(lot.data.lotIndex);
        }

        /// <summary>
        /// Read-only refresh of tracked custom lots. Never writes TrafficManager.allAgents.
        /// Score rule: Built = 100 (1 occupant unit), Constructing/Upgrading = 50, other states = 0.
        /// </summary>
        private void OnTrafficUpdatedForScores()
        {
            LotUnit[]? lots = LotManager.lots;
            if (lots == null)
            {
                return;
            }

            _lotIdBuffer.Clear();
            foreach (int k in Services.CustomLotSlots.Keys)
            {
                _lotIdBuffer.Add(k);
            }
            foreach (int lotIndex in _lotIdBuffer)
            {
                if (lotIndex < 0 || lotIndex >= lots.Length || lots[lotIndex] == null)
                {
                    Services.CustomLotSlots.Remove(lotIndex);
                    NativeOverlaysRegistrar.RemoveLotScore(lotIndex);
                    continue;
                }

                PublishScore(lots[lotIndex]);
            }
            if (NativeOverlaysRegistrar.IsLogisticsOverlayActive())
            {
                NativeOverlaysRegistrar.RefreshActiveVisualization();
            }
            NativeOverlaysRegistrar.RefreshCorridorLinesWithTraffic();
        }

        private static void PublishScore(LotUnit lot)
        {
            LotState state = lot.data.state;
            if (state == LotState.Built)
            {
                NativeOverlaysRegistrar.SetLotScore(lot.data.lotIndex, 100f, 1);
            }
            else if (state == LotState.Constructing || state == LotState.Upgrading)
            {
                NativeOverlaysRegistrar.SetLotScore(lot.data.lotIndex, 50f, 0);
            }
            else
            {
                NativeOverlaysRegistrar.SetLotScore(lot.data.lotIndex, 0f, 0);
            }
        }

        public override void OnSave(string folder)
        {
            try
            {
                Directory.CreateDirectory(folder);
                File.WriteAllText(Path.Combine(folder, OutsideSaveFile), KeyedSaveCodec.EncodeBase64(Outside.SaveToBlock()));
                File.WriteAllText(Path.Combine(folder, GateSaveFile), KeyedSaveCodec.EncodeBase64(Gate.SaveToBlock()));
            }
            catch (Exception ex)
            {
                Log($"[Save] failed: {ex.Message}");
            }
        }

        public override void OnLoadData(string folder)
        {
            try
            {
                string outsidePath = Path.Combine(folder, OutsideSaveFile);
                if (File.Exists(outsidePath))
                {
                    Outside.LoadFromBlock(KeyedSaveCodec.DecodeBase64(File.ReadAllText(outsidePath)));
                }

                string gatePath = Path.Combine(folder, GateSaveFile);
                if (File.Exists(gatePath))
                {
                    Gate.LoadFromBlock(KeyedSaveCodec.DecodeBase64(File.ReadAllText(gatePath)));
                }

                GateBridge.RebuildDeferredIndex();
                SyncGateSettings();
            }
            catch (Exception ex)
            {
                Log($"[Load] failed: {ex.Message}");
            }
        }
    }
}
