using System;
using System.Collections.Generic;
using System.Globalization;
using Csm.Optimality.Core.Statecraft;
using Csm.Optimality.Shared;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Csm.Statecraft.Mod.UI
{
    /// <summary>
    /// Native SGModUIResources tabbed window for CSM: Statecraft:
    ///   1. Policies (6 domains x 6 policies with live stance cycling)
    ///   2. Compass & Elections (2D Political Compass, 25 Government Types, 5 Voter Blocs, 8-factor Approval, Snap Election)
    ///   3. Central Bank (Policy Rate, Monthly Money Printing, Credit Rating, Inflation, Gini, Unrest)
    ///   4. Districts (spatial polygon painter rendered with SGModDraw + local ordinance toggles)
    /// </summary>
    internal sealed class StatecraftUI : IDisposable
    {
        private enum Tab
        {
            Policies = 0,
            Parliament = 1,
            Compass = 2,
            CentralBank = 3,
            Districts = 4
        }

        private const float WindowWidth = 1760f;
        private const float WindowHeight = 1220f;
        private const float Padding = 28f;

        private readonly StatecraftMod _mod;
        private RectTransform? _windowRect;
        private RectTransform? _windowContent;
        private RectTransform? _bodyHost;
        private Button[]? _tabButtons;
        private Tab _activeTab = Tab.Policies;
        private PolicyDomain _activeDomain = PolicyDomain.FiscalAndTax;
        private string _newDistrictName = string.Empty;

        // Custom Policy Creator draft state
        private string _draftLawName = string.Empty;
        private CustomPolicyBenefitLever _draftPrimaryLever = CustomPolicyBenefitLever.Education;
        private int _draftPrimaryBp = 300;
        private bool _draftUseSecondary;
        private CustomPolicyBenefitLever _draftSecondaryLever = CustomPolicyBenefitLever.QualityOfLife;
        private int _draftSecondaryBp = 200;
        private CustomPolicyCostLever _draftCostLever = CustomPolicyCostLever.MunicipalUpkeep;

        public bool IsOpen => _windowRect != null && _windowRect.gameObject.activeSelf;

        public StatecraftUI(StatecraftMod mod)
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
                $"{ModBuildInfo.StatecraftTitle}  v{ModBuildInfo.Version}",
                WindowWidth,
                WindowHeight,
                out _windowContent,
                OnWindowClosed);

            float contentW = WindowWidth - (Padding * 2f);
            float tabW = (contentW - 48f) / 5f;
            float tabY = 18f;

            string[] tabLabels = new[] { "Policies (36)", "Parliament & Laws", "Compass & Elections", "Central Bank", "Districts" };
            _tabButtons = new Button[5];
            for (int i = 0; i < 5; i++)
            {
                int tabIndex = i;
                _tabButtons[i] = kit.CreateButton(
                    _windowContent,
                    tabLabels[i],
                    Padding + (i * (tabW + 12f)),
                    tabY,
                    tabW,
                    64f,
                    () => SelectTab((Tab)tabIndex),
                    26f);
            }

            _bodyHost = SGModUIResources.CreateContainer(
                _windowContent,
                "StatecraftBody",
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
                SGModUIResources._.SetButtonColors(_tabButtons[i], i == (int)_activeTab);
            }
        }

        private void ClearBody()
        {
            if (_bodyHost == null)
            {
                return;
            }

            for (int i = _bodyHost.childCount - 1; i >= 0; i--)
            {
                UnityEngine.Object.Destroy(_bodyHost.GetChild(i).gameObject);
            }
        }

        private void RebuildActiveTab()
        {
            if (_bodyHost == null || SGModUIResources._ == null)
            {
                return;
            }

            ClearBody();
            switch (_activeTab)
            {
                case Tab.Policies:
                    BuildPoliciesTab(_bodyHost);
                    break;
                case Tab.Parliament:
                    BuildParliamentTab(_bodyHost);
                    break;
                case Tab.Compass:
                    BuildCompassTab(_bodyHost);
                    break;
                case Tab.CentralBank:
                    BuildCentralBankTab(_bodyHost);
                    break;
                case Tab.Districts:
                    BuildDistrictsTab(_bodyHost);
                    break;
            }
        }

        private void BuildPoliciesTab(RectTransform host)
        {
            SGModUIResources kit = SGModUIResources._;
            float w = host.rect.width > 10f ? host.rect.width : (WindowWidth - (Padding * 2f));
            float h = host.rect.height > 10f ? host.rect.height : (WindowHeight - 200f);

            string[] domainNames = new[] { "Fiscal & Tax", "Housing", "Labor & Welfare", "Civil Liberties", "Energy & Climate", "Trade & Security" };
            float btnW = (w - 50f) / 6f;
            for (int i = 0; i < 6; i++)
            {
                PolicyDomain dom = (PolicyDomain)i;
                Button b = kit.CreateButton(
                    host,
                    domainNames[i],
                    i * (btnW + 10f),
                    0f,
                    btnW,
                    56f,
                    () =>
                    {
                        _activeDomain = dom;
                        RebuildActiveTab();
                    },
                    24f);
                kit.SetButtonColors(b, dom == _activeDomain);
            }

            StatecraftState state = _mod.Engine.State;
            string headerLine =
                $"Government: {PoliticalCompass.GetDisplayName(state.Compass.GovernmentType)}  |  " +
                $"Active Laws: {state.CountActiveNonNeutralPolicies()}/36  |  " +
                $"Approval: {ModUiHelpers.FormatBpPercent(state.Approval.TotalApprovalBp)}  |  " +
                $"Econ: {ModUiHelpers.FormatSignedBpPercent(state.Compass.EconomicAxisBp)}  Civil: {ModUiHelpers.FormatSignedBpPercent(state.Compass.CivilLibertiesAxisBp)}";
            kit.CreateLabel(host, headerLine, 0f, 66f, w, 46f, 26f, TextAlignmentOptions.Left, false);

            kit.CreateScrollList(host, 0f, 118f, w, h - 126f, out RectTransform listContent, 12f);

            IReadOnlyList<PolicyDefinition> policies = PolicyCatalog.GetByDomain(_activeDomain);
            for (int i = 0; i < policies.Count; i++)
            {
                PolicyDefinition policy = policies[i];
                int currentIdx = state.GetPolicyStance(policy.Id);
                if (currentIdx < 0 || currentIdx >= policy.Stances.Count) currentIdx = 0;
                PolicyStance stance = policy.Stances[currentIdx];

                RectTransform row = SGModUIResources.AddRow(listContent, 146f);
                kit.CreatePanel(row, 0f, 0f, w - 36f, 142f, false);

                kit.CreateLabel(row, $"{policy.Name}  —  Stance [{currentIdx + 1}/{policy.Stances.Count}]: {stance.Name}", 18f, 10f, w - 340f, 42f, 28f, TextAlignmentOptions.Left, false);
                kit.CreateLabel(row, $"{policy.Description} | {stance.Summary}", 18f, 52f, w - 340f, 44f, 22f, TextAlignmentOptions.Left, true);

                PolicyEffects fx = stance.Effects;
                string deltaText =
                    $"Tax {ModUiHelpers.FormatSignedBpPercent(fx.TaxRevenueBp)}  " +
                    $"Upkeep {ModUiHelpers.FormatMinorCurrency(fx.UpkeepPerCapitaMinor)}/cap  " +
                    $"ResDem {ModUiHelpers.FormatSignedBpPercent(fx.ResidentialDemandBp)}  " +
                    $"BizDem {ModUiHelpers.FormatSignedBpPercent(fx.BusinessDemandBp)}  " +
                    $"QoL {ModUiHelpers.FormatSignedBpPercent(fx.QoLBp)}  " +
                    $"Sec {ModUiHelpers.FormatSignedBpPercent(fx.SecurityBp)}  " +
                    $"Unrest {ModUiHelpers.FormatSignedBpPercent(fx.UnrestBp)}";
                kit.CreateLabel(row, deltaText, 18f, 100f, w - 340f, 34f, 21f, TextAlignmentOptions.Left, false);

                string capturedId = policy.Id;
                int nextIdx = (currentIdx + 1) % policy.Stances.Count;
                kit.CreateButton(
                    row,
                    "Cycle Stance",
                    w - 300f,
                    38f,
                    240f,
                    66f,
                    () => _mod.EnactPolicy(capturedId, nextIdx),
                    26f);
            }
        }

        private void BuildCompassTab(RectTransform host)
        {
            SGModUIResources kit = SGModUIResources._;
            float w = host.rect.width > 10f ? host.rect.width : (WindowWidth - (Padding * 2f));
            float h = host.rect.height > 10f ? host.rect.height : (WindowHeight - 200f);
            float colW = (w - 24f) * 0.5f;

            StatecraftState state = _mod.Engine.State;

            // Left panel: Political Compass, Government Type, Voter Blocs, Elections
            RectTransform left = kit.CreatePanel(host, 0f, 0f, colW, h - 12f, false);
            float y = 18f;
            kit.CreateLabel(left, "Political Compass & Regime", 20f, y, colW - 40f, 44f, 32f, TextAlignmentOptions.Left, false);
            y += 52f;

            string govName = PoliticalCompass.GetDisplayName(state.Compass.GovernmentType);
            string regimeTag = state.IsAutocracy ? "AUTOCRACY (Elections Suspended)" : "REPRESENTATIVE REGIME";
            kit.CreateLabel(left, $"Government Type: {govName}", 20f, y, colW - 40f, 40f, 28f, TextAlignmentOptions.Left, false);
            y += 44f;
            kit.CreateLabel(left, $"Constitutional Status: {regimeTag}", 20f, y, colW - 40f, 38f, 24f, TextAlignmentOptions.Left, false);
            y += 44f;
            kit.CreateLabel(
                left,
                $"Economic Axis (Planned <-> Free Market): {ModUiHelpers.FormatSignedBpPercent(state.Compass.EconomicAxisBp)}",
                20f, y, colW - 40f, 38f, 25f, TextAlignmentOptions.Left, false);
            y += 42f;
            kit.CreateLabel(
                left,
                $"Civil Liberties Axis (Authoritarian <-> Libertarian): {ModUiHelpers.FormatSignedBpPercent(state.Compass.CivilLibertiesAxisBp)}",
                20f, y, colW - 40f, 38f, 25f, TextAlignmentOptions.Left, false);
            y += 56f;

            kit.CreateLabel(left, "Electorate Voter Blocs (100.00% conserved)", 20f, y, colW - 40f, 42f, 30f, TextAlignmentOptions.Left, false);
            y += 48f;
            VoterBlocShares vb = state.VoterBlocs;
            kit.CreateLabel(left, $"  Left Progressive:   {ModUiHelpers.FormatBpPercent(vb.LeftBp)}", 20f, y, colW - 40f, 36f, 25f, TextAlignmentOptions.Left, false); y += 38f;
            kit.CreateLabel(left, $"  Center Pragmatic:   {ModUiHelpers.FormatBpPercent(vb.CenterBp)}", 20f, y, colW - 40f, 36f, 25f, TextAlignmentOptions.Left, false); y += 38f;
            kit.CreateLabel(left, $"  Right Conservative: {ModUiHelpers.FormatBpPercent(vb.RightBp)}", 20f, y, colW - 40f, 36f, 25f, TextAlignmentOptions.Left, false); y += 38f;
            kit.CreateLabel(left, $"  Libertarian:        {ModUiHelpers.FormatBpPercent(vb.LibertarianBp)}", 20f, y, colW - 40f, 36f, 25f, TextAlignmentOptions.Left, false); y += 38f;
            kit.CreateLabel(left, $"  Authoritarian:      {ModUiHelpers.FormatBpPercent(vb.AuthoritarianBp)}", 20f, y, colW - 40f, 36f, 25f, TextAlignmentOptions.Left, false); y += 56f;

            kit.CreateLabel(left, "Elections & Ruling Coalition", 20f, y, colW - 40f, 42f, 30f, TextAlignmentOptions.Left, false);
            y += 48f;
            kit.CreateLabel(left, $"Ruling Coalition: {state.RulingCoalition}", 20f, y, colW - 40f, 38f, 26f, TextAlignmentOptions.Left, false); y += 42f;
            kit.CreateLabel(left, $"Elections Held: {state.ElectionsHeld}   |   Next Election: {(state.IsAutocracy ? "Suspended" : state.MonthsUntilElection + " month(s)")}", 20f, y, colW - 40f, 38f, 25f, TextAlignmentOptions.Left, false);
            y += 58f;

            kit.CreateButton(left, "Call Snap Election Now", 20f, y, 380f, 66f, () => _mod.CallSnapElection(), 28f);

            // Right panel: 8-Factor Approval Breakdown & Recent News
            RectTransform right = kit.CreatePanel(host, colW + 24f, 0f, colW, h - 12f, false);
            float ry = 18f;
            ApprovalBreakdown app = state.Approval;
            kit.CreateLabel(right, $"Approval Breakdown — Total: {ModUiHelpers.FormatBpPercent(app.TotalApprovalBp)}", 20f, ry, colW - 40f, 44f, 32f, TextAlignmentOptions.Left, false);
            ry += 52f;
            kit.CreateLabel(right, $"Base Approval: {ModUiHelpers.FormatBpPercent(app.BaseApprovalBp)}  (Unclamped: {ModUiHelpers.FormatBpPercent(app.UnclampedTotalBp)})", 20f, ry, colW - 40f, 38f, 24f, TextAlignmentOptions.Left, false);
            ry += 44f;

            IReadOnlyList<ApprovalFactor> factors = app.GetNamedFactors();
            for (int i = 0; i < factors.Count; i++)
            {
                ApprovalFactor f = factors[i];
                kit.CreateLabel(right, $"  {f.Name}: {ModUiHelpers.FormatSignedBpPercent(f.DeltaBp)}", 20f, ry, colW - 40f, 36f, 25f, TextAlignmentOptions.Left, false);
                ry += 38f;
            }

            ry += 24f;
            kit.CreateLabel(right, "Recent Political Dispatches", 20f, ry, colW - 40f, 40f, 28f, TextAlignmentOptions.Left, false);
            ry += 44f;

            int shown = 0;
            for (int i = state.RecentNews.Count - 1; i >= 0 && shown < 5; i--, shown++)
            {
                NewsEvent ev = state.RecentNews[i];
                kit.CreateLabel(right, $"• [{ev.Year}] {ev.Title}", 20f, ry, colW - 40f, 48f, 22f, TextAlignmentOptions.Left, true);
                ry += 52f;
            }
        }

        private void BuildCentralBankTab(RectTransform host)
        {
            SGModUIResources kit = SGModUIResources._;
            float w = host.rect.width > 10f ? host.rect.width : (WindowWidth - (Padding * 2f));
            float h = host.rect.height > 10f ? host.rect.height : (WindowHeight - 200f);

            StatecraftState state = _mod.Engine.State;
            CentralBankState cb = state.CentralBank;
            int spreadBp = CentralBankState.GetBondSpreadBp(cb.CreditRating);

            RectTransform panel = kit.CreatePanel(host, 0f, 0f, w, h - 12f, false);
            float y = 24f;
            kit.CreateLabel(panel, "Central Bank, Sovereign Credit & Social Stability", 28f, y, w - 56f, 48f, 34f, TextAlignmentOptions.Left, false);
            y += 66f;

            kit.CreateLabel(
                panel,
                $"Sovereign Credit Rating: {cb.CreditRating}   |   Bond Spread: +{ModUiHelpers.FormatBpPercent(spreadBp)}/yr   |   Annualized Inflation: {ModUiHelpers.FormatBpPercent(cb.AnnualizedInflationBp)}",
                28f, y, w - 56f, 44f, 28f, TextAlignmentOptions.Left, false);
            y += 54f;

            kit.CreateLabel(
                panel,
                $"Gini Inequality Index: {(state.GiniBp / 10000.0).ToString("0.000", CultureInfo.InvariantCulture)}   |   Unrest Level: {state.UnrestLevel} ({ModUiHelpers.FormatBpPercent(state.UnrestScoreBp)})   |   Cumulative Printed: {ModUiHelpers.FormatMinorCurrency(cb.CumulativePrintedMinor)}",
                28f, y, w - 56f, 44f, 27f, TextAlignmentOptions.Left, false);
            y += 72f;

            kit.CreateLabel(panel, $"Central Bank Policy Interest Rate: {ModUiHelpers.FormatBpPercent(cb.PolicyRateBp)}  (0.00% – 15.00%)", 28f, y, w - 56f, 42f, 28f, TextAlignmentOptions.Left, false);
            y += 48f;
            kit.CreateSlider(panel, 0f, 1500f, cb.PolicyRateBp, 28f, y, 900f, val =>
            {
                _mod.SetCentralBankPolicyRate(Mathf.RoundToInt(val));
            }, wholeNumbers: true);
            y += 84f;

            long printDollars = cb.MonthlyMoneyPrintMinor / 100L;
            kit.CreateLabel(panel, $"Monthly Currency Printing: {ModUiHelpers.FormatCurrency(printDollars)} / month  ($0 – $500,000)", 28f, y, w - 56f, 42f, 28f, TextAlignmentOptions.Left, false);
            y += 48f;
            kit.CreateSlider(panel, 0f, 500000f, printDollars, 28f, y, 900f, val =>
            {
                long stepped = (long)(Mathf.Round(val / 10000f) * 10000f);
                _mod.SetMonthlyMoneyPrint(stepped * 100L);
            }, wholeNumbers: true);
            y += 96f;

            kit.CreateButton(panel, "Halt Money Printing ($0)", 28f, y, 360f, 64f, () => _mod.SetMonthlyMoneyPrint(0L), 26f);
            kit.CreateButton(panel, "Neutral Policy Rate (3.50%)", 410f, y, 380f, 64f, () => _mod.SetCentralBankPolicyRate(350), 26f);

            y += 96f;
            StatecraftTickResult? tick = _mod.LatestTickResult;
            if (tick != null)
            {
                kit.CreateLabel(
                    panel,
                    $"Latest Monthly Modifiers: Tax {ModUiHelpers.FormatSignedBpPercent(tick.TaxRevenueModifierBp)} | " +
                    $"Policy Upkeep {ModUiHelpers.FormatMinorCurrency(tick.MonthlyPolicyUpkeepMinor)} | " +
                    $"Res Demand {ModUiHelpers.FormatSignedBpPercent(tick.ResidentialDemandModifierBp)} | " +
                    $"Biz Demand {ModUiHelpers.FormatSignedBpPercent(tick.BusinessDemandModifierBp)} | " +
                    $"Mobility {ModUiHelpers.FormatSignedBpPercent(tick.SocialMobilityModifierBp)}",
                    28f, y, w - 56f, 64f, 24f, TextAlignmentOptions.Left, true);
            }
        }

        private void BuildDistrictsTab(RectTransform host)
        {
            SGModUIResources kit = SGModUIResources._;
            float w = host.rect.width > 10f ? host.rect.width : (WindowWidth - (Padding * 2f));
            float h = host.rect.height > 10f ? host.rect.height : (WindowHeight - 200f);

            kit.CreateLabel(host, "District Name:", 0f, 8f, 210f, 54f, 26f, TextAlignmentOptions.Left, false);
            kit.CreateInput(host, _newDistrictName, 216f, 4f, 380f, 58f, TMP_InputField.ContentType.Standard, s => _newDistrictName = s ?? string.Empty, false);

            if (!_mod.IsPaintingDistrict)
            {
                kit.CreateButton(host, "Paint District Polygon", 616f, 4f, 340f, 58f, () => _mod.StartDistrictPainting(), 25f);
                kit.CreateButton(host, "Quick District at Camera", 972f, 4f, 360f, 58f, () => _mod.CreateQuickDistrictAtCamera(_newDistrictName), 25f);
            }
            else
            {
                kit.CreateButton(host, $"Finish District ({_mod.DraftVertexCount} pts)", 616f, 4f, 340f, 58f, () => _mod.CommitDraftDistrict(_newDistrictName), 25f);
                kit.CreateButton(host, "Cancel Painting", 972f, 4f, 260f, 58f, () => _mod.CancelDistrictPainting(), 25f);
            }

            string painterNote = _mod.IsPaintingDistrict
                ? $"Painting active ({_mod.DraftVertexCount} vertices): Left-click terrain to place polygon corners, Right-click or press Finish."
                : $"Map Bounds: {_mod.MapInfo.WidthMeters:0}m x {_mod.MapInfo.DepthMeters:0}m ({_mod.MapInfo.TerrainsPerRow}x{_mod.MapInfo.TerrainsPerRow} tiles) — Meridian Safe.";
            kit.CreateLabel(host, painterNote, 0f, 72f, w, 42f, 23f, TextAlignmentOptions.Left, false);

            kit.CreateScrollList(host, 0f, 122f, w, h - 130f, out RectTransform listContent, 12f);

            List<DistrictDefinition> districts = _mod.Engine.State.Districts;
            if (districts.Count == 0)
            {
                RectTransform emptyRow = SGModUIResources.AddRow(listContent, 80f);
                kit.CreateLabel(emptyRow, "No spatial districts created yet. Paint a polygon on terrain or create a quick district around your camera.", 16f, 14f, w - 60f, 52f, 25f, TextAlignmentOptions.Left, true);
                return;
            }

            for (int i = 0; i < districts.Count; i++)
            {
                DistrictDefinition d = districts[i];
                DistrictOrdinances ord = d.Ordinances;
                RectTransform row = SGModUIResources.AddRow(listContent, 176f);
                kit.CreatePanel(row, 0f, 0f, w - 36f, 172f, false);

                kit.CreateLabel(row, $"{d.Name}  ({d.Polygon.Count} vertices)  |  Local Tax Surcharge: {ModUiHelpers.FormatSignedBpPercent(ord.TaxSurchargeBp)}", 18f, 10f, w - 300f, 40f, 28f, TextAlignmentOptions.Left, false);

                string capturedId = d.Id;
                kit.CreateButton(row, "Delete", w - 210f, 10f, 150f, 48f, () => _mod.RemoveDistrict(capturedId), 24f);

                kit.CreateToggle(row, "Rent Control", ord.RentControl, 18f, 60f, 340f, v => { ord.RentControl = v; _mod.NotifyDistrictOrdinancesChanged(); });
                kit.CreateToggle(row, "Historic Preservation", ord.HistoricPreservation, 380f, 60f, 380f, v => { ord.HistoricPreservation = v; _mod.NotifyDistrictOrdinancesChanged(); });
                kit.CreateToggle(row, "Special Economic Zone", ord.SpecialEconomicZone, 780f, 60f, 390f, v => { ord.SpecialEconomicZone = v; _mod.NotifyDistrictOrdinancesChanged(); });
                kit.CreateToggle(row, "Quiet Policing", ord.QuietPolicingOrdinance, 1190f, 60f, 340f, v => { ord.QuietPolicingOrdinance = v; _mod.NotifyDistrictOrdinancesChanged(); });

                kit.CreateButton(row, "Tax -1%", 18f, 114f, 170f, 46f, () =>
                {
                    ord.TaxSurchargeBp = Math.Clamp(ord.TaxSurchargeBp - 100, -1500, 2500);
                    _mod.NotifyDistrictOrdinancesChanged();
                }, 23f);
                kit.CreateButton(row, "Tax 0%", 204f, 114f, 160f, 46f, () =>
                {
                    ord.TaxSurchargeBp = 0;
                    _mod.NotifyDistrictOrdinancesChanged();
                }, 23f);
                kit.CreateButton(row, "Tax +1%", 380f, 114f, 170f, 46f, () =>
                {
                    ord.TaxSurchargeBp = Math.Clamp(ord.TaxSurchargeBp + 100, -1500, 2500);
                    _mod.NotifyDistrictOrdinancesChanged();
                }, 23f);
            }
        }

        private void BuildParliamentTab(RectTransform host)
        {
            SGModUIResources kit = SGModUIResources._;
            float w = host.rect.width > 10f ? host.rect.width : (WindowWidth - (Padding * 2f));
            float h = host.rect.height > 10f ? host.rect.height : (WindowHeight - 200f);
            float leftW = (w - 24f) * 0.44f;
            float rightW = (w - 24f) - leftW;

            StatecraftState state = _mod.Engine.State;
            ParliamentSnapshot parl = state.Parliament;

            // Left panel: 100-Seat Coalition Parliament & Snap Election
            RectTransform left = kit.CreatePanel(host, 0f, 0f, leftW, h - 12f, false);
            float y = 18f;
            kit.CreateLabel(left, "Coalition Parliament (100 Seats)", 20f, y, leftW - 40f, 44f, 32f, TextAlignmentOptions.Left, false);
            y += 50f;

            string majorityTag = parl.HasMajority ? "MAJORITY COALITION" : "MINORITY / FRACTURED";
            kit.CreateLabel(left, $"Status: {majorityTag} ({parl.RulingCoalitionSeats}/100 seats)", 20f, y, leftW - 40f, 38f, 26f, TextAlignmentOptions.Left, false);
            y += 40f;
            kit.CreateLabel(left, $"Coalition Stability: {ModUiHelpers.FormatBpPercent(parl.CoalitionStabilityBp)}  |  No-Confidence Votes: {state.NoConfidenceVotesTriggered}", 20f, y, leftW - 40f, 36f, 24f, TextAlignmentOptions.Left, false);
            y += 40f;

            string riskText = state.IsAutocracy
                ? "No-Confidence Risk: N/A (Autocracy)"
                : (parl.VoteOfNoConfidenceTriggered
                    ? "WARNING: VOTE OF NO CONFIDENCE IMMINENT (<30% Approval + Fractured Coalition)"
                    : (state.Approval.TotalApprovalBp < 3500
                        ? "No-Confidence Risk: ELEVATED (Approval below 35%)"
                        : "No-Confidence Risk: LOW"));
            kit.CreateLabel(left, riskText, 20f, y, leftW - 40f, 44f, 22f, TextAlignmentOptions.Left, true);
            y += 54f;

            kit.CreateLabel(left, "Chamber Apportionment:", 20f, y, leftW - 40f, 36f, 26f, TextAlignmentOptions.Left, false);
            y += 42f;

            IReadOnlyList<PartySeats> breakdown = parl.GetPartyBreakdown();
            for (int i = 0; i < breakdown.Count; i++)
            {
                PartySeats ps = breakdown[i];
                string badge = ps.InRulingCoalition ? "[RULING]" : "[OPPOSITION]";
                kit.CreateLabel(
                    left,
                    $"  {CoalitionParliament.GetPartyDisplayName(ps.Party)}: {ps.Seats} seats  {badge}",
                    20f, y, leftW - 40f, 36f, 24f, TextAlignmentOptions.Left, false);
                y += 38f;
            }

            y += 18f;
            CustomPolicySpec draftPreviewSpec = BuildDraftCustomPolicySpec();
            PolicySupportPreview preview = _mod.Engine.PreviewCustomPolicySupport(draftPreviewSpec);
            kit.CreateLabel(left, "Draft Law Legislative Support Preview:", 20f, y, leftW - 40f, 36f, 25f, TextAlignmentOptions.Left, false);
            y += 38f;
            kit.CreateLabel(left, $"  {preview.Summary}", 20f, y, leftW - 40f, 44f, 23f, TextAlignmentOptions.Left, true);
            y += 56f;

            kit.CreateButton(left, "Call Snap Election Now", 20f, y, 360f, 62f, () => _mod.CallSnapElection(), 26f);

            // Right panel: Capitol Custom Policy Creator (up to 8 laws)
            RectTransform right = kit.CreatePanel(host, leftW + 24f, 0f, rightW, h - 12f, false);
            float ry = 18f;
            kit.CreateLabel(right, $"Capitol Custom Policy Creator ({state.CustomPolicies.Count}/{CustomPolicyCreator.MaxCustomPolicies} Laws)", 20f, ry, rightW - 40f, 44f, 31f, TextAlignmentOptions.Left, false);
            ry += 50f;

            kit.CreateLabel(right, "Law Name:", 20f, ry + 6f, 150f, 46f, 24f, TextAlignmentOptions.Left, false);
            kit.CreateInput(right, _draftLawName, 174f, ry, rightW - 200f, 54f, TMP_InputField.ContentType.Standard, s => _draftLawName = s ?? string.Empty, false);
            ry += 66f;

            kit.CreateLabel(right, $"Primary Benefit: {CustomPolicyCreator.GetBenefitLabel(_draftPrimaryLever)} (+{ModUiHelpers.FormatBpPercent(_draftPrimaryBp)})", 20f, ry + 8f, 470f, 42f, 23f, TextAlignmentOptions.Left, false);
            kit.CreateButton(right, "Cycle Benefit", 500f, ry, 180f, 48f, () =>
            {
                _draftPrimaryLever = (CustomPolicyBenefitLever)(((int)_draftPrimaryLever + 1) % 6);
                if (_draftUseSecondary && _draftSecondaryLever == _draftPrimaryLever)
                {
                    _draftSecondaryLever = (CustomPolicyBenefitLever)(((int)_draftSecondaryLever + 1) % 6);
                }

                RebuildActiveTab();
            }, 21f);
            kit.CreateButton(right, "-1%", 692f, ry, 84f, 48f, () =>
            {
                _draftPrimaryBp = Math.Clamp(_draftPrimaryBp - 100, CustomPolicyCreator.MinBenefitBp, CustomPolicyCreator.MaxPrimaryBenefitBp);
                RebuildActiveTab();
            }, 21f);
            kit.CreateButton(right, "+1%", 786f, ry, 84f, 48f, () =>
            {
                _draftPrimaryBp = Math.Clamp(_draftPrimaryBp + 100, CustomPolicyCreator.MinBenefitBp, CustomPolicyCreator.MaxPrimaryBenefitBp);
                RebuildActiveTab();
            }, 21f);
            ry += 58f;

            string secLabel = _draftUseSecondary
                ? $"Secondary Benefit: {CustomPolicyCreator.GetBenefitLabel(_draftSecondaryLever)} (+{ModUiHelpers.FormatBpPercent(_draftSecondaryBp)})"
                : "Secondary Benefit: None (Optional)";
            kit.CreateLabel(right, secLabel, 20f, ry + 8f, 470f, 42f, 23f, TextAlignmentOptions.Left, false);
            kit.CreateButton(right, _draftUseSecondary ? "Remove 2nd" : "Add 2nd", 500f, ry, 180f, 48f, () =>
            {
                _draftUseSecondary = !_draftUseSecondary;
                if (_draftUseSecondary && _draftSecondaryLever == _draftPrimaryLever)
                {
                    _draftSecondaryLever = (CustomPolicyBenefitLever)(((int)_draftPrimaryLever + 1) % 6);
                }

                RebuildActiveTab();
            }, 21f);
            if (_draftUseSecondary)
            {
                kit.CreateButton(right, "Cycle 2nd", 692f, ry, 178f, 48f, () =>
                {
                    _draftSecondaryLever = (CustomPolicyBenefitLever)(((int)_draftSecondaryLever + 1) % 6);
                    if (_draftSecondaryLever == _draftPrimaryLever)
                    {
                        _draftSecondaryLever = (CustomPolicyBenefitLever)(((int)_draftSecondaryLever + 1) % 6);
                    }

                    RebuildActiveTab();
                }, 21f);
            }

            ry += 58f;

            int draftTotalBenefit = _draftPrimaryBp + (_draftUseSecondary ? _draftSecondaryBp : 0);
            int requiredCostBp = CustomPolicyCreator.ComputeMinimumRequiredCostBp(draftTotalBenefit);
            kit.CreateLabel(right, $"Mandatory Cost: {CustomPolicyCreator.GetCostLabel(_draftCostLever)} ({ModUiHelpers.FormatBpPercent(requiredCostBp)})", 20f, ry + 8f, 470f, 42f, 23f, TextAlignmentOptions.Left, false);
            kit.CreateButton(right, "Cycle Cost", 500f, ry, 180f, 48f, () =>
            {
                _draftCostLever = (CustomPolicyCostLever)(((int)_draftCostLever + 1) % 3);
                RebuildActiveTab();
            }, 21f);
            kit.CreateButton(right, "Enact Custom Law", 692f, ry, 230f, 48f, () =>
            {
                CustomPolicySpec spec = BuildDraftCustomPolicySpec();
                if (_mod.TryAddCustomPolicy(spec, out _))
                {
                    _draftLawName = string.Empty;
                }
            }, 22f);
            ry += 62f;

            kit.CreateScrollList(right, 16f, ry, rightW - 32f, (h - 28f) - ry, out RectTransform lawList, 10f);
            if (state.CustomPolicies.Count == 0)
            {
                RectTransform empty = SGModUIResources.AddRow(lawList, 72f);
                kit.CreateLabel(empty, "No custom Capitol laws enacted yet. Configure 1-2 benefits + mandatory balancing cost above.", 12f, 10f, rightW - 72f, 52f, 22f, TextAlignmentOptions.Left, true);
                return;
            }

            for (int i = 0; i < state.CustomPolicies.Count; i++)
            {
                CustomPolicySpec law = state.CustomPolicies[i];
                RectTransform row = SGModUIResources.AddRow(lawList, 114f);
                kit.CreatePanel(row, 0f, 0f, rightW - 60f, 110f, false);

                string statusTag = law.Enabled ? "[ACTIVE]" : "[SUSPENDED]";
                kit.CreateLabel(row, $"{law.Name}  {statusTag}", 14f, 8f, rightW - 340f, 36f, 24f, TextAlignmentOptions.Left, false);
                string secSummary = law.SecondaryBenefit.HasValue
                    ? $" + {CustomPolicyCreator.GetBenefitLabel(law.SecondaryBenefit.Value)} (+{ModUiHelpers.FormatBpPercent(law.SecondaryBenefitBp)})"
                    : string.Empty;
                kit.CreateLabel(
                    row,
                    $"Benefits: {CustomPolicyCreator.GetBenefitLabel(law.PrimaryBenefit)} (+{ModUiHelpers.FormatBpPercent(law.PrimaryBenefitBp)}){secSummary}  |  Cost: {CustomPolicyCreator.GetCostLabel(law.CostLever)} ({ModUiHelpers.FormatBpPercent(law.CostMagnitudeBp)})",
                    14f, 48f, rightW - 340f, 54f, 20f, TextAlignmentOptions.Left, true);

                string capturedLawId = law.Id;
                bool nextEnabled = !law.Enabled;
                kit.CreateButton(row, law.Enabled ? "Suspend" : "Enable", rightW - 300f, 30f, 120f, 48f, () => _mod.SetCustomPolicyEnabled(capturedLawId, nextEnabled), 21f);
                kit.CreateButton(row, "Repeal", rightW - 170f, 30f, 105f, 48f, () => _mod.RemoveCustomPolicy(capturedLawId), 21f);
            }
        }

        private CustomPolicySpec BuildDraftCustomPolicySpec()
        {
            string trimmedName = string.IsNullOrWhiteSpace(_draftLawName)
                ? $"Civic Act #{_mod.Engine.State.CustomPolicies.Count + 1}"
                : _draftLawName.Trim();
            if (trimmedName.Length > CustomPolicyCreator.MaxNameLength)
            {
                trimmedName = trimmedName.Substring(0, CustomPolicyCreator.MaxNameLength);
            }

            int secBp = _draftUseSecondary ? Math.Min(_draftSecondaryBp, CustomPolicyCreator.MaxTotalBenefitBp - _draftPrimaryBp) : 0;
            CustomPolicyBenefitLever? secOpt = (_draftUseSecondary && secBp >= CustomPolicyCreator.MinBenefitBp)
                ? (CustomPolicyBenefitLever?)_draftSecondaryLever
                : null;
            if (!secOpt.HasValue)
            {
                secBp = 0;
            }

            int totalBenefit = _draftPrimaryBp + secBp;
            int costBp = CustomPolicyCreator.ComputeMinimumRequiredCostBp(totalBenefit);
            string id = $"custom_{_mod.Engine.State.CustomPolicies.Count + 1}_{_mod.Engine.State.LastMonthIndex}";

            return new CustomPolicySpec(
                id: id,
                name: trimmedName,
                primaryBenefit: _draftPrimaryLever,
                primaryBenefitBp: _draftPrimaryBp,
                secondaryBenefit: secOpt,
                secondaryBenefitBp: secBp,
                costLever: _draftCostLever,
                costMagnitudeBp: costBp,
                enabled: true);
        }
    }
}
