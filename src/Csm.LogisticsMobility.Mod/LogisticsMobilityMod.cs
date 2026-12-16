using System;
using System.Collections.Generic;
using System.IO;
using Csm.LogisticsMobility.Mod.NativeUI;
using Csm.Optimality.Core.Logistics;
using Csm.Optimality.Core.Persistence;
using Csm.Optimality.Shared;

namespace Csm.LogisticsMobility.Mod
{
    /// <summary>
    /// DLC 1 fused module, coding stage. Hosts the Outside Connections engine and the non-monetary
    /// construction gate from Csm.Optimality.Core, persists both via KeyedSaveCodec (save version 1),
    /// and registers native build-bar buttons for custom service slots 17..26.
    /// Not yet wired: construction gating prefixes, freight spawning, overlays, inspectors, diegetic props.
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
        public NativeBuildBarRegistrar BuildBar { get; } = new NativeBuildBarRegistrar();
        public NativeServiceRegistrar Services { get; } = new NativeServiceRegistrar();
        public SafeHarmony? SafeHarmony { get; private set; }

        public override void OnLoad()
        {
            Instance = this;
            SafeHarmony = new SafeHarmony(this);
            SafeHarmony.PatchPostfix(
                typeof(Overlays),
                "GetBuildingBar",
                NativeOverlaysRegistrar.TargetParameterTypes(),
                typeof(NativeOverlaysRegistrar),
                nameof(NativeOverlaysRegistrar.GetBuildingBar_Postfix));
            Log(SafeHarmony.GetSummaryLine());
            SGModAPI.LotBuilt += OnLotBuiltForScores;
            SGModAPI.LotRemoved += OnLotRemovedForScores;
            SGModAPI.TrafficUpdated += OnTrafficUpdatedForScores;
            Log($"{DisplayTitle} loaded.");
        }

        public override void OnSceneReady()
        {
            Outside.Clear();
            Gate.Clear();
            Services.CustomLotSlots.Clear();
            NativeOverlaysRegistrar.ClearScores();
            if (Settings.EnableBuildBar)
            {
                Services.TryRegister(Log);
                BuildBar.TryRegister(Log);
            }
            NativeOverlaysRegistrar.TryRegisterOverlayButton(Log);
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

            foreach (int lotIndex in new List<int>(Services.CustomLotSlots.Keys))
            {
                if (lotIndex < 0 || lotIndex >= lots.Length || lots[lotIndex] == null)
                {
                    Services.CustomLotSlots.Remove(lotIndex);
                    NativeOverlaysRegistrar.RemoveLotScore(lotIndex);
                    continue;
                }

                PublishScore(lots[lotIndex]);
            }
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
            }
            catch (Exception ex)
            {
                Log($"[Load] failed: {ex.Message}");
            }
        }
    }
}
