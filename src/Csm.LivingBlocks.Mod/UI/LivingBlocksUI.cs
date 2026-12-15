using System;
using System.Collections.Generic;
using System.Globalization;
using Csm.Optimality.Core.LivingBlocks;
using Csm.Optimality.Shared;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
namespace Csm.LivingBlocks.Mod.UI
{
    /// <summary>
    /// Native SGModUIResources 3-tab window for Mod 3 (CSM: Living Blocks):
    /// Parcel Extensions, Neighborhood Maturity, University R&D & Megaprojects.
    /// </summary>
    internal sealed class LivingBlocksUI : IDisposable
    {
        private const float WindowWidth = 1520f;
        private const float WindowHeight = 1020f;
        private const float Padding = 24f;
        private readonly LivingBlocksMod _mod;
        private RectTransform? _window;
        private RectTransform? _tabBody;
        private readonly List<Button> _tabButtons = new List<Button>();
        private int _activeTab;
        public bool IsOpen => _window != null;
        public LivingBlocksUI(LivingBlocksMod mod)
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
            _window = kit.CreateWindow("CSM: Living Blocks", WindowWidth, WindowHeight, out RectTransform content, OnWindowClosed);
            string[] tabs = { "Parcel Extensions (10)", "Neighborhood Maturity", "University R&D & Megaprojects" };
            _tabButtons.Clear();
            float tabW = (WindowWidth - (Padding * 2f) - 24f) / tabs.Length;
            for (int i = 0; i < tabs.Length; i++)
            {
                int idx = i;
                Button btn = kit.CreateButton(content, tabs[i], Padding + (i * (tabW + 12f)), 14f, tabW, 56f, () => SelectTab(idx), 25f);
                _tabButtons.Add(btn);
            }
            _tabBody = SGModUIResources.CreateContainer(content, "LivingBlocksTabBody", Padding, 84f, WindowWidth - (Padding * 2f), WindowHeight - 170f);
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
                case 0: BuildParcelExtensionsTab(_tabBody); break;
                case 1: BuildMaturityTab(_tabBody); break;
                default: BuildResearchTab(_tabBody); break;
            }
        }
        private void BuildParcelExtensionsTab(RectTransform host)
        {
            SGModUIResources kit = SGModUIResources._;
            float w = host.rect.width > 10f ? host.rect.width : (WindowWidth - (Padding * 2f));
            float h = host.rect.height > 10f ? host.rect.height : (WindowHeight - 200f);
            LotUnit? lot = _mod.ResolveTargetLot();
            RectTransform header = kit.CreatePanel(host, 0f, 0f, w, 152f, false);
            if (lot == null || lot.data == null)
            {
                kit.CreateLabel(header, "No built lots found yet. Zone & grow a lot or click any building in Census to inspect parcel extensions.", 22f, 22f, w - 44f, 60f, 26f, TextAlignmentOptions.Left, true);
                kit.CreateLabel(header, $"Citywide Extensions Upkeep: {ModUiHelpers.FormatMinorCurrency(_mod.State.GetTotalMonthlyUpkeepMinor())}/mo  |  Built Lots Scanned: {_mod.BuiltLotsScanned}", 22f, 92f, w - 44f, 40f, 24f, TextAlignmentOptions.Left, false);
                return;
            }
            int lotId = lot.data.lotIndex;
            int areaSqm = LivingBlocksMod.ComputeLotAreaSqm(lot);
            IReadOnlyList<ParcelExtensionType> installed = _mod.State.GetLotExtensions(lotId);
            ExtensionEffects fx = _mod.State.GetLotEffects(lotId);
            kit.CreateLabel(header, $"Target Parcel: Lot #{lotId} ({(EstateType)lot.data.estate})  |  Area: {areaSqm} sqm  |  Residents: {lot.data.residents}  |  Installed: {installed.Count}", 22f, 14f, w - 320f, 42f, 27f, TextAlignmentOptions.Left, false);
            kit.CreateButton(header, "Next Built Lot", w - 280f, 14f, 256f, 48f, () =>
            {
                List<LotUnit> sample = _mod.GetSampleBuiltLots(40);
                if (sample.Count > 1)
                {
                    int cur = sample.FindIndex(l => l.data != null && l.data.lotIndex == lotId);
                    LotUnit next = sample[(cur + 1) % sample.Count];
                    _mod.SelectLot(next.data.lotIndex);
                }
            }, 22f);
            kit.CreateLabel(header, $"Lot Effects: QoL {ModUiHelpers.FormatSignedBpPercent(fx.QoLBp)} | Density {ModUiHelpers.FormatSignedBpPercent(fx.DensityBonusBp)} | Walkability {ModUiHelpers.FormatSignedBpPercent(fx.WalkabilityBp)} | Power Offset {ModUiHelpers.FormatSignedBpPercent(fx.PowerOffsetBp)}", 22f, 64f, w - 44f, 36f, 23f, TextAlignmentOptions.Left, false);
            kit.CreateLabel(header, $"Citywide Extension Upkeep: {ModUiHelpers.FormatMinorCurrency(_mod.State.GetTotalMonthlyUpkeepMinor())}/mo  (Click any lot in game Census to auto-focus it)", 22f, 106f, w - 44f, 34f, 22f, TextAlignmentOptions.Left, false);
            kit.CreateScrollList(host, 0f, 168f, w, h - 176f, out RectTransform listContent, 10f);
            IReadOnlyList<ParcelExtensionDefinition> all = ParcelExtensionCatalog.All;
            for (int i = 0; i < all.Count; i++)
            {
                ParcelExtensionDefinition def = all[i];
                int existingCount = 0;
                for (int k = 0; k < installed.Count; k++)
                {
                    if (installed[k] == def.Type) existingCount++;
                }
                bool eligible = def.IsEligibleForLot(areaSqm, existingCount);
                RectTransform row = SGModUIResources.AddRow(listContent, 104f);
                kit.CreatePanel(row, 0f, 0f, w - 36f, 100f, false);
                string status = existingCount > 0 ? $"[INSTALLED x{existingCount}]" : (areaSqm < def.MinLotAreaSqm ? $"[NEED {def.MinLotAreaSqm}sqm]" : "[READY]");
                kit.CreateLabel(row, $"{def.DisplayName} ({def.Placement})  {status}", 18f, 10f, w - 420f, 36f, 25f, TextAlignmentOptions.Left, false);
                kit.CreateLabel(row, $"{def.Description} | Cost: {ModUiHelpers.FormatMinorCurrency(def.UpfrontCostMinor)} | Upkeep: {ModUiHelpers.FormatMinorCurrency(def.MonthlyUpkeepMinor)}/mo | Primary: {def.PrimaryCategory}", 18f, 50f, w - 420f, 40f, 20f, TextAlignmentOptions.Left, true);
                ParcelExtensionType extType = def.Type;
                if (eligible)
                {
                    kit.CreateButton(row, "Install", w - 360f, 22f, 150f, 54f, () => _mod.TryInstallParcelExtension(lot, extType, out _), 22f);
                }
                else
                {
                    kit.CreateLabel(row, existingCount >= def.MaxPerLot ? "Maxed" : "Too Small", w - 360f, 32f, 150f, 36f, 21f, TextAlignmentOptions.Center, false);
                }
                if (existingCount > 0)
                {
                    kit.CreateButton(row, "Remove", w - 196f, 22f, 142f, 54f, () => _mod.TryRemoveParcelExtension(lot, extType), 22f);
                }
            }
        }
        private void BuildMaturityTab(RectTransform host)
        {
            SGModUIResources kit = SGModUIResources._;
            float w = host.rect.width > 10f ? host.rect.width : (WindowWidth - (Padding * 2f));
            float h = host.rect.height > 10f ? host.rect.height : (WindowHeight - 200f);
            LotUnit? lot = _mod.ResolveTargetLot();
            RectTransform panel = kit.CreatePanel(host, 0f, 0f, w, h - 12f, false);
            float y = 22f;
            kit.CreateLabel(panel, $"Neighborhood Maturity Engine (Tier 1-5)  |  Built Lots: {_mod.BuiltLotsScanned}  |  City Avg Tier: {(_mod.CityAverageTierHundredths / 100.0).ToString("0.00", CultureInfo.InvariantCulture)}", 24f, y, w - 48f, 44f, 28f, TextAlignmentOptions.Left, false);
            y += 56f;
            if (lot == null || lot.data == null)
            {
                kit.CreateLabel(panel, "No built lot selected. Build or click a lot to inspect its 5-category desirability breakdown.", 24f, y, w - 48f, 50f, 25f, TextAlignmentOptions.Left, true);
                return;
            }
            MaturityEvaluationResult eval = _mod.EvaluateLotMaturity(lot);
            kit.CreateLabel(panel, $"Lot #{lot.data.lotIndex} ({(EstateType)lot.data.estate})  |  Current Tier: {eval.CurrentTier}  ->  Recommended Tier: {eval.RecommendedTier}  |  Composite Desirability: {ModUiHelpers.FormatBpPercent(eval.CompositeDesirabilityBp)}", 24f, y, w - 48f, 42f, 26f, TextAlignmentOptions.Left, false);
            y += 48f;
            kit.CreateLabel(panel, $"Status: {(eval.CanTierUp ? "READY TO TIER UP" : (eval.ShouldDegrade ? "AT RISK OF DEGRADING" : "STABLE"))}  |  Blocking Reason: {eval.BlockingReason}", 24f, y, w - 48f, 42f, 24f, TextAlignmentOptions.Left, true);
            y += 64f;
            kit.CreateLabel(panel, "5-Category Neighborhood Amenity Gauge (Bottleneck-Weighted)", 24f, y, w - 48f, 40f, 28f, TextAlignmentOptions.Left, false);
            y += 50f;
            AmenityCategory[] categories =
            {
                AmenityCategory.DailyNeeds,
                AmenityCategory.Mobility,
                AmenityCategory.CivicHealth,
                AmenityCategory.CultureThirdPlaces,
                AmenityCategory.EnvironmentalQuality
            };
            for (int i = 0; i < categories.Length; i++)
            {
                AmenityCategory cat = categories[i];
                int score = eval.EffectiveAmenities.GetScore(cat);
                int bars = Math.Clamp(score / 500, 0, 20);
                string gauge = new string('#', bars) + new string('-', 20 - bars);
                kit.CreateLabel(panel, $"  {cat,-22}  [{gauge}]  {ModUiHelpers.FormatBpPercent(score)}", 28f, y, w - 56f, 42f, 25f, TextAlignmentOptions.Left, false);
                y += 48f;
            }
            y += 24f;
            kit.CreateLabel(panel, "Tier Gate Reference (Distinct Category Requirements)", 24f, y, w - 48f, 38f, 26f, TextAlignmentOptions.Left, false);
            y += 46f;
            IReadOnlyList<MaturityTierGate> gates = NeighborhoodMaturityEngine.TierGates;
            for (int i = 0; i < gates.Count; i++)
            {
                MaturityTierGate g = gates[i];
                kit.CreateLabel(panel, $"  Tier {g.TargetTier}: Land Value >= {ModUiHelpers.FormatBpPercent(g.MinLandValueBp)}, >= {g.MinDistinctCategoriesPassing}/5 categories >= {ModUiHelpers.FormatBpPercent(g.CategoryThresholdBp)}, Avg >= {ModUiHelpers.FormatBpPercent(g.MinAverageAmenityBp)}, Stability >= {g.RequiredStabilityMonths}mo", 28f, y, w - 56f, 36f, 22f, TextAlignmentOptions.Left, false);
                y += 40f;
            }
        }
        private void BuildResearchTab(RectTransform host)
        {
            SGModUIResources kit = SGModUIResources._;
            float w = host.rect.width > 10f ? host.rect.width : (WindowWidth - (Padding * 2f));
            float h = host.rect.height > 10f ? host.rect.height : (WindowHeight - 200f);
            RectTransform header = kit.CreatePanel(host, 0f, 0f, w, 118f, false);
            long monthlyGain = _mod.LatestResearchTick != null ? _mod.LatestResearchTick.PointsGenerated : 0L;
            CivicTechBonuses b = _mod.LatestRdBonuses;
            kit.CreateLabel(header, $"Civic Innovation Points: {_mod.State.CivicInnovationPoints} (+{monthlyGain}/mo)  |  Unlocked Techs: {_mod.State.UnlockedTechs.Count}/12  |  Megaprojects: {_mod.State.CountCompletedMegaprojects()}/4", 22f, 14f, w - 44f, 42f, 27f, TextAlignmentOptions.Left, false);
            kit.CreateLabel(header, $"Active Bonuses: PowerEff +{b.PowerEfficiencyBp / 100}% | Recycling +{b.RecyclingBonusBp / 100}% | MaintSave +{b.MaintenanceSavingsBp / 100}% | QoL +{b.QoLBonusBp / 100}% | TaxYield +{b.TaxYieldBonusBp / 100}% | Prestige +{b.PrestigeBonusBp / 100}%", 22f, 62f, w - 44f, 40f, 22f, TextAlignmentOptions.Left, false);
            kit.CreateScrollList(host, 0f, 134f, w, h - 142f, out RectTransform listContent, 10f);
            RectTransform techHeader = SGModUIResources.AddRow(listContent, 44f);
            kit.CreateLabel(techHeader, "12 Civic Technologies", 12f, 6f, w - 48f, 36f, 26f, TextAlignmentOptions.Left, false);
            IReadOnlyList<CivicTechDefinition> techs = UniversityRdEngine.TechCatalog;
            for (int i = 0; i < techs.Count; i++)
            {
                CivicTechDefinition t = techs[i];
                bool unlocked = _mod.State.UnlockedTechs.Contains(t.Id);
                RectTransform row = SGModUIResources.AddRow(listContent, 92f);
                kit.CreatePanel(row, 0f, 0f, w - 36f, 88f, false);
                string prereq = t.Prerequisite.HasValue ? $" (Req: {UniversityRdEngine.GetTech(t.Prerequisite.Value).Name})" : string.Empty;
                kit.CreateLabel(row, $"{t.Name}{(unlocked ? " [UNLOCKED]" : "")}{prereq}", 18f, 10f, w - 260f, 34f, 24f, TextAlignmentOptions.Left, false);
                kit.CreateLabel(row, $"{t.Description} | Cost: {t.InnovationCost} IP + {ModUiHelpers.FormatMinorCurrency(t.TreasuryGrantCostMinor)}", 18f, 46f, w - 260f, 36f, 20f, TextAlignmentOptions.Left, true);
                CivicTechId techId = t.Id;
                if (!unlocked)
                {
                    kit.CreateButton(row, "Unlock", w - 220f, 18f, 168f, 52f, () => _mod.TryUnlockTech(techId, out _), 22f);
                }
            }
            RectTransform megaHeader = SGModUIResources.AddRow(listContent, 48f);
            kit.CreateLabel(megaHeader, "4 Endgame Megaprojects", 12f, 10f, w - 48f, 36f, 26f, TextAlignmentOptions.Left, false);
            IReadOnlyList<MegaprojectDefinition> megas = UniversityRdEngine.MegaprojectCatalog;
            for (int i = 0; i < megas.Count; i++)
            {
                MegaprojectDefinition m = megas[i];
                MegaprojectProgress p = _mod.State.GetOrCreateMegaprojectProgress(m.Id);
                int pct = p.GetCompletionBp(m) / 100;
                int stage = p.GetCurrentStage(m);
                RectTransform row = SGModUIResources.AddRow(listContent, 100f);
                kit.CreatePanel(row, 0f, 0f, w - 36f, 96f, false);
                kit.CreateLabel(row, $"{m.Name} ΓÇö Stage {stage}/{m.TotalStages} ({pct}%){(p.IsCompleted ? " [COMPLETE]" : "")}", 18f, 10f, w - 280f, 36f, 25f, TextAlignmentOptions.Left, false);
                kit.CreateLabel(row, $"{m.Description} | Req Tech: {UniversityRdEngine.GetTech(m.RequiredTech).Name} | Funded: {ModUiHelpers.FormatMinorCurrency(p.TreasuryContributedMinor)}/{ModUiHelpers.FormatMinorCurrency(m.TotalTreasuryCostMinor)}", 18f, 48f, w - 280f, 40f, 20f, TextAlignmentOptions.Left, true);
                MegaprojectId pid = m.Id;
                if (!p.IsCompleted)
                {
                    kit.CreateButton(row, "Fund Stage", w - 240f, 22f, 188f, 52f, () => _mod.TryContributeMegaproject(pid, out _), 22f);
                }
            }
        }
    }
}