using System;
using System.Collections.Generic;
using Csm.Optimality.Core.CivicPulse;
using Csm.Optimality.Core.DynamicWorld;
using Csm.Optimality.Core.Statecraft;
using Csm.StatecraftPulse.Mod.NativeUI;
using TMPro;
using UnityEngine;

namespace Csm.StatecraftPulse.Mod.UI
{
    /// <summary>
    /// Compact optional Ctrl+Shift+1 diagnostics fallback window.
    /// Does not add toolbar clutter; opens only on explicit Ctrl+Shift+1 hotkey.
    /// </summary>
    public sealed class StatecraftPulseDiagnosticsUI
    {
        private readonly StatecraftPulseMod _mod;
        private RectTransform? _windowRect;
        private RectTransform? _contentRect;
        private TextMeshProUGUI? _summaryText;

        public bool IsOpen { get; private set; }

        public StatecraftPulseDiagnosticsUI(StatecraftPulseMod mod)
        {
            _mod = mod ?? throw new ArgumentNullException(nameof(mod));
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
            if (_windowRect == null)
            {
                SGModUIResources? kit = SGModUIResources._;
                if (kit == null)
                {
                    return;
                }

                _windowRect = kit.CreateWindow(
                    "DLC 2: Statecraft & Civic Pulse",
                    720f,
                    480f,
                    out _contentRect,
                    Close);

                if (_contentRect != null)
                {
                    _summaryText = kit.CreateLabel(
                        _contentRect,
                        "Loading diagnostics...",
                        24f,
                        20f,
                        672f,
                        320f,
                        22f,
                        TextAlignmentOptions.TopLeft,
                        wrap: true);

                    kit.CreateButton(
                        _contentRect,
                        "Toggle Statecraft Overlay",
                        24f,
                        360f,
                        320f,
                        54f,
                        () =>
                        {
                            StatecraftOverlayRegistrar.ShowStatecraftOverlay(msg => _mod.Log(msg));
                            Refresh();
                        },
                        22f);

                    kit.CreateButton(
                        _contentRect,
                        "Close (Ctrl+Shift+1)",
                        360f,
                        360f,
                        320f,
                        54f,
                        Close,
                        22f);
                }
            }

            if (_windowRect != null)
            {
                _windowRect.gameObject.SetActive(true);
            }

            IsOpen = true;
            Refresh();
        }

        public void Close()
        {
            if (_windowRect != null)
            {
                _windowRect.gameObject.SetActive(false);
            }

            IsOpen = false;
        }

        public void Refresh()
        {
            if (!IsOpen || _summaryText == null)
            {
                return;
            }

            StatecraftState st = _mod.Engine.State;
            HourlyScheduleProfile sched = _mod.LatestSchedule;
            DynamicWorldDayResult? day = _mod.LatestDayResult;
            IReadOnlyList<CausalChain> chains = _mod.LatestCausalAlerts;
            string topCausal = chains.Count > 0 ? $"{chains[0].Title}: {chains[0].RootCause}" : "None";
            string bridgeStatus = _mod.BridgeServer != null && _mod.BridgeServer.IsRunning
                ? $"127.0.0.1:{_mod.BridgeServer.BoundPort} ({_mod.BridgeServer.TotalRequests} reqs)"
                : "Stopped";

            _summaryText.text =
                $"Regime: {PoliticalCompass.GetDisplayName(st.Compass.GovernmentType)} | Coalition: {st.RulingCoalition}\n" +
                $"Approval: {st.Approval.TotalApprovalBp / 100.0:0.0}% | Unrest: {st.UnrestLevel} ({st.UnrestScoreBp / 100.0:0.0}%)\n" +
                $"Central Bank: {st.CentralBank.CreditRating} | Infl: {st.CentralBank.AnnualizedInflationBp / 100.0:0.0}% | Gini: {st.GiniBp / 10000.0:0.00}\n" +
                $"Season/Day: {(day != null ? day.Season.ToString() : "Spring")} | {sched.Phase} (Sun {sched.SunHourHundredths / 100.0:0.0}h)\n" +
                $"Civic Lots (logical 27/28/30): {_mod.Services.CustomLotSlots.Count} | Overlay Active: {StatecraftOverlayRegistrar.IsModOverlayActive}\n" +
                $"Bridge (/mcp): {bridgeStatus}\n" +
                $"Top Causal: {topCausal}";
        }

        public void Dispose()
        {
            if (_windowRect != null)
            {
                UnityEngine.Object.Destroy(_windowRect.gameObject);
                _windowRect = null;
                _contentRect = null;
                _summaryText = null;
            }

            IsOpen = false;
        }
    }
}
