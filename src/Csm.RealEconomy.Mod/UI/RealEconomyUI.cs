using System;
using System.Collections.Generic;
using System.Globalization;
using Csm.Optimality.Core.CivicPulse;
using Csm.Optimality.Core.RealEconomy;
using Csm.Optimality.Shared;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
namespace Csm.RealEconomy.Mod.UI
{
    /// <summary>
    /// Native SGModUIResources 3-tab window for Mod 4 (CSM: Real Economy & Lifelines):
    /// Supply & Imports, Customs & Guest Workers, Lifelines & Maintenance.
    /// </summary>
    internal sealed class RealEconomyUI : IDisposable
    {
        private const float WindowWidth = 1520f;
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
            _window = kit.CreateWindow("CSM: Real Economy & Lifelines", WindowWidth, WindowHeight, out RectTransform content, OnWindowClosed);
            string[] tabs = { "Supply & Imports", "Customs & Guest Workers", "Lifelines & Maintenance" };
            _tabButtons.Clear();
            float tabW = (WindowWidth - (Padding * 2f) - 24f) / tabs.Length;
            for (int i = 0; i < tabs.Length; i++)
            {
                int idx = i;
                Button btn = kit.CreateButton(content, tabs[i], Padding + (i * (tabW + 12f)), 14f, tabW, 56f, () => SelectTab(idx), 25f);
                _tabButtons.Add(btn);
            }
            _tabBody = SGModUIResources.CreateContainer(content, "RealEconomyTabBody", Padding, 84f, WindowWidth - (Padding * 2f), WindowHeight - 170f);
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
            _activeTab = Math.Clamp(index, 0, 2);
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
                case 1: BuildCustomsTab(_tabBody); break;
                default: BuildLifelinesTab(_tabBody); break;
            }
        }
        private void BuildSupplyTab(RectTransform host)
        {
            SGModUIResources kit = SGModUIResources._;
            float w = host.rect.width > 10f ? host.rect.width : (WindowWidth - (Padding * 2f));
            float h = host.rect.height > 10f ? host.rect.height : (WindowHeight - 200f);
            SupplyTickResult? res = _mod.LatestSupplyResult;
            RectTransform header = kit.CreatePanel(host, 0f, 0f, w, 134f, false);
            bool conserved = _mod.SupplyEngine.VerifyAllConservation();
            kit.CreateLabel(header, $"6-Good Double-Entry FIFO Supply Chain  |  Conservation: {(conserved ? "VERIFIED" : "CHECK")}  |  Border Congestion: {ModUiHelpers.FormatBpPercent(_mod.LatestCongestionBp)}", 22f, 14f, w - 260f, 40f, 26f, TextAlignmentOptions.Left, false);
            kit.CreateButton(header, "Recalculate", w - 230f, 14f, 206f, 48f, () => _mod.RunManualTick(), 22f);
            if (res != null)
            {
                kit.CreateLabel(header, $"Import Spend: {ModUiHelpers.FormatMinorCurrency(res.TotalImportSpendMinor)} (Surcharge: {ModUiHelpers.FormatMinorCurrency(res.TotalImportSurchargeMinor)})  |  FIFO Cost: {ModUiHelpers.FormatMinorCurrency(res.TotalFifoConsumptionCostMinor)}  |  Net Budget Delta: {ModUiHelpers.FormatMinorCurrency(_mod.LatestMonthlyRevenueMinor - _mod.LatestMonthlyExpenseMinor)}/mo", 22f, 66f, w - 44f, 48f, 23f, TextAlignmentOptions.Left, true);
            }
            kit.CreateScrollList(host, 0f, 150f, w, h - 158f, out RectTransform listContent, 10f);
            IReadOnlyList<PhysicalGood> goods = SupplyChainEngine.Goods;
            for (int i = 0; i < goods.Count; i++)
            {
                PhysicalGood g = goods[i];
                GoodStockLedger ledger = _mod.SupplyEngine.GetLedger(g);
                long prod = res != null ? res.Produced.Get(g) : 0L;
                long cons = res != null ? res.Consumed.Get(g) : 0L;
                long imp = res != null ? res.Imported.Get(g) : 0L;
                int surchargeBp = (res != null && res.ImportSurchargeBpByGood.TryGetValue(g, out int sb)) ? sb : 0;
                RectTransform row = SGModUIResources.AddRow(listContent, 96f);
                kit.CreatePanel(row, 0f, 0f, w - 36f, 92f, false);
                kit.CreateLabel(row, $"{g}  |  Stock: {ledger.CurrentStock} units  |  FIFO Lots: {ledger.FifoLots.Count}  |  Base Price: {ModUiHelpers.FormatMinorCurrency(SupplyChainEngine.GetBaseUnitPriceMinor(g))}", 18f, 10f, w - 76f, 36f, 25f, TextAlignmentOptions.Left, false);
                kit.CreateLabel(row, $"Last Month -> Produced: {prod} | Consumed: {cons} | Auto-Imported: {imp} (Surcharge +{surchargeBp / 100.0:0.0}%)", 18f, 48f, w - 76f, 36f, 22f, TextAlignmentOptions.Left, false);
            }
        }
        private void BuildCustomsTab(RectTransform host)
        {
            SGModUIResources kit = SGModUIResources._;
            float w = host.rect.width > 10f ? host.rect.width : (WindowWidth - (Padding * 2f));
            float h = host.rect.height > 10f ? host.rect.height : (WindowHeight - 200f);
            CustomsPolicy policy = _mod.CustomsEngine.Policy;
            CustomsTickResult? res = _mod.LatestCustomsResult;
            RectTransform top = kit.CreatePanel(host, 0f, 0f, w, 340f, false);
            float y = 18f;
            kit.CreateLabel(top, "Customs Tariffs, Guest Worker Visas & Congestion Freight Delay", 22f, y, w - 44f, 42f, 28f, TextAlignmentOptions.Left, false);
            y += 50f;
            kit.CreateLabel(top, $"Import Tariff Rate: {ModUiHelpers.FormatBpPercent(policy.ImportTariffRateBp)} (0%..35%)", 22f, y, 520f, 36f, 24f, TextAlignmentOptions.Left, false);
            kit.CreateButton(top, "-2.5%", 560f, y - 4f, 120f, 44f, () => _mod.UpdateCustomsPolicy(policy.ImportTariffRateBp - 250, policy.GuestWorkerVisaQuota, policy.RemittanceShareBp), 22f);
            kit.CreateButton(top, "+2.5%", 696f, y - 4f, 120f, 44f, () => _mod.UpdateCustomsPolicy(policy.ImportTariffRateBp + 250, policy.GuestWorkerVisaQuota, policy.RemittanceShareBp), 22f);
            y += 54f;
            kit.CreateLabel(top, $"Foreign Guest Worker Visa Quota: {policy.GuestWorkerVisaQuota}", 22f, y, 520f, 36f, 24f, TextAlignmentOptions.Left, false);
            kit.CreateButton(top, "-500", 560f, y - 4f, 120f, 44f, () => _mod.UpdateCustomsPolicy(policy.ImportTariffRateBp, policy.GuestWorkerVisaQuota - 500, policy.RemittanceShareBp), 22f);
            kit.CreateButton(top, "+500", 696f, y - 4f, 120f, 44f, () => _mod.UpdateCustomsPolicy(policy.ImportTariffRateBp, policy.GuestWorkerVisaQuota + 500, policy.RemittanceShareBp), 22f);
            y += 54f;
            kit.CreateLabel(top, $"Remittance Outflow Share: {ModUiHelpers.FormatBpPercent(policy.RemittanceShareBp)}", 22f, y, 520f, 36f, 24f, TextAlignmentOptions.Left, false);
            kit.CreateButton(top, "-5%", 560f, y - 4f, 120f, 44f, () => _mod.UpdateCustomsPolicy(policy.ImportTariffRateBp, policy.GuestWorkerVisaQuota, policy.RemittanceShareBp - 500), 22f);
            kit.CreateButton(top, "+5%", 696f, y - 4f, 120f, 44f, () => _mod.UpdateCustomsPolicy(policy.ImportTariffRateBp, policy.GuestWorkerVisaQuota, policy.RemittanceShareBp + 500), 22f);
            y += 60f;
            if (res != null)
            {
                kit.CreateLabel(top, $"Tariff Revenue: {ModUiHelpers.FormatMinorCurrency(res.CustomsTariffRevenueMinor)}/mo  |  Active Guest Workers: {res.ActiveGuestWorkers} (Deficit Left: {res.RemainingLaborDeficit})  |  Remittances: {ModUiHelpers.FormatMinorCurrency(res.GuestWorkerRemittanceOutflowMinor)}", 22f, y, w - 44f, 38f, 23f, TextAlignmentOptions.Left, false);
                y += 40f;
                kit.CreateLabel(top, $"Freight Delay Multiplier: {(res.FreightDelayMultiplierBp / 10000.0).ToString("0.00", CultureInfo.InvariantCulture)}x  |  Freight Surcharge: +{ModUiHelpers.FormatBpPercent(res.FreightCostSurchargeBp)}  |  Effective Congestion: {ModUiHelpers.FormatBpPercent(res.EffectiveCongestionBp)}", 22f, y, w - 44f, 38f, 23f, TextAlignmentOptions.Left, false);
            }
            kit.CreateLabel(host, $"Published Causal Alerts -> Civic Pulse CrossModBus ({_mod.LatestPublishedAlerts.Count})", 0f, 356f, w, 40f, 26f, TextAlignmentOptions.Left, false);
            kit.CreateScrollList(host, 0f, 404f, w, h - 412f, out RectTransform listContent, 10f);
            if (_mod.LatestPublishedAlerts.Count == 0)
            {
                RectTransform emptyRow = SGModUIResources.AddRow(listContent, 64f);
                kit.CreateLabel(emptyRow, "No active supply/customs/lifeline alerts. Economy operating within nominal bounds.", 16f, 12f, w - 60f, 40f, 23f, TextAlignmentOptions.Left, false);
                return;
            }
            for (int i = 0; i < _mod.LatestPublishedAlerts.Count; i++)
            {
                CausalChain c = _mod.LatestPublishedAlerts[i];
                RectTransform row = SGModUIResources.AddRow(listContent, 104f);
                kit.CreatePanel(row, 0f, 0f, w - 36f, 100f, false);
                kit.CreateLabel(row, $"[{c.Severity}] {c.Title}", 18f, 10f, w - 76f, 36f, 24f, TextAlignmentOptions.Left, false);
                kit.CreateLabel(row, $"{c.RootCause}  Action: {c.SuggestedAction}", 18f, 48f, w - 76f, 44f, 21f, TextAlignmentOptions.Left, true);
            }
        }
        private void BuildLifelinesTab(RectTransform host)
        {
            SGModUIResources kit = SGModUIResources._;
            float w = host.rect.width > 10f ? host.rect.width : (WindowWidth - (Padding * 2f));
            float h = host.rect.height > 10f ? host.rect.height : (WindowHeight - 200f);
            LifelineTickResult? res = _mod.LatestLifelineResult;
            RectTransform header = kit.CreatePanel(host, 0f, 0f, w, 154f, false);
            kit.CreateLabel(header, $"Public Works Maintenance Funding: {ModUiHelpers.FormatBpPercent(_mod.Settings.PublicWorksFundingBp)}", 22f, 14f, 640f, 40f, 26f, TextAlignmentOptions.Left, false);
            kit.CreateButton(header, "-10%", 680f, 12f, 120f, 44f, () => _mod.SetPublicWorksFundingBp(_mod.Settings.PublicWorksFundingBp - 1000), 22f);
            kit.CreateButton(header, "+10%", 814f, 12f, 120f, 44f, () => _mod.SetPublicWorksFundingBp(_mod.Settings.PublicWorksFundingBp + 1000), 22f);
            if (res != null)
            {
                kit.CreateLabel(header, $"City Avg Road Condition: {ModUiHelpers.FormatBpPercent(res.CityAverageRoadConditionBp)}  |  Building Condition: {ModUiHelpers.FormatBpPercent(res.CityAverageBuildingConditionBp)}  |  Overloaded Districts: {res.OverloadedDistrictCount}", 22f, 64f, w - 44f, 38f, 24f, TextAlignmentOptions.Left, false);
                kit.CreateLabel(header, $"Circular Economy -> Raw Input Savings: {ModUiHelpers.FormatBpPercent(res.CityRawInputSavingsBp)}  |  Waste-to-Energy Bonus: {res.TotalWasteToEnergyKw} kW  |  Waste Operating Cost: {ModUiHelpers.FormatMinorCurrency(res.TotalWasteOperatingCostMinor)}/mo", 22f, 104f, w - 44f, 38f, 23f, TextAlignmentOptions.Left, false);
            }
            kit.CreateScrollList(host, 0f, 170f, w, h - 178f, out RectTransform listContent, 10f);
            if (res == null || res.DistrictReports.Count == 0)
            {
                RectTransform emptyRow = SGModUIResources.AddRow(listContent, 64f);
                kit.CreateLabel(emptyRow, "No district lifeline reports yet.", 16f, 12f, w - 60f, 40f, 23f, TextAlignmentOptions.Left, false);
                return;
            }
            for (int i = 0; i < res.DistrictReports.Count; i++)
            {
                DistrictLifelineReport r = res.DistrictReports[i];
                _mod.LifelineEngine.TryGetDistrict(r.DistrictId, out DistrictLifelineState? dState);
                WasteStrategy currentWaste = dState != null ? dState.WasteStrategy : WasteStrategy.Landfill;
                RectTransform row = SGModUIResources.AddRow(listContent, 118f);
                kit.CreatePanel(row, 0f, 0f, w - 36f, 114f, false);
                kit.CreateLabel(row, $"District: {r.DistrictId}  |  Power Load: {ModUiHelpers.FormatBpPercent(r.PowerLoadRatioBp)} {(r.IsPowerOverloaded ? "[OVERLOAD]" : "[OK]")}  |  Water Load: {ModUiHelpers.FormatBpPercent(r.WaterLoadRatioBp)}", 18f, 10f, w - 76f, 34f, 24f, TextAlignmentOptions.Left, false);
                kit.CreateLabel(row, $"Road Cond: {ModUiHelpers.FormatBpPercent(r.RoadConditionBp)} | Bldg Cond: {ModUiHelpers.FormatBpPercent(r.BuildingConditionBp)} | Waste Strategy: {currentWaste} | Cost: {ModUiHelpers.FormatMinorCurrency(r.WasteOperatingCostMinor)}/mo", 18f, 46f, w - 490f, 34f, 21f, TextAlignmentOptions.Left, false);
                string distId = r.DistrictId;
                kit.CreateButton(row, "Landfill", w - 456f, 52f, 126f, 46f, () => _mod.SetDistrictWasteStrategy(distId, WasteStrategy.Landfill), 19f);
                kit.CreateButton(row, "WTE", w - 320f, 52f, 110f, 46f, () => _mod.SetDistrictWasteStrategy(distId, WasteStrategy.WasteToEnergy), 19f);
                kit.CreateButton(row, "Recycle", w - 200f, 52f, 140f, 46f, () => _mod.SetDistrictWasteStrategy(distId, WasteStrategy.Recycling), 19f);
            }
        }
    }
}