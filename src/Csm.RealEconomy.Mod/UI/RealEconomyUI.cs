using System;
using System.Collections.Generic;
using Csm.Optimality.Core.AntHill;
using Csm.Optimality.Core.CivicPulse;
using Csm.Optimality.Core.Logistics;
using Csm.Optimality.Shared;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Csm.RealEconomy.Mod.UI
{
    /// <summary>
    /// Native SGModUIResources 4-tab window for Mod 4 (CSM: Anno/W&amp;R Logistics &amp; Ant-Hill Agents):
    /// 17-Good Supply, Facilities &amp; Customs, Ant-Hill Inspector, and Deposits &amp; Causal Traces.
    /// </summary>
    internal sealed class RealEconomyUI : IDisposable
    {
        private const float WindowWidth = 1540f;
        private const float WindowHeight = 1020f;
        private const float Padding = 24f;

        private readonly RealEconomyMod _mod;
        private RectTransform? _window;
        private RectTransform? _tabBody;
        private readonly List<Button> _tabButtons = new List<Button>();
        private int _activeTab;

        public bool IsOpen => _window != null;

        public RealEconomyUI(RealEconomyMod mod)
        {
            _mod = mod ?? throw new ArgumentNullException(nameof(mod));
        }

        public void Toggle()
        {
            if (IsOpen) Close();
            else Open();
        }

        public void Open()
        {
            if (IsOpen || SGModUIResources._ == null) return;
            SGModUIResources kit = SGModUIResources._;
            _window = kit.CreateWindow(RealEconomyMod.DisplayTitle, WindowWidth, WindowHeight, out RectTransform content, OnWindowClosed);

            string[] tabs = { "17-Good Supply", "Facilities & Customs", "Ant-Hill Inspector", "Deposits & Traces" };
            _tabButtons.Clear();
            float tabW = (WindowWidth - (Padding * 2f) - (12f * (tabs.Length - 1))) / tabs.Length;
            for (int i = 0; i < tabs.Length; i++)
            {
                int idx = i;
                Button btn = kit.CreateButton(content, tabs[i], Padding + (i * (tabW + 12f)), 14f, tabW, 54f, () => SelectTab(idx), 22f);
                _tabButtons.Add(btn);
            }

            _tabBody = SGModUIResources.CreateContainer(content, "LogisticsTabBody", Padding, 82f, WindowWidth - (Padding * 2f), WindowHeight - 168f);
            SelectTab(_activeTab);
        }

        public void Close()
        {
            if (_window == null) return;
            GameObject go = _window.gameObject;
            _window = null;
            _tabBody = null;
            _tabButtons.Clear();
            SGModUIResources.CloseWindow(go, null);
        }

        public void FocusInspectorTab()
        {
            if (!IsOpen)
            {
                _activeTab = 2;
                Open();
                return;
            }

            SelectTab(2);
        }

        public void RefreshIfOpen()
        {
            if (IsOpen) RebuildActiveTab();
        }

        public void Dispose() => Close();

        private void OnWindowClosed()
        {
            _window = null;
            _tabBody = null;
            _tabButtons.Clear();
        }

        private void SelectTab(int index)
        {
            _activeTab = Math.Clamp(index, 0, 3);
            for (int i = 0; i < _tabButtons.Count; i++)
            {
                SGModUIResources._?.SetButtonColors(_tabButtons[i], i == _activeTab);
            }

            RebuildActiveTab();
        }

        private void RebuildActiveTab()
        {
            if (_tabBody == null || SGModUIResources._ == null) return;
            for (int i = _tabBody.childCount - 1; i >= 0; i--)
            {
                UnityEngine.Object.Destroy(_tabBody.GetChild(i).gameObject);
            }

            switch (_activeTab)
            {
                case 0: BuildSupplyTab(_tabBody); break;
                case 1: BuildFacilitiesTab(_tabBody); break;
                case 2: BuildInspectorTab(_tabBody); break;
                default: BuildDepositsAndTracesTab(_tabBody); break;
            }
        }

        private void BuildSupplyTab(RectTransform host)
        {
            SGModUIResources kit = SGModUIResources._;
            float w = host.rect.width > 10f ? host.rect.width : (WindowWidth - (Padding * 2f));
            float h = host.rect.height > 10f ? host.rect.height : (WindowHeight - 200f);

            ProductionTickSummary? res = _mod.LatestProductionSummary;
            bool conserved = _mod.Production.VerifyAllConservation(_mod.Agents.GetInTransitEscrowUnits);

            RectTransform header = kit.CreatePanel(host, 0f, 0f, w, 152f, false);
            kit.CreateLabel(
                header,
                $"17-Good 3-Tier Anno/W&R Chain  |  Conservation: {(conserved ? "VERIFIED" : "MISMATCH")}  |  Congestion: {ModUiHelpers.FormatBpPercent(_mod.LatestCongestionBp)}",
                20f, 12f, w - 260f, 38f, 25f, TextAlignmentOptions.Left, false);
            kit.CreateButton(header, "Step Tick", w - 230f, 12f, 206f, 44f, () => _mod.RunManualTick(), 21f);

            if (res != null)
            {
                kit.CreateLabel(
                    header,
                    $"Anno Needs -> LC: {ModUiHelpers.FormatBpPercent(res.LowClassSatisfactionBp)}  |  MC: {ModUiHelpers.FormatBpPercent(res.MidClassSatisfactionBp)}  |  UC: {ModUiHelpers.FormatBpPercent(res.UpperClassSatisfactionBp)}  |  City Avg: {ModUiHelpers.FormatBpPercent(res.CityNeedSatisfactionBp)}",
                    20f, 58f, w - 40f, 36f, 22f, TextAlignmentOptions.Left, false);
                kit.CreateLabel(
                    header,
                    $"Tick Output -> Extracted: {res.TotalExtractedUnits}u | Refined: {res.TotalRefinedUnits}u | Mfg: {res.TotalManufacturedUnits}u | Consumed: {res.TotalConsumedUnits}u | Tariffs: {ModUiHelpers.FormatMinorCurrency(res.ImportTariffRevenueMinor)} | Exports: {ModUiHelpers.FormatMinorCurrency(res.ExportRevenueMinor)}",
                    20f, 98f, w - 40f, 42f, 20f, TextAlignmentOptions.Left, true);
            }

            kit.CreateScrollList(host, 0f, 166f, w, h - 172f, out RectTransform listContent, 8f);
            long[] domestic = _mod.Production.ComputeDomesticStockTotals();

            for (int i = 0; i < LogisticsCatalog.AllGoods.Count; i++)
            {
                LogisticsGood g = LogisticsCatalog.AllGoods[i];
                LogisticsGoodSpec spec = LogisticsCatalog.GetSpec(g);
                long stock = domestic[(int)g];
                long escrow = _mod.Agents.GetInTransitEscrowUnits(g);

                string tierTag = spec.Tier == 0 ? "T0 Raw" : spec.Tier == 1 ? "T1 Refined" : "T2 Finished";
                string recipeText;
                if (spec.SourceDeposit.HasValue)
                {
                    recipeText = $"Deposit: {ResourceDepositGrid.GetDisplayName(spec.SourceDeposit.Value)}";
                }
                else
                {
                    var parts = new List<string>(spec.Inputs.Count);
                    for (int k = 0; k < spec.Inputs.Count; k++)
                    {
                        RecipeIngredient ing = spec.Inputs[k];
                        parts.Add($"{ing.UnitsPerBatch} {LogisticsCatalog.GetSpec(ing.Good).DisplayName}");
                    }
                    recipeText = $"Recipe: {string.Join(" + ", parts)} -> {spec.OutputUnitsPerBatch}";
                }

                RectTransform row = SGModUIResources.AddRow(listContent, 84f);
                kit.CreatePanel(row, 0f, 0f, w - 36f, 80f, false);
                kit.CreateLabel(row, $"[{tierTag}] {spec.DisplayName}  |  Stock: {stock}u  |  In-Transit Escrow: {escrow}u  |  Base Price: {ModUiHelpers.FormatMinorCurrency(spec.BaseUnitPriceMinor)}", 18f, 8f, w - 76f, 32f, 22f, TextAlignmentOptions.Left, false);
                kit.CreateLabel(row, recipeText, 18f, 44f, w - 76f, 28f, 19f, TextAlignmentOptions.Left, false);
            }
        }

        private void BuildFacilitiesTab(RectTransform host)
        {
            SGModUIResources kit = SGModUIResources._;
            float w = host.rect.width > 10f ? host.rect.width : (WindowWidth - (Padding * 2f));
            float h = host.rect.height > 10f ? host.rect.height : (WindowHeight - 200f);

            RectTransform top = kit.CreatePanel(host, 0f, 0f, w, 152f, false);
            int tariffBp = _mod.Production.GlobalImportTariffBp;
            int visaQuota = _mod.Production.GlobalGuestWorkerQuota;
            kit.CreateLabel(top, $"Border Customs Import Tariff: {ModUiHelpers.FormatBpPercent(tariffBp)}  |  Cumulative Tariffs: {ModUiHelpers.FormatMinorCurrency(_mod.Production.CumulativeTariffRevenueMinor)}  |  Exports: {ModUiHelpers.FormatMinorCurrency(_mod.Production.CumulativeExportRevenueMinor)}", 20f, 14f, w - 300f, 36f, 22f, TextAlignmentOptions.Left, false);
            kit.CreateButton(top, "-2.5%", w - 268f, 10f, 118f, 40f, () => _mod.UpdateBorderPolicy(tariffBp - 250, visaQuota), 20f);
            kit.CreateButton(top, "+2.5%", w - 138f, 10f, 118f, 40f, () => _mod.UpdateBorderPolicy(tariffBp + 250, visaQuota), 20f);

            int guestWorkers = _mod.LatestProductionSummary != null ? _mod.LatestProductionSummary.DispatchedGuestWorkers : 0;
            kit.CreateLabel(top, $"Guest Worker Visa Quota: {visaQuota} (Active: {guestWorkers})  |  Facilities: {_mod.Production.Facilities.Count}  |  Rural Lots: {_mod.RuralLotCount}", 20f, 64f, w - 300f, 36f, 22f, TextAlignmentOptions.Left, false);
            kit.CreateButton(top, "-50", w - 268f, 60f, 118f, 40f, () => _mod.UpdateBorderPolicy(tariffBp, visaQuota - 50), 20f);
            kit.CreateButton(top, "+50", w - 138f, 60f, 118f, 40f, () => _mod.UpdateBorderPolicy(tariffBp, visaQuota + 50), 20f);

            kit.CreateLabel(top, "Tip: Click any building or moving truck in the 3D city with left-click to select & inspect it.", 20f, 110f, w - 40f, 30f, 19f, TextAlignmentOptions.Left, false);

            kit.CreateScrollList(host, 0f, 164f, w, h - 170f, out RectTransform listContent, 8f);
            var ordered = new List<FacilityNode>(_mod.Production.Facilities.Values);
            ordered.Sort((a, b) =>
            {
                if (a.LotId == _mod.SelectedLotId && b.LotId != _mod.SelectedLotId) return -1;
                if (b.LotId == _mod.SelectedLotId && a.LotId != _mod.SelectedLotId) return 1;
                return a.LotId.CompareTo(b.LotId);
            });

            int cap = Math.Min(ordered.Count, 80);
            for (int i = 0; i < cap; i++)
            {
                FacilityNode f = ordered[i];
                long stockUnits = f.GetStockUnits(f.PrimaryGood);
                string selTag = f.LotId == _mod.SelectedLotId ? "[SELECTED] " : string.Empty;
                string ruralTag = f.IsRuralFarm ? " [Rural]" : string.Empty;
                string missTag = f.PrimaryMissingGood.HasValue ? $" | Missing: {LogisticsCatalog.GetSpec(f.PrimaryMissingGood.Value).DisplayName}" : string.Empty;

                RectTransform row = SGModUIResources.AddRow(listContent, 108f);
                kit.CreatePanel(row, 0f, 0f, w - 36f, 104f, false);
                kit.CreateLabel(row, $"{selTag}{f.Label}{ruralTag}  |  Role: {f.Role}  |  Primary: {LogisticsCatalog.GetSpec(f.PrimaryGood).DisplayName} ({stockUnits}u)", 18f, 8f, w - 76f, 32f, 22f, TextAlignmentOptions.Left, false);
                kit.CreateLabel(row, $"Node #{f.RoadNodeId} | Sat: {ModUiHelpers.FormatBpPercent(f.NeedSatisfactionBp)} | Prod: {ModUiHelpers.FormatBpPercent(f.ProductivityMultiplierBp)} | Workers: {f.Workers}/{f.Jobs}{missTag}", 18f, 42f, w - 76f, 26f, 18f, TextAlignmentOptions.Left, false);

                int lotId = f.LotId;
                LogisticsGood pg = f.PrimaryGood;
                float bx = 18f;
                kit.CreateButton(row, "Extractor", bx, 68f, 130f, 30f, () => _mod.DesignateFacilityRole(lotId, FacilityRole.Extractor, pg), 16f); bx += 138f;
                kit.CreateButton(row, "Refinery", bx, 68f, 130f, 30f, () => _mod.DesignateFacilityRole(lotId, FacilityRole.Refinery, pg), 16f); bx += 138f;
                kit.CreateButton(row, "Factory", bx, 68f, 130f, 30f, () => _mod.DesignateFacilityRole(lotId, FacilityRole.Factory, pg), 16f); bx += 138f;
                kit.CreateButton(row, "Warehouse", bx, 68f, 140f, 30f, () => _mod.DesignateFacilityRole(lotId, FacilityRole.Warehouse, pg), 16f); bx += 148f;
                kit.CreateButton(row, "Dist. Office", bx, 68f, 150f, 30f, () => _mod.DesignateFacilityRole(lotId, FacilityRole.DistributionOffice, pg), 16f); bx += 158f;
                kit.CreateButton(row, "Customs", bx, 68f, 130f, 30f, () => _mod.DesignateFacilityRole(lotId, FacilityRole.BorderCustoms, pg), 16f);
            }
        }

        private void BuildInspectorTab(RectTransform host)
        {
            SGModUIResources kit = SGModUIResources._;
            float w = host.rect.width > 10f ? host.rect.width : (WindowWidth - (Padding * 2f));
            float h = host.rect.height > 10f ? host.rect.height : (WindowHeight - 200f);

            RectTransform summaryPanel = kit.CreatePanel(host, 0f, 0f, w, 92f, false);
            kit.CreateLabel(
                summaryPanel,
                $"Ant-Hill Live Agents -> Freight Trucks: {_mod.Agents.ActiveFreightCount} (Delayed: {_mod.Agents.DelayedTruckCount})  |  24h Commuters in Transit: {_mod.Agents.ActiveCommuterTransitCount}/{_mod.Agents.Commuters.Count}  |  Services: {_mod.Agents.ActiveServiceDispatchCount}  |  Deliveries Done: {_mod.Agents.TotalDeliveriesCompleted}",
                20f, 12f, w - 420f, 68f, 21f, TextAlignmentOptions.Left, true);
            kit.CreateButton(summaryPanel, "Guest Bus", w - 392f, 20f, 176f, 46f, () => _mod.TriggerGuestWorkerBusDispatch(), 19f);
            kit.CreateButton(summaryPanel, "Clear Select", w - 204f, 20f, 184f, 46f, () => _mod.ClearSelection(), 19f);

            RectTransform inspectPanel = kit.CreatePanel(host, 0f, 104f, w, 214f, false);
            AgentInspectionReport? report = _mod.SelectedAgentId > 0
                ? _mod.Agents.InspectAgent(_mod.SelectedAgentId, _mod.RoadGraph)
                : null;

            if (report == null)
            {
                kit.CreateLabel(inspectPanel, "No Agent Selected — Click any moving truck, commuter, or bus in the city (or click Inspect below) to glow its A* path.", 22f, 24f, w - 44f, 64f, 22f, TextAlignmentOptions.Left, true);
                kit.CreateLabel(inspectPanel, $"Road Spline Graph: {_mod.RoadGraph.NodeCount} nodes, {_mod.RoadGraph.EdgeCount} directed edges | Sun Clock: {_mod.CurrentSunMinuteOfDay / 60:00}:{_mod.CurrentSunMinuteOfDay % 60:00} ({(_mod.IsMeridianClock ? "Meridian 24h" : "Vanilla")})", 22f, 110f, w - 44f, 40f, 20f, TextAlignmentOptions.Left, false);
            }
            else
            {
                kit.CreateLabel(inspectPanel, $"[{report.Kind}] {report.Title}  |  {report.StatusLine}", 20f, 10f, w - 40f, 36f, 24f, TextAlignmentOptions.Left, false);
                kit.CreateLabel(inspectPanel, $"{report.OriginSummary}  ->  {report.DestinationSummary}", 20f, 50f, w - 40f, 32f, 21f, TextAlignmentOptions.Left, false);
                kit.CreateLabel(inspectPanel, report.CargoOrScheduleSummary, 20f, 86f, w - 40f, 32f, 21f, TextAlignmentOptions.Left, false);
                kit.CreateLabel(inspectPanel, report.RouteSummary, 20f, 122f, w - 40f, 32f, 20f, TextAlignmentOptions.Left, false);
                kit.CreateLabel(inspectPanel, report.BottleneckSummary, 20f, 158f, w - 40f, 36f, 20f, TextAlignmentOptions.Left, false);
            }

            kit.CreateScrollList(host, 0f, 330f, w, h - 336f, out RectTransform listContent, 8f);

            IReadOnlyList<FreightTruck> trucks = _mod.Agents.FreightTrucks;
            for (int i = 0; i < trucks.Count; i++)
            {
                FreightTruck t = trucks[i];
                AddAgentRow(kit, listContent, w, t.AgentId, $"[Freight] {t.Label}", $"{t.OriginLabel} -> {t.DestinationLabel} | {t.QuantityUnits}u {LogisticsCatalog.GetSpec(t.Good).DisplayName} | Cong {t.CurrentCongestionBp / 100}%");
            }

            IReadOnlyList<ServiceDispatch> services = _mod.Agents.ServiceDispatches;
            for (int i = 0; i < services.Count; i++)
            {
                ServiceDispatch s = services[i];
                AddAgentRow(kit, listContent, w, s.AgentId, $"[Service] {s.Label}", $"{s.OriginLabel} -> {s.DestinationLabel} | Cong {s.CurrentCongestionBp / 100}%");
            }

            IReadOnlyList<PersistentCommuter> commuters = _mod.Agents.Commuters;
            int commCap = Math.Min(commuters.Count, 30);
            for (int i = 0; i < commCap; i++)
            {
                PersistentCommuter c = commuters[i];
                AddAgentRow(kit, listContent, w, c.AgentId, $"[Commuter] {c.CitizenName} ({c.CurrentLeg})", $"{c.HomeLabel} -> {c.WorkLabel} -> {c.ShopLabel} | Trips: {c.TripsCompleted}");
            }
        }

        private void AddAgentRow(SGModUIResources kit, RectTransform listContent, float w, int agentId, string title, string subtitle)
        {
            RectTransform row = SGModUIResources.AddRow(listContent, 84f);
            kit.CreatePanel(row, 0f, 0f, w - 36f, 80f, false);
            string marker = agentId == _mod.SelectedAgentId ? ">> " : string.Empty;
            kit.CreateLabel(row, marker + title, 18f, 8f, w - 240f, 32f, 21f, TextAlignmentOptions.Left, false);
            kit.CreateLabel(row, subtitle, 18f, 42f, w - 240f, 28f, 18f, TextAlignmentOptions.Left, false);
            kit.CreateButton(row, "Inspect", w - 210f, 16f, 154f, 44f, () => _mod.SelectAgentForInspection(agentId), 19f);
        }

        private void BuildDepositsAndTracesTab(RectTransform host)
        {
            SGModUIResources kit = SGModUIResources._;
            float w = host.rect.width > 10f ? host.rect.width : (WindowWidth - (Padding * 2f));
            float h = host.rect.height > 10f ? host.rect.height : (WindowHeight - 200f);

            RectTransform top = kit.CreatePanel(host, 0f, 0f, w, 160f, false);
            float bx = 18f;
            float bw = (w - 84f) / 5f;
            kit.CreateButton(top, $"3D Vehicles: {(_mod.Settings.Enable3DVehicleMeshes ? "ON" : "OFF")}", bx, 14f, bw, 46f, () => _mod.SetOverlayOption(s => s.Enable3DVehicleMeshes = !s.Enable3DVehicleMeshes), 17f); bx += bw + 12f;
            kit.CreateButton(top, $"Deposits: {(_mod.Settings.ShowResourceDepositOverlay ? "ON" : "OFF")}", bx, 14f, bw, 46f, () => _mod.SetOverlayOption(s => s.ShowResourceDepositOverlay = !s.ShowResourceDepositOverlay), 17f); bx += bw + 12f;
            kit.CreateButton(top, $"Routes: {(_mod.Settings.ShowSupplyRouteOverlay ? "ON" : "OFF")}", bx, 14f, bw, 46f, () => _mod.SetOverlayOption(s => s.ShowSupplyRouteOverlay = !s.ShowSupplyRouteOverlay), 17f); bx += bw + 12f;
            kit.CreateButton(top, $"A* Path: {(_mod.Settings.ShowSelectedAgentPathOverlay ? "ON" : "OFF")}", bx, 14f, bw, 46f, () => _mod.SetOverlayOption(s => s.ShowSelectedAgentPathOverlay = !s.ShowSelectedAgentPathOverlay), 17f); bx += bw + 12f;
            kit.CreateButton(top, $"Shortages: {(_mod.Settings.ShowShortageMarkersOverlay ? "ON" : "OFF")}", bx, 14f, bw, 46f, () => _mod.SetOverlayOption(s => s.ShowShortageMarkersOverlay = !s.ShowShortageMarkersOverlay), 17f);

            string depositSummary = "Deposit grid initializing...";
            if (_mod.DepositGrid != null)
            {
                depositSummary = $"Deposits Avg -> Soil {_mod.DepositGrid.ComputeAverageRichnessBp(NaturalResourceType.FertileSoil) / 100}% | Timber {_mod.DepositGrid.ComputeAverageRichnessBp(NaturalResourceType.TimberForest) / 100}% | Coal {_mod.DepositGrid.ComputeAverageRichnessBp(NaturalResourceType.CoalSeam) / 100}% | Iron {_mod.DepositGrid.ComputeAverageRichnessBp(NaturalResourceType.IronOre) / 100}% | Oil {_mod.DepositGrid.ComputeAverageRichnessBp(NaturalResourceType.CrudeOil) / 100}% | Stone {_mod.DepositGrid.ComputeAverageRichnessBp(NaturalResourceType.StoneAggregate) / 100}%";
            }
            kit.CreateLabel(top, depositSummary, 20f, 72f, w - 40f, 34f, 19f, TextAlignmentOptions.Left, false);

            kit.CreateLabel(top, $"Public Works Maintenance Funding: {ModUiHelpers.FormatBpPercent(_mod.Settings.PublicWorksFundingBp)}", 20f, 114f, 540f, 34f, 20f, TextAlignmentOptions.Left, false);
            kit.CreateButton(top, "-10%", 580f, 110f, 110f, 38f, () => _mod.SetPublicWorksFundingBp(_mod.Settings.PublicWorksFundingBp - 1000), 19f);
            kit.CreateButton(top, "+10%", 702f, 110f, 110f, 38f, () => _mod.SetPublicWorksFundingBp(_mod.Settings.PublicWorksFundingBp + 1000), 19f);

            kit.CreateScrollList(host, 0f, 174f, w, h - 180f, out RectTransform listContent, 8f);

            IReadOnlyList<ShortageCausalTrace> traces = _mod.LatestProductionSummary != null
                ? _mod.LatestProductionSummary.ShortageTraces
                : Array.Empty<ShortageCausalTrace>();

            if (traces.Count == 0 && _mod.LatestPublishedAlerts.Count == 0)
            {
                RectTransform emptyRow = SGModUIResources.AddRow(listContent, 64f);
                kit.CreateLabel(emptyRow, "Zero active supply-chain shortages. All citizen & factory chains nominal.", 18f, 14f, w - 60f, 36f, 22f, TextAlignmentOptions.Left, false);
                return;
            }

            int traceCap = Math.Min(traces.Count, 25);
            for (int i = 0; i < traceCap; i++)
            {
                ShortageCausalTrace tr = traces[i];
                RectTransform row = SGModUIResources.AddRow(listContent, 96f);
                kit.CreatePanel(row, 0f, 0f, w - 36f, 92f, false);
                kit.CreateLabel(row, $"[Shortage] {tr.ConsumerLabel} missing {LogisticsCatalog.GetSpec(tr.MissingGood).DisplayName} (Satisfaction {ModUiHelpers.FormatBpPercent(tr.NeedSatisfactionBp)})", 18f, 8f, w - 76f, 32f, 21f, TextAlignmentOptions.Left, false);
                kit.CreateLabel(row, $"Causal Chain: {tr.TraceSummary}", 18f, 42f, w - 76f, 42f, 18f, TextAlignmentOptions.Left, true);
            }

            for (int i = 0; i < _mod.LatestPublishedAlerts.Count; i++)
            {
                CausalChain c = _mod.LatestPublishedAlerts[i];
                RectTransform row = SGModUIResources.AddRow(listContent, 96f);
                kit.CreatePanel(row, 0f, 0f, w - 36f, 92f, false);
                kit.CreateLabel(row, $"[CrossModBus {c.Severity}] {c.Title}", 18f, 8f, w - 76f, 32f, 21f, TextAlignmentOptions.Left, false);
                kit.CreateLabel(row, $"{c.RootCause}  |  Action: {c.SuggestedAction}", 18f, 42f, w - 76f, 42f, 18f, TextAlignmentOptions.Left, true);
            }
        }
    }
}
