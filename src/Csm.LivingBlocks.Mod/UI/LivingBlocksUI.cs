using System;
using System.Collections.Generic;
using System.Globalization;
using Csm.Optimality.Core.LivingBlocks;
using Csm.Optimality.Core.Placemaker;
using Csm.Optimality.Shared;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Csm.LivingBlocks.Mod.UI
{
    /// <summary>
    /// Native SGModUIResources 3-tab window for Mod 3 (CSM: District Placemaker &amp; Platter):
    /// 1. District Subdivider
    /// 2. Block Platter Stamp
    /// 3. Batch Style Painter
    /// </summary>
    internal sealed class LivingBlocksUI : IDisposable
    {
        private const float WindowWidth = 1560f;
        private const float WindowHeight = 1040f;
        private const float Padding = 24f;

        private readonly LivingBlocksMod _mod;
        private RectTransform? _window;
        private RectTransform? _tabBody;
        private readonly List<Button> _tabButtons = new List<Button>();
        private int _activeTab;

        // Interactive form state
        private string _planNameInput = string.Empty;
        private string _templateNameInput = string.Empty;
        private string _ruleNameInput = string.Empty;
        private int _selectedStyleIndex;
        private int _paintPaletteIndex;
        private int _paintSwatchIndex = -1; // -1 = deterministic hash per lot
        private int _paintMinFloors = 3;
        private int _paintMaxFloors = 8;
        private bool _paintLowWealth = true;
        private bool _paintMidWealth = true;
        private bool _paintHighWealth = true;
        private bool _paintResidential = true;
        private bool _paintCommercial = true;
        private bool _paintOffice = true;
        private bool _paintIndustrial;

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
            _window = kit.CreateWindow(LivingBlocksMod.ModTitle, WindowWidth, WindowHeight, out RectTransform content, OnWindowClosed);

            string[] tabs = { "District Subdivider", "Block Platter Stamp", "Batch Style Painter" };
            _tabButtons.Clear();
            float tabW = (WindowWidth - (Padding * 2f) - 24f) / tabs.Length;
            for (int i = 0; i < tabs.Length; i++)
            {
                int idx = i;
                Button btn = kit.CreateButton(content, tabs[i], Padding + (i * (tabW + 12f)), 14f, tabW, 56f, () => SelectTab(idx), 25f);
                _tabButtons.Add(btn);
            }

            _tabBody = SGModUIResources.CreateContainer(content, "PlacemakerTabBody", Padding, 84f, WindowWidth - (Padding * 2f), WindowHeight - 170f);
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
                case 0: BuildDistrictSubdividerTab(_tabBody); break;
                case 1: BuildBlockPlatterStampTab(_tabBody); break;
                default: BuildBatchStylePainterTab(_tabBody); break;
            }
        }

        private void BuildDistrictSubdividerTab(RectTransform host)
        {
            SGModUIResources kit = SGModUIResources._;
            float w = host.rect.width > 10f ? host.rect.width : (WindowWidth - (Padding * 2f));
            float h = host.rect.height > 10f ? host.rect.height : (WindowHeight - 200f);

            // Top Action Bar
            RectTransform topPanel = kit.CreatePanel(host, 0f, 0f, w, 132f, false);
            string paintState = _mod.IsPaintingDistrict
                ? $"PAINTING ({_mod.DraftVertexCount} vertices - LMB add, RMB preview)"
                : (_mod.DraftVertexCount >= 3 ? $"District Polygon Ready ({_mod.DraftVertexCount} vertices)" : "No active district polygon");
            kit.CreateLabel(topPanel, $"District Canvas: {paintState}  |  Committed Plans: {_mod.State.DistrictPlans.Count}", 20f, 12f, w - 40f, 34f, 24f, TextAlignmentOptions.Left, false);

            kit.CreateInput(topPanel, string.IsNullOrEmpty(_planNameInput) ? "Plan Name (optional)" : _planNameInput, 20f, 56f, 280f, 54f, TMP_InputField.ContentType.Standard, s => _planNameInput = s ?? string.Empty, false);
            kit.CreateButton(topPanel, _mod.IsPaintingDistrict ? "Restart Paint" : "Paint Polygon", 316f, 56f, 210f, 54f, () => _mod.StartDistrictPainting(), 22f);
            kit.CreateButton(topPanel, "Quick Block @ Cam", 538f, 56f, 236f, 54f, () => _mod.CreateQuickBlockAtCamera(110), 22f);
            kit.CreateButton(topPanel, "Preview Split", 786f, 56f, 196f, 54f, () => _mod.PreviewCurrentDistrict(), 22f);
            kit.CreateButton(topPanel, "Commit Plan", 994f, 56f, 196f, 54f, () => _mod.CommitLatestPreview(_planNameInput, out _), 22f);
            kit.CreateButton(topPanel, "Cancel", 1202f, 56f, 136f, 54f, () => _mod.CancelDistrictPainting(), 22f);

            // 7 Platter Presets Selector Strip
            RectTransform presetStrip = kit.CreatePanel(host, 0f, 144f, w, 178f, false);
            kit.CreateLabel(presetStrip, $"Urban Platter Preset (7): {_mod.ActivePreset.Name}  |  Style Tag: {(string.IsNullOrEmpty(_mod.ActivePreset.BuildingStyleTag) ? "Vanilla" : _mod.ActivePreset.BuildingStyleTag)}", 20f, 10f, w - 40f, 34f, 23f, TextAlignmentOptions.Left, false);

            IReadOnlyList<PlatterPreset> presets = PlatterPresetCatalog.All;
            float btnW = (w - 40f - (6f * 10f)) / 7f;
            string[] shortLabels = { "Euro Block", "NA Suburb", "East Asia", "Mixed Ave", "Civic Plaza", "Industrial", "Custom" };
            for (int i = 0; i < presets.Count; i++)
            {
                PlatterPresetKind kind = presets[i].Kind;
                Button pb = kit.CreateButton(presetStrip, shortLabels[i], 20f + (i * (btnW + 10f)), 50f, btnW, 48f, () => _mod.SelectPreset(kind), 20f);
                kit.SetButtonColors(pb, _mod.ActivePreset.Kind == kind);
            }

            // Preset parameter tuning row
            PlatterPreset ap = _mod.ActivePreset;
            kit.CreateLabel(presetStrip, $"Frontage: {ap.MinFrontageM}-{ap.MaxFrontageM}m  |  Depth: {ap.PlotDepthM}m  |  Alley: {ap.AlleyWidthM}m  |  Courtyard: {ap.CourtyardRatioBp / 100}%  |  Floors: {ap.MinFloors}-{ap.MaxFloors}", 20f, 106f, 760f, 32f, 21f, TextAlignmentOptions.Left, false);
            kit.CreateLabel(presetStrip, ap.Description, 20f, 138f, w - 40f, 32f, 19f, TextAlignmentOptions.Left, false);

            kit.CreateButton(presetStrip, "Frontage -/+", 790f, 104f, 172f, 36f, () =>
            {
                ap.MinFrontageM = ap.MinFrontageM >= 28 ? 12 : ap.MinFrontageM + 4;
                ap.MaxFrontageM = Math.Max(ap.MinFrontageM + 6, ap.MaxFrontageM);
                if (_mod.DraftVertexCount >= 3) _mod.PreviewCurrentDistrict(); else RefreshIfOpen();
            }, 19f);
            kit.CreateButton(presetStrip, "Depth -/+", 974f, 104f, 152f, 36f, () =>
            {
                ap.PlotDepthM = ap.PlotDepthM >= 44 ? 16 : ap.PlotDepthM + 4;
                if (_mod.DraftVertexCount >= 3) _mod.PreviewCurrentDistrict(); else RefreshIfOpen();
            }, 19f);
            kit.CreateButton(presetStrip, "Court +5%", 1138f, 104f, 152f, 36f, () =>
            {
                ap.CourtyardRatioBp = ap.CourtyardRatioBp >= 3500 ? 0 : ap.CourtyardRatioBp + 500;
                if (_mod.DraftVertexCount >= 3) _mod.PreviewCurrentDistrict(); else RefreshIfOpen();
            }, 19f);
            kit.CreateButton(presetStrip, "MaxF +2", 1302f, 104f, 150f, 36f, () =>
            {
                ap.MaxFloors = ap.MaxFloors >= 28 ? Math.Max(ap.MinFloors, (byte)3) : (byte)Math.Min(60, ap.MaxFloors + 2);
                if (_mod.DraftVertexCount >= 3) _mod.PreviewCurrentDistrict(); else RefreshIfOpen();
            }, 19f);

            // Preview Summary Bar
            RectTransform summaryPanel = kit.CreatePanel(host, 0f, 334f, w, 92f, false);
            DistrictSubdivisionResult? prev = _mod.LatestSubdivisionPreview;
            if (prev == null)
            {
                kit.CreateLabel(summaryPanel, "No live preview yet. Click 'Quick Block @ Cam' or 'Paint Polygon' to subdivide over real SGModEdit roads & terrain.", 20f, 24f, w - 40f, 44f, 23f, TextAlignmentOptions.Left, true);
            }
            else
            {
                DistrictSubdivisionSummary s = prev.Summary;
                kit.CreateLabel(summaryPanel, $"Live Preview: {s.TotalParcels} Buildable Parcels  |  {s.CourtyardCount} Courtyards  |  {s.AlleyCount} Alleys  |  Rejected (Terrain: {s.RejectedByTerrainCount}, Overlap: {s.RejectedByOverlapCount})", 20f, 12f, w - 40f, 34f, 23f, TextAlignmentOptions.Left, false);
                kit.CreateLabel(summaryPanel, $"Buildable Area: {s.TotalBuildableAreaSqm} sqm  |  Open Space: {s.TotalOpenSpaceAreaSqm} sqm ({ModUiHelpers.FormatBpPercent(s.GreenSpaceRatioBp)})  |  Est. Pop: {s.EstimatedResidents}  |  Est. Jobs: {s.EstimatedJobs}", 20f, 48f, w - 40f, 34f, 22f, TextAlignmentOptions.Left, false);
            }

            // Committed District Plans List
            kit.CreateScrollList(host, 0f, 438f, w, h - 446f, out RectTransform listContent, 10f);
            RectTransform listHeader = SGModUIResources.AddRow(listContent, 40f);
            kit.CreateLabel(listHeader, $"Committed District Plans ({_mod.State.DistrictPlans.Count})", 12f, 4f, w - 48f, 32f, 24f, TextAlignmentOptions.Left, false);

            if (_mod.State.DistrictPlans.Count == 0)
            {
                RectTransform emptyRow = SGModUIResources.AddRow(listContent, 60f);
                kit.CreateLabel(emptyRow, "No committed district plans yet. Preview a block subdivision and click 'Commit Plan'.", 18f, 14f, w - 60f, 36f, 21f, TextAlignmentOptions.Left, false);
                return;
            }

            for (int i = _mod.State.DistrictPlans.Count - 1; i >= 0; i--)
            {
                SavedDistrictPlan pl = _mod.State.DistrictPlans[i];
                RectTransform row = SGModUIResources.AddRow(listContent, 88f);
                kit.CreatePanel(row, 0f, 0f, w - 36f, 84f, false);
                kit.CreateLabel(row, $"{pl.Name} [{pl.PresetKind}]  |  Parcels: {pl.CommittedParcelCount}  |  Courtyards: {pl.CommittedCourtyardCount}  |  Green: {ModUiHelpers.FormatBpPercent(pl.GreenSpaceRatioBp)}", 18f, 10f, w - 240f, 34f, 23f, TextAlignmentOptions.Left, false);
                kit.CreateLabel(row, $"Style: {(string.IsNullOrEmpty(pl.BuildingStyleId) ? "Vanilla" : pl.BuildingStyleId)}  |  Est. Residents: {pl.EstimatedResidents}  |  Est. Jobs: {pl.EstimatedJobs}", 18f, 46f, w - 240f, 32f, 20f, TextAlignmentOptions.Left, false);
                string pid = pl.PlanId;
                kit.CreateButton(row, "Delete", w - 196f, 18f, 144f, 48f, () => _mod.DeleteDistrictPlan(pid), 21f);
            }
        }

        private void BuildBlockPlatterStampTab(RectTransform host)
        {
            SGModUIResources kit = SGModUIResources._;
            float w = host.rect.width > 10f ? host.rect.width : (WindowWidth - (Padding * 2f));
            float h = host.rect.height > 10f ? host.rect.height : (WindowHeight - 200f);

            RectTransform topPanel = kit.CreatePanel(host, 0f, 0f, w, 198f, false);
            kit.CreateLabel(topPanel, "Block Platter Capture, Rotation & World-Space Stamping", 20f, 12f, w - 40f, 34f, 25f, TextAlignmentOptions.Left, false);

            kit.CreateInput(topPanel, string.IsNullOrEmpty(_templateNameInput) ? "Template Name (optional)" : _templateNameInput, 20f, 54f, 300f, 52f, TMP_InputField.ContentType.Standard, s => _templateNameInput = s ?? string.Empty, false);
            kit.CreateButton(topPanel, "Capture @ Camera (180m)", 336f, 54f, 280f, 52f, () => _mod.CapturePlatterFromRegion(_templateNameInput, useCurrentDistrictOrCameraRadius: false), 22f);
            kit.CreateButton(topPanel, "Capture District Poly", 628f, 54f, 252f, 52f, () => _mod.CapturePlatterFromRegion(_templateNameInput, useCurrentDistrictOrCameraRadius: true), 22f);
            kit.CreateButton(topPanel, "Preview Stamp @ Cam", 892f, 54f, 256f, 52f, () => _mod.PreviewTemplateStampAtCamera(), 22f);
            kit.CreateButton(topPanel, "Commit Stamp", 1160f, 54f, 200f, 52f, () => _mod.CommitLatestStamp(out _), 22f);

            // Rotation controls
            PlatterTemplate? sel = _mod.GetSelectedTemplate();
            string selLabel = sel != null
                ? $"Selected: {sel.Name} ({sel.Lots.Count} lots, {sel.BoundingWidthM}x{sel.BoundingDepthM}m)"
                : "Selected: None";
            kit.CreateLabel(topPanel, $"{selLabel}  |  Stamp Rotation: {_mod.StampRotationDeg} deg", 20f, 118f, 760f, 34f, 22f, TextAlignmentOptions.Left, false);

            int[] rotPresets = { 0, 90, 180, 270 };
            for (int i = 0; i < rotPresets.Length; i++)
            {
                int deg = rotPresets[i];
                Button rb = kit.CreateButton(topPanel, $"{deg} deg", 790f + (i * 116f), 114f, 106f, 42f, () =>
                {
                    _mod.StampRotationDeg = deg;
                    if (sel != null) _mod.PreviewTemplateStampAtCamera(); else RefreshIfOpen();
                }, 20f);
                kit.SetButtonColors(rb, _mod.StampRotationDeg == deg);
            }
            kit.CreateButton(topPanel, "+15 deg", 1258f, 114f, 118f, 42f, () =>
            {
                _mod.StampRotationDeg = IntMath.NormalizeDegrees(_mod.StampRotationDeg + 15);
                if (sel != null) _mod.PreviewTemplateStampAtCamera(); else RefreshIfOpen();
            }, 20f);

            DistrictSubdivisionResult? sp = _mod.LatestStampPreview;
            string stampStatus = sp != null
                ? $"Live Stamp Preview: {sp.Summary.TotalParcels} viable parcels | Terrain Rejected: {sp.Summary.RejectedByTerrainCount} | Overlap Rejected: {sp.Summary.RejectedByOverlapCount}"
                : "Click 'Preview Stamp @ Cam' to render SGModDraw footprint over live terrain.";
            kit.CreateLabel(topPanel, stampStatus, 20f, 160f, w - 40f, 30f, 20f, TextAlignmentOptions.Left, false);

            // Saved Platter Templates List
            kit.CreateScrollList(host, 0f, 210f, w, h - 218f, out RectTransform listContent, 10f);
            RectTransform listHeader = SGModUIResources.AddRow(listContent, 40f);
            kit.CreateLabel(listHeader, $"Saved Platter Templates ({_mod.State.SavedTemplates.Count})", 12f, 4f, w - 48f, 32f, 24f, TextAlignmentOptions.Left, false);

            if (_mod.State.SavedTemplates.Count == 0)
            {
                RectTransform emptyRow = SGModUIResources.AddRow(listContent, 64f);
                kit.CreateLabel(emptyRow, "No block platters captured yet. Position camera over a built block and click 'Capture @ Camera (180m)'.", 18f, 16f, w - 60f, 36f, 21f, TextAlignmentOptions.Left, false);
                return;
            }

            for (int i = 0; i < _mod.State.SavedTemplates.Count; i++)
            {
                PlatterTemplate tpl = _mod.State.SavedTemplates[i];
                bool isSel = sel != null && string.Equals(sel.Id, tpl.Id, StringComparison.OrdinalIgnoreCase);
                RectTransform row = SGModUIResources.AddRow(listContent, 92f);
                kit.CreatePanel(row, 0f, 0f, w - 36f, 88f, false);
                kit.CreateLabel(row, $"{tpl.Name}{(isSel ? " [SELECTED]" : "")}  |  Lots: {tpl.Lots.Count}  |  Footprint: {tpl.BoundingWidthM}x{tpl.BoundingDepthM}m", 18f, 10f, w - 380f, 34f, 23f, TextAlignmentOptions.Left, false);
                string firstStyle = tpl.Lots.Count > 0 && !string.IsNullOrEmpty(tpl.Lots[0].BuildingStyleId)
                    ? tpl.Lots[0].BuildingStyleId
                    : "Vanilla";
                kit.CreateLabel(row, $"Primary Style: {firstStyle}  |  ID: {tpl.Id}", 18f, 48f, w - 380f, 32f, 20f, TextAlignmentOptions.Left, false);

                string tid = tpl.Id;
                Button sb = kit.CreateButton(row, isSel ? "Preview" : "Select", w - 344f, 20f, 148f, 48f, () =>
                {
                    _mod.SelectedTemplateId = tid;
                    _mod.PreviewTemplateStampAtCamera();
                }, 21f);
                kit.SetButtonColors(sb, isSel);
                kit.CreateButton(row, "Delete", w - 182f, 20f, 134f, 48f, () => _mod.DeleteTemplate(tid), 21f);
            }
        }

        private void BuildBatchStylePainterTab(RectTransform host)
        {
            SGModUIResources kit = SGModUIResources._;
            float w = host.rect.width > 10f ? host.rect.width : (WindowWidth - (Padding * 2f));
            float h = host.rect.height > 10f ? host.rect.height : (WindowHeight - 200f);

            List<string> styleIds = _mod.DiscoverBuildingStyleIds();
            _selectedStyleIndex = Math.Clamp(_selectedStyleIndex, 0, Math.Max(0, styleIds.Count - 1));
            string chosenStyleId = styleIds.Count > 0 ? styleIds[_selectedStyleIndex] : string.Empty;
            string styleDisplay = string.IsNullOrEmpty(chosenStyleId) ? "Vanilla Default" : chosenStyleId;

            DistrictMaturitySummary maturity = _mod.RefreshDistrictMaturitySummary(_mod.DraftPolygon);

            RectTransform topPanel = kit.CreatePanel(host, 0f, 0f, w, 294f, false);
            kit.CreateLabel(topPanel, $"Batch Neighborhood Building Style & Height Painter  |  Available Styles: {styleIds.Count}", 20f, 10f, w - 40f, 34f, 24f, TextAlignmentOptions.Left, false);
            kit.CreateLabel(topPanel, $"Read-Only Maturity Index (5-Cat): {maturity.LotCount} built lots  |  Avg Tier: {(maturity.AverageTierHundredths / 100.0).ToString("0.00", CultureInfo.InvariantCulture)}  |  Avg Score: {ModUiHelpers.FormatBpPercent(maturity.AverageCompositeBp)}  |  Weakest: {maturity.WeakestCategory}", 20f, 44f, w - 40f, 30f, 20f, TextAlignmentOptions.Left, false);

            kit.CreateInput(topPanel, string.IsNullOrEmpty(_ruleNameInput) ? "Style Rule Name" : _ruleNameInput, 20f, 82f, 280f, 50f, TMP_InputField.ContentType.Standard, s => _ruleNameInput = s ?? string.Empty, false);
            kit.CreateLabel(topPanel, $"Building Style: {styleDisplay}", 316f, 88f, 540f, 38f, 22f, TextAlignmentOptions.Left, false);
            kit.CreateButton(topPanel, "Prev Style", 868f, 82f, 146f, 50f, () =>
            {
                _selectedStyleIndex = (_selectedStyleIndex - 1 + styleIds.Count) % styleIds.Count;
                RefreshIfOpen();
            }, 20f);
            kit.CreateButton(topPanel, "Next Style", 1024f, 82f, 146f, 50f, () =>
            {
                _selectedStyleIndex = (_selectedStyleIndex + 1) % styleIds.Count;
                RefreshIfOpen();
            }, 20f);
            kit.CreateButton(topPanel, "AutoGate: " + (_mod.Settings.EnableMaturityStyleGate ? "ON" : "OFF"), 1184f, 82f, 180f, 50f, () =>
            {
                _mod.Settings.EnableMaturityStyleGate = !_mod.Settings.EnableMaturityStyleGate;
                SGModSettings.Save(_mod, _mod.Settings);
                RefreshIfOpen();
            }, 20f);

            // Height & Palette controls
            kit.CreateLabel(topPanel, $"Palette: {_paintPaletteIndex}  |  Swatch: {(_paintSwatchIndex < 0 ? "Auto" : _paintSwatchIndex.ToString(CultureInfo.InvariantCulture))}  |  Floors: {_paintMinFloors}..{_paintMaxFloors}", 20f, 144f, 520f, 34f, 21f, TextAlignmentOptions.Left, false);
            kit.CreateButton(topPanel, "Pal -/+", 548f, 138f, 120f, 44f, () =>
            {
                _paintPaletteIndex = _paintPaletteIndex >= 7 ? -1 : _paintPaletteIndex + 1;
                RefreshIfOpen();
            }, 19f);
            kit.CreateButton(topPanel, "Swatch -/+", 678f, 138f, 140f, 44f, () =>
            {
                _paintSwatchIndex = _paintSwatchIndex >= 7 ? -1 : _paintSwatchIndex + 1;
                RefreshIfOpen();
            }, 19f);
            kit.CreateButton(topPanel, "MinF +1", 828f, 138f, 120f, 44f, () =>
            {
                _paintMinFloors = _paintMinFloors >= 16 ? 1 : _paintMinFloors + 1;
                _paintMaxFloors = Math.Max(_paintMinFloors, _paintMaxFloors);
                RefreshIfOpen();
            }, 19f);
            kit.CreateButton(topPanel, "MaxF +2", 958f, 138f, 120f, 44f, () =>
            {
                _paintMaxFloors = _paintMaxFloors >= 32 ? _paintMinFloors : _paintMaxFloors + 2;
                RefreshIfOpen();
            }, 19f);

            // Filter toggles
            kit.CreateToggle(topPanel, "Res", _paintResidential, 20f, 192f, 120f, v => _paintResidential = v);
            kit.CreateToggle(topPanel, "Retail", _paintCommercial, 146f, 192f, 130f, v => _paintCommercial = v);
            kit.CreateToggle(topPanel, "Office", _paintOffice, 282f, 192f, 130f, v => _paintOffice = v);
            kit.CreateToggle(topPanel, "Ind", _paintIndustrial, 418f, 192f, 110f, v => _paintIndustrial = v);
            kit.CreateToggle(topPanel, "Low$", _paintLowWealth, 548f, 192f, 120f, v => _paintLowWealth = v);
            kit.CreateToggle(topPanel, "Mid$", _paintMidWealth, 678f, 192f, 120f, v => _paintMidWealth = v);
            kit.CreateToggle(topPanel, "High$", _paintHighWealth, 808f, 192f, 130f, v => _paintHighWealth = v);

            // Paint Actions
            bool hasDistrictPoly = _mod.DraftVertexCount >= 3;
            kit.CreateButton(topPanel, hasDistrictPoly ? "Paint District Polygon" : "Paint (Need Poly)", 20f, 236f, 300f, 48f, () =>
            {
                if (_mod.DraftVertexCount < 3)
                {
                    SGModAPI.Notify("[Placemaker] Create a district polygon in Tab 1 first, or use 'Paint Citywide'.", 4f);
                    return;
                }

                ApplyUiStyleRule(chosenStyleId, _mod.DraftPolygon);
            }, 21f);
            kit.CreateButton(topPanel, "Paint Citywide Matching Lots", 336f, 236f, 340f, 48f, () =>
            {
                ApplyUiStyleRule(chosenStyleId, Array.Empty<IntPoint2>());
            }, 21f);

            // Active Style Rules List
            kit.CreateScrollList(host, 0f, 306f, w, h - 314f, out RectTransform listContent, 10f);
            RectTransform listHeader = SGModUIResources.AddRow(listContent, 40f);
            kit.CreateLabel(listHeader, $"Active Neighborhood Style Rules ({_mod.State.StyleRules.Count})", 12f, 4f, w - 48f, 32f, 24f, TextAlignmentOptions.Left, false);

            if (_mod.State.StyleRules.Count == 0)
            {
                RectTransform emptyRow = SGModUIResources.AddRow(listContent, 64f);
                kit.CreateLabel(emptyRow, "No active style rules yet. Choose a Building Style above and paint a district or citywide.", 18f, 16f, w - 60f, 36f, 21f, TextAlignmentOptions.Left, false);
                return;
            }

            for (int i = _mod.State.StyleRules.Count - 1; i >= 0; i--)
            {
                NeighborhoodStyleRule r = _mod.State.StyleRules[i];
                RectTransform row = SGModUIResources.AddRow(listContent, 92f);
                kit.CreatePanel(row, 0f, 0f, w - 36f, 88f, false);
                string scope = r.DistrictPolygon.Count >= 3 ? $"Polygon ({r.DistrictPolygon.Count}v)" : "Citywide";
                string styleTxt = string.IsNullOrEmpty(r.BuildingStyleId) ? "Vanilla" : r.BuildingStyleId;
                kit.CreateLabel(row, $"{r.Name} [{scope}]  |  Style: {styleTxt}  |  Floors: {r.MinFloors}-{r.MaxFloors}  |  Pal: {r.ColorPaletteIndex}", 18f, 10f, w - 380f, 34f, 23f, TextAlignmentOptions.Left, false);
                kit.CreateLabel(row, $"Targets: {(r.ApplyToResidential ? "Res " : "")}{(r.ApplyToCommercial ? "Com " : "")}{(r.ApplyToOffice ? "Off " : "")}{(r.ApplyToIndustrial ? "Ind " : "")}| Wealth: {(r.ApplyToLowWealth ? "L" : "")}{(r.ApplyToMidWealth ? "M" : "")}{(r.ApplyToHighWealth ? "H" : "")}", 18f, 48f, w - 380f, 32f, 20f, TextAlignmentOptions.Left, false);

                NeighborhoodStyleRule ruleCopy = r;
                string rid = r.RuleId;
                kit.CreateButton(row, "Re-Apply", w - 344f, 20f, 148f, 48f, () => _mod.ApplyBatchStyleRule(ruleCopy, savePersistentRule: false, out _, out _), 21f);
                kit.CreateButton(row, "Delete", w - 182f, 20f, 134f, 48f, () => _mod.DeleteStyleRule(rid), 21f);
            }
        }

        private void ApplyUiStyleRule(string chosenStyleId, IReadOnlyList<IntPoint2> polygon)
        {
            string id = "rule_" + Guid.NewGuid().ToString("N").Substring(0, 8);
            string name = string.IsNullOrWhiteSpace(_ruleNameInput)
                ? (string.IsNullOrEmpty(chosenStyleId) ? "Vanilla Style" : chosenStyleId) + $" #{_mod.State.StyleRules.Count + 1}"
                : _ruleNameInput.Trim();

            var copyPoly = new IntPoint2[polygon.Count];
            for (int i = 0; i < polygon.Count; i++)
            {
                copyPoly[i] = polygon[i];
            }

            var rule = new NeighborhoodStyleRule(
                ruleId: id,
                name: name,
                buildingStyleId: chosenStyleId,
                colorPaletteIndex: _paintPaletteIndex,
                colorSwatchIndex: _paintSwatchIndex,
                minFloors: (byte)Math.Clamp(_paintMinFloors, 1, 60),
                maxFloors: (byte)Math.Clamp(Math.Max(_paintMinFloors, _paintMaxFloors), 1, 60),
                applyToLowWealth: _paintLowWealth,
                applyToMidWealth: _paintMidWealth,
                applyToHighWealth: _paintHighWealth,
                applyToResidential: _paintResidential,
                applyToCommercial: _paintCommercial,
                applyToOffice: _paintOffice,
                applyToIndustrial: _paintIndustrial,
                districtPolygon: copyPoly);

            _mod.ApplyBatchStyleRule(rule, savePersistentRule: true, out _, out _);
        }
    }
}
