using System;
using System.Collections.Generic;
using Csm.LivingBlocks.Mod.HarmonyShims;
using Csm.LivingBlocks.Mod.UI;
using Csm.Optimality.Core.LivingBlocks;
using Csm.Optimality.Core.Persistence;
using Csm.Optimality.Shared;
using UnityEngine;
namespace Csm.LivingBlocks.Mod
{
    public sealed class LotMaturitySnapshot
    {
        public int LotId { get; }
        public string Label { get; }
        public int AreaSqm { get; }
        public MaturityEvaluationResult Evaluation { get; }
        public LotMaturitySnapshot(int lotId, string label, int areaSqm, MaturityEvaluationResult evaluation)
        {
            LotId = lotId;
            Label = label;
            AreaSqm = areaSqm;
            Evaluation = evaluation;
        }
    }
    /// <summary>
    /// Mod 3: CSM: Living Blocks ΓÇö Manor-Lords-style parcel extensions, 5-category Neighborhood Maturity,
    /// and University R&D (12 civic techs + 4 endgame megaprojects).
    /// </summary>
    public sealed class LivingBlocksMod : SGCodeMod
    {
        private const string SaveFileName = "livingblocks.csmopt";
        public static LivingBlocksMod? Instance { get; private set; }
        public LivingBlocksSettings Settings { get; private set; } = new LivingBlocksSettings();
        public SafeHarmony? SafeHarmony { get; private set; }
        public PlaysetStatus Playset { get; private set; } = new PlaysetStatus(
            Array.Empty<Csm.Optimality.Core.CivicPulse.DetectedModInfo>(),
            false, false, false, false, false, "Initializing...");
        public LiveMapInfo MapInfo { get; private set; } = LiveMapInfo.DefaultVanilla;
        public LivingBlocksState State { get; private set; } = new LivingBlocksState();
        public UniversityRdEngine RdEngine { get; } = new UniversityRdEngine();
        public CivicTechBonuses LatestRdBonuses { get; private set; } = CivicTechBonuses.Zero;
        public ResearchTickResult? LatestResearchTick { get; private set; }
        public int SelectedLotId { get; private set; } = -1;
        public int BuiltLotsScanned { get; private set; }
        public int CityAverageTierHundredths { get; private set; } = 100;
        private readonly Dictionary<int, int> _lotTiers = new Dictionary<int, int>();
        private readonly Dictionary<int, int> _lotStabilityMonths = new Dictionary<int, int>();
        private SGModKey? _rebindableKey;
        private LivingBlocksUI? _ui;
        private GameObject? _runnerHost;
        private LivingBlocksSceneRunner? _runner;
        private Texture2D? _generatedIconTexture;
        private bool _eventsSubscribed;
        public override void OnLoad()
        {
            Instance = this;
            Settings = SGModSettings.Load<LivingBlocksSettings>(this) ?? new LivingBlocksSettings();
            Settings.ResearchFundingBp = Math.Clamp(Settings.ResearchFundingBp, 5000, 15000);
            SafeHarmony = new SafeHarmony(this);
            LivingBlocksPatches.RegisterAll(SafeHarmony);
            Playset = PlaysetDetector.Detect();
            _rebindableKey = SGModAPI.RegisterKey(this, "living_blocks_toggle", "Living Blocks Window", KeyCode.None);
            if (!_eventsSubscribed)
            {
                SGModAPI.LotBuilt += OnLotBuilt;
                SGModAPI.LotRemoved += OnLotRemoved;
                SGModAPI.MonthStarted += OnMonthStarted;
                _eventsSubscribed = true;
            }
            string sha = ModBuildInfo.ResolveGitSha(typeof(LivingBlocksMod).Assembly);
            Log($"{ModBuildInfo.LivingBlocksTitle} v{ModBuildInfo.Version} ({sha}) loaded. {SafeHarmony.GetSummaryLine()}. {Playset.SummaryLine}");
        }
        public override void OnSceneReady()
        {
            State = new LivingBlocksState();
            LatestRdBonuses = CivicTechBonuses.Zero;
            LatestResearchTick = null;
            SelectedLotId = -1;
            _lotTiers.Clear();
            _lotStabilityMonths.Clear();
            CrossModBus.ClearCityLivingBlocks();
            DisposeSceneResources();
            _ui = new LivingBlocksUI(this);
            _runnerHost = new GameObject("CsmLivingBlocksSceneRunner");
            _runner = _runnerHost.AddComponent<LivingBlocksSceneRunner>();
            _runner.Bind(this);
            Sprite icon = ModUiHelpers.LoadOrCreateToolbarIcon(
                Folder,
                new Color(0.22f, 0.72f, 0.42f, 1f),
                new Color(0.86f, 0.96f, 0.56f, 1f),
                out _generatedIconTexture);
            SGModAPI.AddToolButton(icon, "CSM: Living Blocks (Ctrl+Shift+3)", ToggleWindow);
        }
        public override void OnLoadData(string folder)
        {
            try
            {
                KeyedSaveBlock? block = ModSaveStore.ReadSaveBlockOrNull(folder, SaveFileName, SaveReadMode.LenientProduction);
                if (block != null)
                {
                    State.LoadFromBlock(block, SaveReadMode.LenientProduction);
                    LatestRdBonuses = RdEngine.AggregateBonuses(State);
                    Log($"Loaded Living Blocks save ({State.LotExtensions.Count} lots with extensions, {State.UnlockedTechs.Count}/12 techs, {State.CountCompletedMegaprojects()}/4 megaprojects).");
                }
            }
            catch (Exception ex)
            {
                LogWarning($"Failed to load Living Blocks save data (falling back to fresh state): {ex.Message}");
                State = new LivingBlocksState();
                LatestRdBonuses = CivicTechBonuses.Zero;
            }
        }
        public override void OnCityReady(bool loadedFromSave)
        {
            MapInfo = MapBoundsResolver.ReadLive();
            Playset = PlaysetDetector.Detect();
            LatestRdBonuses = RdEngine.AggregateBonuses(State);
            EvaluateCityMaturityAndPublishBus(advanceStability: false);
            _ui?.RefreshIfOpen();
            Log($"City ready (loadedFromSave={loadedFromSave}, {ModBuildInfo.FormatMapSummary(MapInfo)}).");
        }
        public override void OnSave(string folder)
        {
            try
            {
                KeyedSaveBlock block = State.SaveToBlock();
                ModSaveStore.WriteSaveBlockAtomic(folder, SaveFileName, block);
            }
            catch (Exception ex)
            {
                LogError($"Failed to save Living Blocks data: {ex.Message}");
            }
        }
        public override void OnSceneUnloading()
        {
            CrossModBus.ClearCityLivingBlocks();
            DisposeSceneResources();
        }
        public override void OnSettingsUI(SGModSettingsUI ui)
        {
            string sha = ModBuildInfo.ResolveGitSha(typeof(LivingBlocksMod).Assembly);
            ui.AddHeader($"{ModBuildInfo.LivingBlocksTitle} v{ModBuildInfo.Version} (git {sha}) ΓÇö Load Proof");
            ui.AddText($"Status: LOADED OK  |  Hotkey: Ctrl+Shift+3  |  {ModBuildInfo.FormatMapSummary(MapInfo)}");
            ui.AddText($"Soft-Stacking (2A): {Playset.SummaryLine}");
            if (SafeHarmony != null)
            {
                ui.AddText(SafeHarmony.GetSummaryLine());
                IReadOnlyList<PatchRecord> records = SafeHarmony.GetRecords();
                for (int i = 0; i < records.Count; i++)
                {
                    PatchRecord r = records[i];
                    ui.AddText($"  [{(r.Applied ? "OK" : "SKIP")}] {r.TargetName} ΓÇö {r.StatusMessage}");
                }
            }
            ui.AddHeader("Subsystem Toggles");
            ui.AddToggle("Enable Parcel Extension Effects (QoL, Environment, Power, Density)", Settings.EnableParcelExtensionEffects, v =>
            {
                Settings.EnableParcelExtensionEffects = v;
                SGModSettings.Save(this, Settings);
            });
            ui.AddToggle("Enable Neighborhood Maturity Tier 1-5 Desirability Bonuses", Settings.EnableNeighborhoodMaturityBonuses, v =>
            {
                Settings.EnableNeighborhoodMaturityBonuses = v;
                SGModSettings.Save(this, Settings);
            });
            ui.AddToggle("Enable University R&D & Endgame Megaprojects", Settings.EnableUniversityRdAndMegaprojects, v =>
            {
                Settings.EnableUniversityRdAndMegaprojects = v;
                SGModSettings.Save(this, Settings);
            });
            ui.AddToggle("Apply Extension Monthly Upkeep & R&D Tax Yield to Budget", Settings.EnableFiscalUpkeepAndTaxBonus, v =>
            {
                Settings.EnableFiscalUpkeepAndTaxBonus = v;
                SGModSettings.Save(this, Settings);
            });
            ui.AddSlider("University R&D Funding Multiplier (%)", 50f, 150f, Settings.ResearchFundingBp / 100f, v =>
            {
                Settings.ResearchFundingBp = Math.Clamp((int)Math.Round(v * 100f), 5000, 15000);
                SGModSettings.Save(this, Settings);
            }, wholeNumbers: true);
        }
        public void ToggleWindow()
        {
            _ui?.Toggle();
        }
        public int GetTrackedLotTier(int lotId)
        {
            return _lotTiers.TryGetValue(lotId, out int tier) ? tier : 1;
        }
        public LotUnit? ResolveTargetLot()
        {
            LotUnit? censusLot = null;
            try
            {
                censusLot = Census._ != null ? Census._.GetCurrentCensusLot() : null;
            }
            catch
            {
                censusLot = null;
            }
            if (censusLot != null && censusLot.data != null)
            {
                SelectedLotId = censusLot.data.lotIndex;
                return censusLot;
            }
            if (SelectedLotId >= 0)
            {
                LotUnit? byId = FindLotById(SelectedLotId);
                if (byId != null && byId.data != null && IsBuiltLot(byId))
                {
                    return byId;
                }
            }
            if (Raycaster.targetLot != null && Raycaster.targetLot.data != null && IsBuiltLot(Raycaster.targetLot))
            {
                SelectedLotId = Raycaster.targetLot.data.lotIndex;
                return Raycaster.targetLot;
            }
            LotUnit? firstBuilt = FindFirstBuiltLot();
            if (firstBuilt != null && firstBuilt.data != null)
            {
                SelectedLotId = firstBuilt.data.lotIndex;
            }
            return firstBuilt;
        }
        public void SelectLot(int lotId)
        {
            SelectedLotId = lotId;
            _ui?.RefreshIfOpen();
        }
        public List<LotUnit> GetSampleBuiltLots(int maxCount)
        {
            var result = new List<LotUnit>();
            LotUnit[]? lots = LotManager.lots;
            if (lots == null)
            {
                return result;
            }
            int limit = GetLotLimit(lots);
            for (int i = 0; i < limit && result.Count < maxCount; i++)
            {
                LotUnit? lu = lots[i];
                if (lu != null && lu.data != null && IsBuiltLot(lu))
                {
                    result.Add(lu);
                }
            }
            return result;
        }
        public static int ComputeLotAreaSqm(LotUnit lu)
        {
            if (lu == null || lu.data == null)
            {
                return 250;
            }
            float cell = LotManager._ != null && LotManager._.cellSize > 0.5f ? LotManager._.cellSize : 8f;
            float area = Math.Max(1, lu.data.xSize) * Math.Max(1, lu.data.zSize) * cell * cell;
            return Math.Clamp((int)Math.Round(area), 100, 100000);
        }
        public MaturityEvaluationResult EvaluateLotMaturity(LotUnit lu)
        {
            LotData ld = lu.data;
            LotRealtime rt = lu.realtime;
            int lotId = ld.lotIndex;
            int currentTier = _lotTiers.TryGetValue(lotId, out int t) ? t : 1;
            int stability = _lotStabilityMonths.TryGetValue(lotId, out int s) ? s : 0;
            int dailyNeedsBp = ScoreToBp((rt.retailNearby * 0.7f) + (rt.livingSpace * 0.3f));
            int mobilityBp = ScoreToBp((rt.commuteWork * 0.65f) + ((100f - rt.carShare) * 0.35f));
            int civicHealthBp = ScoreToBp((rt.healthTarget * 0.45f) + (rt.educationTarget * 0.35f) + (rt.security * 0.20f));
            int cultureBp = ScoreToBp((rt.parksNature * 0.55f) + (rt.landscaping * 0.45f));
            int envBp = ScoreToBp((rt.environment * 0.5f) + (rt.airQuality * 0.25f) + (rt.quietness * 0.25f));
            var baseAmenities = new AmenityScoresBp(dailyNeedsBp, mobilityBp, civicHealthBp, cultureBp, envBp);
            ExtensionEffects fx = State.GetLotEffects(lotId);
            var input = new MaturityInput(
                currentTier: currentTier,
                landValueBp: ScoreToBp(rt.landValue),
                baseAmenities: baseAmenities,
                installedExtensionEffects: fx,
                stabilityMonths: stability);
            return NeighborhoodMaturityEngine.Evaluate(input);
        }
        public bool TryInstallParcelExtension(LotUnit lu, ParcelExtensionType type, out string message)
        {
            if (lu == null || lu.data == null)
            {
                message = "No valid lot selected.";
                return false;
            }
            int areaSqm = ComputeLotAreaSqm(lu);
            long treasuryMinor = ReadTreasuryMinor();
            long beforeMinor = treasuryMinor;
            if (!State.TryInstallExtension(lu.data.lotIndex, areaSqm, type, ref treasuryMinor, out string? error))
            {
                message = error ?? "Cannot install parcel extension.";
                SGModAPI.Notify($"[Living Blocks] {message}", 4f);
                return false;
            }
            long spentMinor = beforeMinor - treasuryMinor;
            if (spentMinor > 0L)
            {
                ModUiHelpers.TryChargeTreasuryMinor(spentMinor);
            }
            ParcelExtensionDefinition def = ParcelExtensionCatalog.GetByType(type);
            PublishBusSnapshot();
            message = $"Installed {def.DisplayName} on Lot #{lu.data.lotIndex} ({ModUiHelpers.FormatMinorCurrency(spentMinor)}).";
            SGModAPI.Notify($"[Living Blocks] {message}", 4f);
            _ui?.RefreshIfOpen();
            return true;
        }
        public bool TryRemoveParcelExtension(LotUnit lu, ParcelExtensionType type)
        {
            if (lu == null || lu.data == null)
            {
                return false;
            }
            bool removed = State.RemoveExtension(lu.data.lotIndex, type);
            if (removed)
            {
                PublishBusSnapshot();
                SGModAPI.Notify($"[Living Blocks] Removed {ParcelExtensionCatalog.GetByType(type).DisplayName} from Lot #{lu.data.lotIndex}.", 3.5f);
                _ui?.RefreshIfOpen();
            }
            return removed;
        }
        public bool TryUnlockTech(CivicTechId techId, out string message)
        {
            long treasuryMinor = ReadTreasuryMinor();
            long beforeMinor = treasuryMinor;
            if (!RdEngine.TryUnlockTech(State, techId, ref treasuryMinor, out string? error))
            {
                message = error ?? "Unable to unlock tech.";
                SGModAPI.Notify($"[Living Blocks] {message}", 4f);
                return false;
            }
            long spentMinor = beforeMinor - treasuryMinor;
            if (spentMinor > 0L)
            {
                ModUiHelpers.TryChargeTreasuryMinor(spentMinor);
            }
            LatestRdBonuses = RdEngine.AggregateBonuses(State);
            PublishBusSnapshot();
            CivicTechDefinition def = UniversityRdEngine.GetTech(techId);
            message = $"Unlocked Civic Tech: {def.Name}!";
            ModUiHelpers.PublishHeadline("Living Blocks", message, def.Description);
            _ui?.RefreshIfOpen();
            return true;
        }
        public bool TryContributeMegaproject(MegaprojectId projectId, out string message)
        {
            MegaprojectDefinition def = UniversityRdEngine.GetMegaproject(projectId);
            long stageTreasury = Math.Max(100_000_00L, def.TotalTreasuryCostMinor / Math.Max(1, def.TotalStages));
            long stageMaterials = Math.Max(50L, def.TotalMaterialsUnits / Math.Max(1, def.TotalStages));
            long treasuryMinor = ReadTreasuryMinor();
            long availableMaterials = Math.Max(stageMaterials, CrossModBus.GetRealEconomySnapshot().ConstructionMaterialsStock);
            if (!RdEngine.TryContributeMegaproject(
                State,
                projectId,
                stageTreasury,
                stageMaterials,
                ref treasuryMinor,
                ref availableMaterials,
                out long spentTreasury,
                out long spentMaterials,
                out string? error))
            {
                message = error ?? "Cannot contribute to megaproject.";
                SGModAPI.Notify($"[Living Blocks] {message}", 4f);
                return false;
            }
            if (spentTreasury > 0L)
            {
                ModUiHelpers.TryChargeTreasuryMinor(spentTreasury);
            }
            LatestRdBonuses = RdEngine.AggregateBonuses(State);
            PublishBusSnapshot();
            MegaprojectProgress prog = State.GetOrCreateMegaprojectProgress(projectId);
            message = prog.IsCompleted
                ? $"Megaproject COMPLETED: {def.Name}!"
                : $"Contributed {ModUiHelpers.FormatMinorCurrency(spentTreasury)} & {spentMaterials} materials to {def.Name} ({prog.GetCompletionBp(def) / 100}%).";
            if (prog.IsCompleted)
            {
                ModUiHelpers.PublishHeadline("Living Blocks", message, def.Description);
                try { Fireworks._?.Launch(5); } catch { }
            }
            else
            {
                SGModAPI.Notify($"[Living Blocks] {message}", 4f);
            }
            _ui?.RefreshIfOpen();
            return true;
        }
        internal void OnFrameUpdate()
        {
            bool combo = ModUiHelpers.IsCtrlShiftHotkeyDown(KeyCode.Alpha3);
            bool rebound = _rebindableKey != null && _rebindableKey.key != KeyCode.None && _rebindableKey.Down;
            if (combo || rebound)
            {
                ToggleWindow();
            }
        }
        private void OnLotBuilt(LotUnit lot)
        {
            if (lot != null && lot.data != null)
            {
                int id = lot.data.lotIndex;
                if (!_lotTiers.ContainsKey(id))
                {
                    _lotTiers[id] = 1;
                    _lotStabilityMonths[id] = 0;
                }
            }
        }
        private void OnLotRemoved(LotUnit lot)
        {
            if (lot == null || lot.data == null)
            {
                return;
            }
            int id = lot.data.lotIndex;
            _lotTiers.Remove(id);
            _lotStabilityMonths.Remove(id);
            IReadOnlyList<ParcelExtensionType> installed = State.GetLotExtensions(id);
            if (installed.Count > 0)
            {
                var copy = new List<ParcelExtensionType>(installed);
                for (int i = 0; i < copy.Count; i++)
                {
                    State.RemoveExtension(id, copy[i]);
                }
                PublishBusSnapshot();
            }
            if (SelectedLotId == id)
            {
                SelectedLotId = -1;
            }
            _ui?.RefreshIfOpen();
        }
        private void OnMonthStarted()
        {
            try
            {
                ExtendedCityTelemetry telemetry = CityMacroCollector.Collect();
                State.LastMonthIndex = telemetry.TotalMonths;
                int universities = 0;
                int researchParks = 0;
                LotUnit[]? lots = LotManager.lots;
                if (lots != null)
                {
                    int limit = GetLotLimit(lots);
                    for (int i = 0; i < limit; i++)
                    {
                        LotUnit? lu = lots[i];
                        if (lu == null || lu.data == null || !IsBuiltLot(lu))
                        {
                            continue;
                        }
                        if ((ServiceType)lu.data.service == ServiceType.University)
                        {
                            universities++;
                        }
                        else if ((EstateType)lu.data.estate == EstateType.AO)
                        {
                            researchParks++;
                        }
                    }
                }
                if (Settings.EnableUniversityRdAndMegaprojects)
                {
                    int coWorkingCount = State.CountInstalledExtensions(ParcelExtensionType.CoWorkingLoft);
                    var rdInput = new ResearchTickInput(
                        universityCount: Math.Max(1, universities),
                        researchParkCount: Math.Min(25, researchParks / 4),
                        educationBp: telemetry.Macro.EducationBp,
                        researchFundingBp: Settings.ResearchFundingBp,
                        coWorkingExtensionCount: coWorkingCount);
                    LatestResearchTick = RdEngine.StepMonth(State, rdInput);
                    LatestRdBonuses = RdEngine.AggregateBonuses(State);
                }
                EvaluateCityMaturityAndPublishBus(advanceStability: true);
                _ui?.RefreshIfOpen();
            }
            catch (Exception ex)
            {
                LogWarning($"Living Blocks monthly tick warning: {ex.Message}");
            }
        }
        private void EvaluateCityMaturityAndPublishBus(bool advanceStability)
        {
            LotUnit[]? lots = LotManager.lots;
            int builtCount = 0;
            long tierSum = 0;
            if (lots != null)
            {
                int limit = GetLotLimit(lots);
                for (int i = 0; i < limit; i++)
                {
                    LotUnit? lu = lots[i];
                    if (lu == null || lu.data == null || !IsBuiltLot(lu))
                    {
                        continue;
                    }
                    int id = lu.data.lotIndex;
                    if (advanceStability)
                    {
                        _lotStabilityMonths[id] = (_lotStabilityMonths.TryGetValue(id, out int st) ? st : 0) + 1;
                    }
                    MaturityEvaluationResult eval = EvaluateLotMaturity(lu);
                    int nextTier = eval.RecommendedTier;
                    if (nextTier != (_lotTiers.TryGetValue(id, out int prev) ? prev : 1))
                    {
                        _lotTiers[id] = nextTier;
                        _lotStabilityMonths[id] = 0;
                    }
                    else if (!_lotTiers.ContainsKey(id))
                    {
                        _lotTiers[id] = nextTier;
                    }
                    builtCount++;
                    tierSum += nextTier;
                }
            }
            BuiltLotsScanned = builtCount;
            CityAverageTierHundredths = builtCount > 0 ? (int)((tierSum * 100L) / builtCount) : 100;
            PublishBusSnapshot();
        }
        private void PublishBusSnapshot()
        {
            int solarCount = State.CountInstalledExtensions(ParcelExtensionType.RooftopSolar);
            int solarOffsetBp = Math.Min(3500, solarCount * 120);
            int autoFreightBp = State.UnlockedTechs.Contains(CivicTechId.AutonomousFreight) ? 2500 : 0;
            CrossModBus.PublishLivingBlocks(new LivingBlocksBusSnapshot(
                powerEfficiencyBp: LatestRdBonuses.PowerEfficiencyBp,
                recyclingBonusBp: LatestRdBonuses.RecyclingBonusBp,
                maintenanceSavingsBp: LatestRdBonuses.MaintenanceSavingsBp,
                taxYieldBonusBp: LatestRdBonuses.TaxYieldBonusBp,
                prestigeBonusBp: LatestRdBonuses.PrestigeBonusBp,
                distributedSolarOffsetBp: solarOffsetBp,
                autonomousFreightBonusBp: autoFreightBp));
        }
        private static long ReadTreasuryMinor()
        {
            Budget? budget = Budget._;
            if (budget == null || double.IsNaN(budget.balance) || double.IsInfinity(budget.balance))
            {
                return 0L;
            }
            double scaled = Math.Max(0.0, budget.balance) * 100.0;
            return scaled > long.MaxValue * 0.5 ? long.MaxValue / 2 : (long)Math.Round(scaled);
        }
        private static int ScoreToBp(float score)
        {
            if (float.IsNaN(score) || float.IsInfinity(score)) return 5000;
            if (score >= 0f && score <= 1.0f) return Math.Clamp((int)Math.Round(score * 10000.0), 0, 10000);
            return Math.Clamp((int)Math.Round(score * 100.0), 0, 10000);
        }
        private static int GetLotLimit(LotUnit[] lots)
        {
            int limit = lots.Length;
            if (LotManager._ != null && LotManager._.nextAvailableIndex > 0 && LotManager._.nextAvailableIndex < limit)
            {
                limit = LotManager._.nextAvailableIndex;
            }
            return limit;
        }
        private static bool IsBuiltLot(LotUnit lu)
        {
            return lu.data.state == LotState.Built || lu.data.state == LotState.Upgrading;
        }
        private static LotUnit? FindLotById(int lotId)
        {
            if (LotManager._ != null)
            {
                try
                {
                    LotUnit? direct = LotManager._.GetLot(lotId);
                    if (direct != null && direct.data != null && direct.data.lotIndex == lotId)
                    {
                        return direct;
                    }
                }
                catch
                {
                    // Fall through to bounded scan.
                }
            }
            LotUnit[]? lots = LotManager.lots;
            if (lots == null) return null;
            int limit = GetLotLimit(lots);
            for (int i = 0; i < limit; i++)
            {
                LotUnit? lu = lots[i];
                if (lu != null && lu.data != null && lu.data.lotIndex == lotId)
                {
                    return lu;
                }
            }
            return null;
        }
        private static LotUnit? FindFirstBuiltLot()
        {
            LotUnit[]? lots = LotManager.lots;
            if (lots == null) return null;
            int limit = GetLotLimit(lots);
            for (int i = 0; i < limit; i++)
            {
                LotUnit? lu = lots[i];
                if (lu != null && lu.data != null && IsBuiltLot(lu))
                {
                    return lu;
                }
            }
            return null;
        }
        private void DisposeSceneResources()
        {
            _ui?.Dispose();
            _ui = null;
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
    internal sealed class LivingBlocksSceneRunner : MonoBehaviour
    {
        private LivingBlocksMod? _mod;
        public void Bind(LivingBlocksMod mod) => _mod = mod;
        private void Update()
        {
            _mod?.OnFrameUpdate();
        }
    }
}