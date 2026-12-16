using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Csm.Optimality.Core.Persistence;

namespace Csm.Optimality.Core.Placemaker
{
    /// <summary>
    /// Persistent save state for CSM: District Placemaker &amp; Platter.
    /// Stores captured PlatterTemplates, committed SavedDistrictPlans, and active NeighborhoodStyleRules
    /// via KeyedSaveCodec (__csm_opt_save_version = 1, backward-compatible with lenient legacy loads).
    /// </summary>
    public sealed class PlacemakerState
    {
        public int LastMonthIndex { get; set; }
        public int TotalCommittedDistricts { get; set; }
        public int TotalStyledLots { get; set; }
        public int TotalStampedProps { get; set; }

        public List<PlatterTemplate> SavedTemplates { get; } = new List<PlatterTemplate>();
        public List<SavedDistrictPlan> DistrictPlans { get; } = new List<SavedDistrictPlan>();
        public List<NeighborhoodStyleRule> StyleRules { get; } = new List<NeighborhoodStyleRule>();

        public void AddOrReplaceTemplate(PlatterTemplate template)
        {
            if (template == null) throw new ArgumentNullException(nameof(template));
            for (int i = 0; i < SavedTemplates.Count; i++)
            {
                if (string.Equals(SavedTemplates[i].Id, template.Id, StringComparison.OrdinalIgnoreCase))
                {
                    SavedTemplates[i] = template;
                    return;
                }
            }

            SavedTemplates.Add(template);
        }

        public bool RemoveTemplate(string templateId)
        {
            for (int i = 0; i < SavedTemplates.Count; i++)
            {
                if (string.Equals(SavedTemplates[i].Id, templateId, StringComparison.OrdinalIgnoreCase))
                {
                    SavedTemplates.RemoveAt(i);
                    return true;
                }
            }

            return false;
        }

        public void AddOrReplaceDistrictPlan(SavedDistrictPlan plan)
        {
            if (plan == null) throw new ArgumentNullException(nameof(plan));
            for (int i = 0; i < DistrictPlans.Count; i++)
            {
                if (string.Equals(DistrictPlans[i].PlanId, plan.PlanId, StringComparison.OrdinalIgnoreCase))
                {
                    DistrictPlans[i] = plan;
                    return;
                }
            }

            DistrictPlans.Add(plan);
        }

        public bool RemoveDistrictPlan(string planId)
        {
            for (int i = 0; i < DistrictPlans.Count; i++)
            {
                if (string.Equals(DistrictPlans[i].PlanId, planId, StringComparison.OrdinalIgnoreCase))
                {
                    DistrictPlans.RemoveAt(i);
                    return true;
                }
            }

            return false;
        }

        public void AddOrReplaceStyleRule(NeighborhoodStyleRule rule)
        {
            if (rule == null) throw new ArgumentNullException(nameof(rule));
            for (int i = 0; i < StyleRules.Count; i++)
            {
                if (string.Equals(StyleRules[i].RuleId, rule.RuleId, StringComparison.OrdinalIgnoreCase))
                {
                    StyleRules[i] = rule;
                    return;
                }
            }

            StyleRules.Add(rule);
        }

        public bool RemoveStyleRule(string ruleId)
        {
            for (int i = 0; i < StyleRules.Count; i++)
            {
                if (string.Equals(StyleRules[i].RuleId, ruleId, StringComparison.OrdinalIgnoreCase))
                {
                    StyleRules.RemoveAt(i);
                    return true;
                }
            }

            return false;
        }

        public NeighborhoodStyleRule? FindMatchingRuleForLot(ParcelEstateCode estate, IntPoint2 lotCenter)
        {
            // Last-painted rule takes precedence (top-most layer wins).
            for (int i = StyleRules.Count - 1; i >= 0; i--)
            {
                NeighborhoodStyleRule r = StyleRules[i];
                if (!r.MatchesEstate(estate))
                {
                    continue;
                }

                if (r.DistrictPolygon.Count < 3 || PlacemakerGeometry.PointInPolygon(lotCenter, r.DistrictPolygon))
                {
                    return r;
                }
            }

            return null;
        }

        public KeyedSaveBlock SaveToBlock()
        {
            var block = new KeyedSaveBlock(KeyedSaveBlock.CurrentVersion);
            block.SetInt32("pm.last_month", LastMonthIndex);
            block.SetInt32("pm.committed_districts", TotalCommittedDistricts);
            block.SetInt32("pm.styled_lots", TotalStyledLots);
            block.SetInt32("pm.stamped_props", TotalStampedProps);

            // Platter templates
            block.SetInt32("pm.tpl.count", SavedTemplates.Count);
            for (int i = 0; i < SavedTemplates.Count; i++)
            {
                PlatterTemplate t = SavedTemplates[i];
                string p = $"pm.tpl.{i}";
                block.SetString($"{p}.id", t.Id);
                block.SetString($"{p}.name", t.Name);
                block.SetInt32($"{p}.w", t.BoundingWidthM);
                block.SetInt32($"{p}.d", t.BoundingDepthM);
                block.SetInt32($"{p}.lots.count", t.Lots.Count);
                for (int k = 0; k < t.Lots.Count; k++)
                {
                    CapturedLotBlueprint l = t.Lots[k];
                    string lp = $"{p}.lot.{k}";
                    block.SetInt64($"{lp}.rx", l.RelCenterXCm);
                    block.SetInt64($"{lp}.rz", l.RelCenterZCm);
                    block.SetInt32($"{lp}.w", l.WidthM);
                    block.SetInt32($"{lp}.d", l.DepthM);
                    block.SetInt32($"{lp}.rot", l.RotationDeg);
                    block.SetInt32($"{lp}.est", (int)l.EstateCode);
                    block.SetInt32($"{lp}.minf", l.MinFloors);
                    block.SetInt32($"{lp}.maxf", l.MaxFloors);
                    block.SetString($"{lp}.style", l.BuildingStyleId);
                    block.SetInt32($"{lp}.pal", l.ColorPaletteIndex);
                    block.SetInt32($"{lp}.sw", l.ColorSwatchIndex);
                }
            }

            // Committed district plans
            block.SetInt32("pm.plan.count", DistrictPlans.Count);
            for (int i = 0; i < DistrictPlans.Count; i++)
            {
                SavedDistrictPlan pl = DistrictPlans[i];
                string p = $"pm.plan.{i}";
                block.SetString($"{p}.id", pl.PlanId);
                block.SetString($"{p}.name", pl.Name);
                block.SetInt32($"{p}.preset", (int)pl.PresetKind);
                block.SetString($"{p}.style", pl.BuildingStyleId);
                block.SetInt32($"{p}.pal", pl.ColorPaletteIndex);
                block.SetInt32($"{p}.parcels", pl.CommittedParcelCount);
                block.SetInt32($"{p}.courts", pl.CommittedCourtyardCount);
                block.SetInt32($"{p}.res", pl.EstimatedResidents);
                block.SetInt32($"{p}.jobs", pl.EstimatedJobs);
                block.SetInt32($"{p}.green", pl.GreenSpaceRatioBp);
                block.SetString($"{p}.poly", EncodePolygon(pl.DistrictPolygon));
            }

            // Neighborhood style rules
            block.SetInt32("pm.rule.count", StyleRules.Count);
            for (int i = 0; i < StyleRules.Count; i++)
            {
                NeighborhoodStyleRule r = StyleRules[i];
                string p = $"pm.rule.{i}";
                block.SetString($"{p}.id", r.RuleId);
                block.SetString($"{p}.name", r.Name);
                block.SetString($"{p}.style", r.BuildingStyleId);
                block.SetInt32($"{p}.pal", r.ColorPaletteIndex);
                block.SetInt32($"{p}.sw", r.ColorSwatchIndex);
                block.SetInt32($"{p}.minf", r.MinFloors);
                block.SetInt32($"{p}.maxf", r.MaxFloors);
                int flags =
                    (r.ApplyToLowWealth ? 1 : 0) |
                    (r.ApplyToMidWealth ? 2 : 0) |
                    (r.ApplyToHighWealth ? 4 : 0) |
                    (r.ApplyToResidential ? 8 : 0) |
                    (r.ApplyToCommercial ? 16 : 0) |
                    (r.ApplyToOffice ? 32 : 0) |
                    (r.ApplyToIndustrial ? 64 : 0);
                block.SetInt32($"{p}.flags", flags);
                block.SetString($"{p}.poly", EncodePolygon(r.DistrictPolygon));
            }

            return block;
        }

        public void LoadFromBlock(KeyedSaveBlock block, SaveReadMode mode = SaveReadMode.LenientProduction)
        {
            if (block == null) throw new ArgumentNullException(nameof(block));

            SavedTemplates.Clear();
            DistrictPlans.Clear();
            StyleRules.Clear();

            LastMonthIndex = GetInt32(block, "pm.last_month", 0, mode);
            TotalCommittedDistricts = Math.Max(0, GetInt32(block, "pm.committed_districts", 0, mode));
            TotalStyledLots = Math.Max(0, GetInt32(block, "pm.styled_lots", 0, mode));
            TotalStampedProps = Math.Max(0, GetInt32(block, "pm.stamped_props", 0, mode));

            int tplCount = Math.Max(0, GetInt32(block, "pm.tpl.count", 0, mode));
            for (int i = 0; i < tplCount; i++)
            {
                string p = $"pm.tpl.{i}";
                string id = GetString(block, $"{p}.id", string.Empty, mode);
                if (string.IsNullOrWhiteSpace(id))
                {
                    if (mode == SaveReadMode.StrictTagMismatch)
                    {
                        throw new SaveDecodeException($"Missing template id at index {i}.");
                    }
                    continue;
                }

                string name = GetString(block, $"{p}.name", id, mode);
                int w = GetInt32(block, $"{p}.w", 16, mode);
                int d = GetInt32(block, $"{p}.d", 16, mode);
                int lotCount = Math.Max(0, GetInt32(block, $"{p}.lots.count", 0, mode));
                var lots = new List<CapturedLotBlueprint>(lotCount);

                for (int k = 0; k < lotCount; k++)
                {
                    string lp = $"{p}.lot.{k}";
                    int estRaw = GetInt32(block, $"{lp}.est", 1, mode);
                    if (estRaw < 0 || estRaw > byte.MaxValue || !Enum.IsDefined(typeof(ParcelEstateCode), (byte)estRaw))
                    {
                        if (mode == SaveReadMode.StrictTagMismatch)
                        {
                            throw new SaveDecodeException($"Invalid ParcelEstateCode '{estRaw}' in template '{id}'.");
                        }
                        estRaw = (int)ParcelEstateCode.MidClassResidential;
                    }

                    lots.Add(new CapturedLotBlueprint(
                        relCenterXCm: GetInt64(block, $"{lp}.rx", 0L, mode),
                        relCenterZCm: GetInt64(block, $"{lp}.rz", 0L, mode),
                        widthM: GetInt32(block, $"{lp}.w", 16, mode),
                        depthM: GetInt32(block, $"{lp}.d", 16, mode),
                        rotationDeg: GetInt32(block, $"{lp}.rot", 0, mode),
                        estateCode: (ParcelEstateCode)estRaw,
                        minFloors: (byte)IntMath.Clamp(GetInt32(block, $"{lp}.minf", 1, mode), 0, 60),
                        maxFloors: (byte)IntMath.Clamp(GetInt32(block, $"{lp}.maxf", 4, mode), 0, 60),
                        buildingStyleId: GetString(block, $"{lp}.style", string.Empty, mode),
                        colorPaletteIndex: GetInt32(block, $"{lp}.pal", -1, mode),
                        colorSwatchIndex: GetInt32(block, $"{lp}.sw", -1, mode)));
                }

                SavedTemplates.Add(new PlatterTemplate(id, name, w, d, lots));
            }

            int planCount = Math.Max(0, GetInt32(block, "pm.plan.count", 0, mode));
            for (int i = 0; i < planCount; i++)
            {
                string p = $"pm.plan.{i}";
                string id = GetString(block, $"{p}.id", string.Empty, mode);
                if (string.IsNullOrWhiteSpace(id))
                {
                    if (mode == SaveReadMode.StrictTagMismatch)
                    {
                        throw new SaveDecodeException($"Missing district plan id at index {i}.");
                    }
                    continue;
                }

                int presetRaw = GetInt32(block, $"{p}.preset", 0, mode);
                if (!Enum.IsDefined(typeof(PlatterPresetKind), presetRaw))
                {
                    if (mode == SaveReadMode.StrictTagMismatch)
                    {
                        throw new SaveDecodeException($"Invalid PlatterPresetKind '{presetRaw}' in district plan '{id}'.");
                    }
                    presetRaw = (int)PlatterPresetKind.CustomPlatter;
                }

                IntPoint2[] poly = DecodePolygon(GetString(block, $"{p}.poly", string.Empty, mode), mode);
                DistrictPlans.Add(new SavedDistrictPlan(
                    planId: id,
                    name: GetString(block, $"{p}.name", id, mode),
                    presetKind: (PlatterPresetKind)presetRaw,
                    buildingStyleId: GetString(block, $"{p}.style", string.Empty, mode),
                    colorPaletteIndex: GetInt32(block, $"{p}.pal", -1, mode),
                    committedParcelCount: GetInt32(block, $"{p}.parcels", 0, mode),
                    committedCourtyardCount: GetInt32(block, $"{p}.courts", 0, mode),
                    estimatedResidents: GetInt32(block, $"{p}.res", 0, mode),
                    estimatedJobs: GetInt32(block, $"{p}.jobs", 0, mode),
                    greenSpaceRatioBp: GetInt32(block, $"{p}.green", 0, mode),
                    districtPolygon: poly));
            }

            int ruleCount = Math.Max(0, GetInt32(block, "pm.rule.count", 0, mode));
            for (int i = 0; i < ruleCount; i++)
            {
                string p = $"pm.rule.{i}";
                string id = GetString(block, $"{p}.id", string.Empty, mode);
                if (string.IsNullOrWhiteSpace(id))
                {
                    if (mode == SaveReadMode.StrictTagMismatch)
                    {
                        throw new SaveDecodeException($"Missing style rule id at index {i}.");
                    }
                    continue;
                }

                int flags = GetInt32(block, $"{p}.flags", 127, mode);
                if ((flags & ~127) != 0 && mode == SaveReadMode.StrictTagMismatch)
                {
                    throw new SaveDecodeException($"Invalid style rule flags '{flags}' for rule '{id}'.");
                }

                IntPoint2[] poly = DecodePolygon(GetString(block, $"{p}.poly", string.Empty, mode), mode);
                StyleRules.Add(new NeighborhoodStyleRule(
                    ruleId: id,
                    name: GetString(block, $"{p}.name", id, mode),
                    buildingStyleId: GetString(block, $"{p}.style", string.Empty, mode),
                    colorPaletteIndex: GetInt32(block, $"{p}.pal", -1, mode),
                    colorSwatchIndex: GetInt32(block, $"{p}.sw", -1, mode),
                    minFloors: (byte)IntMath.Clamp(GetInt32(block, $"{p}.minf", 0, mode), 0, 60),
                    maxFloors: (byte)IntMath.Clamp(GetInt32(block, $"{p}.maxf", 0, mode), 0, 60),
                    applyToLowWealth: (flags & 1) != 0,
                    applyToMidWealth: (flags & 2) != 0,
                    applyToHighWealth: (flags & 4) != 0,
                    applyToResidential: (flags & 8) != 0,
                    applyToCommercial: (flags & 16) != 0,
                    applyToOffice: (flags & 32) != 0,
                    applyToIndustrial: (flags & 64) != 0,
                    districtPolygon: poly));
            }
        }

        private static int GetInt32(KeyedSaveBlock block, string key, int fallback, SaveReadMode mode)
            => block.TryGetInt32(key, out int value, mode) ? value : fallback;

        private static long GetInt64(KeyedSaveBlock block, string key, long fallback, SaveReadMode mode)
            => block.TryGetInt64(key, out long value, mode) ? value : fallback;

        private static string GetString(KeyedSaveBlock block, string key, string fallback, SaveReadMode mode)
            => block.TryGetString(key, out string value, mode) ? value : fallback;

        private static string EncodePolygon(IReadOnlyList<IntPoint2> poly)
        {
            if (poly == null || poly.Count == 0)
            {
                return string.Empty;
            }

            var sb = new StringBuilder(poly.Count * 16);
            for (int i = 0; i < poly.Count; i++)
            {
                if (i > 0) sb.Append(';');
                sb.Append(poly[i].XCm.ToString(CultureInfo.InvariantCulture));
                sb.Append(',');
                sb.Append(poly[i].ZCm.ToString(CultureInfo.InvariantCulture));
            }

            return sb.ToString();
        }

        private static IntPoint2[] DecodePolygon(string encoded, SaveReadMode mode)
        {
            if (string.IsNullOrWhiteSpace(encoded))
            {
                return Array.Empty<IntPoint2>();
            }

            string[] pairs = encoded.Split(';');
            var pts = new List<IntPoint2>(pairs.Length);
            for (int i = 0; i < pairs.Length; i++)
            {
                string pair = pairs[i].Trim();
                if (pair.Length == 0) continue;
                string[] parts = pair.Split(',');
                if (parts.Length != 2
                    || !long.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out long x)
                    || !long.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out long z))
                {
                    if (mode == SaveReadMode.StrictTagMismatch)
                    {
                        throw new SaveDecodeException($"Malformed polygon vertex '{pair}' in Placemaker save block.");
                    }
                    continue;
                }

                pts.Add(new IntPoint2(x, z));
            }

            return pts.ToArray();
        }
    }
}
