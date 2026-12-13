using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Wsii.Civis.Core;

namespace Csm.CivisMetropolis.Mod.Data
{
    /// <summary>
    /// Data-driven unit definition for the Cold War -> Today's Modern combined-arms default roster
    /// and any drop-in JSON override packs (&lt;ModFolder&gt;\packs\*.json).
    /// Zero Unity references so unit tests validate JSON loading &amp; overrides headlessly.
    /// </summary>
    public sealed class RosterUnitEntry
    {
        public string Id { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public string Category { get; set; } = "MBT";
        public string Era { get; set; } = "Modern";
        public UnitClass UnitClass { get; set; } = UnitClass.Armor;
        public Domain Domain { get; set; } = Domain.Land;
        public int ArmorFrontMm { get; set; } = 600;
        public int ArmorSideMm { get; set; } = 200;
        public int ArmorRearMm { get; set; } = 70;
        public bool HasEra { get; set; }
        public int RangeMeters { get; set; } = 2500;
        public int RadarRadiusMeters { get; set; }
        public int SpeedKph { get; set; } = 60;
        public long CostMinor { get; set; } = 400000;
        public long UpkeepMinor { get; set; } = 25000;
        public int MunitionsPerSortie { get; set; } = 12;
        public string PrefabTag { get; set; } = "civis:unit_default";
    }

    public sealed class RosterPackMetadata
    {
        public string PackId { get; set; } = "modern-default";
        public string PackName { get; set; } = "Cold War to Today's Modern Combined Arms";
        public string Era { get; set; } = "ColdWar-Modern";
        public bool ReplaceAll { get; set; }
    }

    /// <summary>
    /// Combined-arms roster catalog with built-in Cold War -> Today's Modern defaults
    /// and deterministic JSON override seam (&lt;ModFolder&gt;\packs\*.json) for custom/fictional/Star Wars packs.
    /// </summary>
    public sealed class ModernRosterCatalog
    {
        private readonly Dictionary<string, RosterUnitEntry> _unitsById =
            new Dictionary<string, RosterUnitEntry>(StringComparer.OrdinalIgnoreCase);
        private readonly List<string> _orderedIds = new List<string>();
        private readonly List<string> _loadedPacks = new List<string>();
        private readonly List<string> _loadWarnings = new List<string>();

        public string ActivePackId { get; private set; } = "modern-default";
        public string ActivePackName { get; private set; } = "Cold War to Today's Modern Combined Arms";
        public string ActiveEra { get; private set; } = "ColdWar-Modern";
        public IReadOnlyList<string> LoadedPacks => _loadedPacks;
        public IReadOnlyList<string> LoadWarnings => _loadWarnings;
        public int Count => _orderedIds.Count;

        public IReadOnlyList<RosterUnitEntry> AllUnits
        {
            get
            {
                var list = new List<RosterUnitEntry>(_orderedIds.Count);
                for (int i = 0; i < _orderedIds.Count; i++)
                {
                    if (_unitsById.TryGetValue(_orderedIds[i], out RosterUnitEntry? entry))
                    {
                        list.Add(entry);
                    }
                }

                return list;
            }
        }

        public bool TryGetUnit(string id, out RosterUnitEntry? entry)
        {
            if (string.IsNullOrWhiteSpace(id))
            {
                entry = null;
                return false;
            }

            return _unitsById.TryGetValue(id.Trim(), out entry);
        }

        public List<RosterUnitEntry> GetByCategory(string category)
        {
            var result = new List<RosterUnitEntry>();
            for (int i = 0; i < _orderedIds.Count; i++)
            {
                RosterUnitEntry entry = _unitsById[_orderedIds[i]];
                if (string.Equals(entry.Category, category, StringComparison.OrdinalIgnoreCase))
                {
                    result.Add(entry);
                }
            }

            return result;
        }

        public RosterUnitEntry? FindDefaultForClass(UnitClass unitClass)
        {
            for (int i = 0; i < _orderedIds.Count; i++)
            {
                RosterUnitEntry entry = _unitsById[_orderedIds[i]];
                if (entry.UnitClass == unitClass)
                {
                    return entry;
                }
            }

            return _orderedIds.Count > 0 ? _unitsById[_orderedIds[0]] : null;
        }

        /// <summary>
        /// Loads the base Cold War -> Today's Modern default pack (from disk if present, otherwise embedded fallback)
        /// and then applies all override packs found in &lt;userPacksDirectory&gt;\*.json in deterministic ordinal order.
        /// </summary>
        public static ModernRosterCatalog LoadWithOverrides(string? defaultPackJsonPath, string? userPacksDirectory)
        {
            var catalog = new ModernRosterCatalog();

            if (!string.IsNullOrWhiteSpace(defaultPackJsonPath) && File.Exists(defaultPackJsonPath))
            {
                try
                {
                    string json = File.ReadAllText(defaultPackJsonPath, Encoding.UTF8);
                    catalog.ApplyPackJson(json, Path.GetFileName(defaultPackJsonPath));
                }
                catch (Exception ex)
                {
                    catalog._loadWarnings.Add("Default pack read failed (" + ex.Message + "); using embedded Modern roster.");
                    catalog.SeedBuiltInModernDefaults();
                }
            }
            else
            {
                catalog.SeedBuiltInModernDefaults();
            }

            if (catalog.Count == 0)
            {
                catalog.SeedBuiltInModernDefaults();
            }

            if (!string.IsNullOrWhiteSpace(userPacksDirectory) && Directory.Exists(userPacksDirectory))
            {
                string[] files = Directory.GetFiles(userPacksDirectory, "*.json", SearchOption.TopDirectoryOnly);
                Array.Sort(files, StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < files.Length; i++)
                {
                    string filePath = files[i];
                    try
                    {
                        string overrideJson = File.ReadAllText(filePath, Encoding.UTF8);
                        catalog.ApplyPackJson(overrideJson, Path.GetFileName(filePath));
                    }
                    catch (Exception ex)
                    {
                        catalog._loadWarnings.Add("Override pack '" + Path.GetFileName(filePath) + "' skipped: " + ex.Message);
                    }
                }
            }

            return catalog;
        }

        /// <summary>
        /// Parses and applies a JSON pack directly (supports partial override or replaceAll full conversion).
        /// </summary>
        public void ApplyPackJson(string json, string sourceLabel)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                throw new InvalidDataException("Roster pack JSON is empty.");
            }

            object? parsed = SimpleJsonParser.Parse(json);
            if (!(parsed is Dictionary<string, object?> root))
            {
                throw new InvalidDataException("Roster pack root must be a JSON object.");
            }

            bool replaceAll = ReadBool(root, "replaceAll", false);
            string packId = ReadString(root, "packId", string.IsNullOrWhiteSpace(sourceLabel) ? "custom-pack" : sourceLabel);
            string packName = ReadString(root, "packName", packId);
            string era = ReadString(root, "era", ActiveEra);

            if (replaceAll)
            {
                _unitsById.Clear();
                _orderedIds.Clear();
            }

            if (root.TryGetValue("units", out object? unitsObj) && unitsObj is List<object?> unitList)
            {
                for (int i = 0; i < unitList.Count; i++)
                {
                    if (!(unitList[i] is Dictionary<string, object?> uObj))
                    {
                        continue;
                    }

                    string id = ReadString(uObj, "id", string.Empty).Trim();
                    if (id.Length == 0)
                    {
                        continue;
                    }

                    RosterUnitEntry target;
                    if (_unitsById.TryGetValue(id, out RosterUnitEntry? existing))
                    {
                        target = existing;
                    }
                    else
                    {
                        target = new RosterUnitEntry { Id = id };
                        _unitsById[id] = target;
                        _orderedIds.Add(id);
                    }

                    if (HasString(uObj, "displayName")) target.DisplayName = ReadString(uObj, "displayName", target.DisplayName);
                    if (string.IsNullOrWhiteSpace(target.DisplayName)) target.DisplayName = id;
                    if (HasString(uObj, "category")) target.Category = ReadString(uObj, "category", target.Category);
                    if (HasString(uObj, "era")) target.Era = ReadString(uObj, "era", target.Era);

                    if (HasString(uObj, "unitClass"))
                    {
                        target.UnitClass = ParseUnitClass(ReadString(uObj, "unitClass", "Armor"), target.UnitClass);
                    }

                    if (HasString(uObj, "domain"))
                    {
                        target.Domain = ParseDomain(ReadString(uObj, "domain", "Land"), target.Domain);
                    }

                    if (uObj.ContainsKey("armorFrontMm")) target.ArmorFrontMm = ReadInt(uObj, "armorFrontMm", target.ArmorFrontMm);
                    if (uObj.ContainsKey("armorSideMm")) target.ArmorSideMm = ReadInt(uObj, "armorSideMm", target.ArmorSideMm);
                    if (uObj.ContainsKey("armorRearMm")) target.ArmorRearMm = ReadInt(uObj, "armorRearMm", target.ArmorRearMm);
                    if (uObj.ContainsKey("hasEra")) target.HasEra = ReadBool(uObj, "hasEra", target.HasEra);
                    if (uObj.ContainsKey("rangeMeters")) target.RangeMeters = ReadInt(uObj, "rangeMeters", target.RangeMeters);
                    if (uObj.ContainsKey("radarRadiusMeters")) target.RadarRadiusMeters = ReadInt(uObj, "radarRadiusMeters", target.RadarRadiusMeters);
                    if (uObj.ContainsKey("speedKph")) target.SpeedKph = ReadInt(uObj, "speedKph", target.SpeedKph);
                    if (uObj.ContainsKey("costMinor")) target.CostMinor = ReadLong(uObj, "costMinor", target.CostMinor);
                    if (uObj.ContainsKey("upkeepMinor")) target.UpkeepMinor = ReadLong(uObj, "upkeepMinor", target.UpkeepMinor);
                    if (uObj.ContainsKey("munitionsPerSortie")) target.MunitionsPerSortie = ReadInt(uObj, "munitionsPerSortie", target.MunitionsPerSortie);
                    if (HasString(uObj, "prefabTag")) target.PrefabTag = ReadString(uObj, "prefabTag", target.PrefabTag);
                }
            }

            ActivePackId = packId;
            ActivePackName = packName;
            ActiveEra = era;
            _loadedPacks.Add(packId);
        }

        public void SeedBuiltInModernDefaults()
        {
            _unitsById.Clear();
            _orderedIds.Clear();

            AddDefault(new RosterUnitEntry { Id = "mbt_abrams_m1a2", DisplayName = "M1A2 SEPv3 MBT (Abrams-Class)", Category = "MBT", Era = "Modern", UnitClass = UnitClass.Armor, Domain = Domain.Land, ArmorFrontMm = 850, ArmorSideMm = 280, ArmorRearMm = 90, HasEra = true, RangeMeters = 3200, SpeedKph = 67, CostMinor = 650000, UpkeepMinor = 45000, MunitionsPerSortie = 18, PrefabTag = "civis:mbt_abrams" });
            AddDefault(new RosterUnitEntry { Id = "mbt_leopard_2a7", DisplayName = "Leopard 2A7V MBT (Leopard-Class)", Category = "MBT", Era = "Modern", UnitClass = UnitClass.Armor, Domain = Domain.Land, ArmorFrontMm = 860, ArmorSideMm = 270, ArmorRearMm = 85, HasEra = false, RangeMeters = 3400, SpeedKph = 70, CostMinor = 680000, UpkeepMinor = 46000, MunitionsPerSortie = 18, PrefabTag = "civis:mbt_leopard" });
            AddDefault(new RosterUnitEntry { Id = "mbt_t90m", DisplayName = "T-90M Proryv MBT (T-90-Class)", Category = "MBT", Era = "Modern", UnitClass = UnitClass.Armor, Domain = Domain.Land, ArmorFrontMm = 810, ArmorSideMm = 240, ArmorRearMm = 75, HasEra = true, RangeMeters = 3100, SpeedKph = 65, CostMinor = 520000, UpkeepMinor = 38000, MunitionsPerSortie = 16, PrefabTag = "civis:mbt_t90" });
            AddDefault(new RosterUnitEntry { Id = "ifv_bradley_m2a4", DisplayName = "M2A4 Bradley IFV (Bradley-Class)", Category = "IFV", Era = "Modern", UnitClass = UnitClass.Infantry, Domain = Domain.Land, ArmorFrontMm = 140, ArmorSideMm = 85, ArmorRearMm = 45, HasEra = true, RangeMeters = 2200, SpeedKph = 66, CostMinor = 320000, UpkeepMinor = 22000, MunitionsPerSortie = 12, PrefabTag = "civis:ifv_bradley" });
            AddDefault(new RosterUnitEntry { Id = "ifv_bmp3", DisplayName = "BMP-3M IFV (BMP-3-Class)", Category = "IFV", Era = "ColdWar", UnitClass = UnitClass.Infantry, Domain = Domain.Land, ArmorFrontMm = 115, ArmorSideMm = 65, ArmorRearMm = 35, HasEra = true, RangeMeters = 2100, SpeedKph = 70, CostMinor = 260000, UpkeepMinor = 18000, MunitionsPerSortie = 12, PrefabTag = "civis:ifv_bmp3" });
            AddDefault(new RosterUnitEntry { Id = "spg_pzh2000", DisplayName = "PzH 2000 155mm SPG", Category = "SPG", Era = "Modern", UnitClass = UnitClass.Artillery, Domain = Domain.Land, ArmorFrontMm = 60, ArmorSideMm = 35, ArmorRearMm = 25, HasEra = false, RangeMeters = 7500, SpeedKph = 60, CostMinor = 490000, UpkeepMinor = 34000, MunitionsPerSortie = 24, PrefabTag = "civis:spg_pzh2000" });
            AddDefault(new RosterUnitEntry { Id = "spg_2s19_msta", DisplayName = "2S19M2 Msta-S 152mm SPG", Category = "SPG", Era = "ColdWar", UnitClass = UnitClass.Artillery, Domain = Domain.Land, ArmorFrontMm = 55, ArmorSideMm = 30, ArmorRearMm = 20, HasEra = false, RangeMeters = 6800, SpeedKph = 60, CostMinor = 410000, UpkeepMinor = 29000, MunitionsPerSortie = 22, PrefabTag = "civis:spg_2s19" });
            AddDefault(new RosterUnitEntry { Id = "sam_patriot_pac3", DisplayName = "MIM-104 Patriot PAC-3 SAM Battery", Category = "SAM", Era = "Modern", UnitClass = UnitClass.Artillery, Domain = Domain.Land, ArmorFrontMm = 25, ArmorSideMm = 15, ArmorRearMm = 15, RangeMeters = 6500, RadarRadiusMeters = 4200, SpeedKph = 40, CostMinor = 820000, UpkeepMinor = 58000, MunitionsPerSortie = 20, PrefabTag = "civis:sam_patriot" });
            AddDefault(new RosterUnitEntry { Id = "sam_iris_t_slm", DisplayName = "IRIS-T SLM Medium-Range SAM", Category = "SAM", Era = "Modern", UnitClass = UnitClass.Artillery, Domain = Domain.Land, ArmorFrontMm = 25, ArmorSideMm = 15, ArmorRearMm = 15, RangeMeters = 4600, RadarRadiusMeters = 3000, SpeedKph = 55, CostMinor = 640000, UpkeepMinor = 44000, MunitionsPerSortie = 16, PrefabTag = "civis:sam_irist" });
            AddDefault(new RosterUnitEntry { Id = "sam_pantsir_s1", DisplayName = "Pantsir-S1 Mobile SHORAD", Category = "SAM", Era = "Modern", UnitClass = UnitClass.Artillery, Domain = Domain.Land, ArmorFrontMm = 35, ArmorSideMm = 20, ArmorRearMm = 15, RangeMeters = 2800, RadarRadiusMeters = 1900, SpeedKph = 65, CostMinor = 470000, UpkeepMinor = 32000, MunitionsPerSortie = 18, PrefabTag = "civis:sam_pantsir" });
            AddDefault(new RosterUnitEntry { Id = "sam_s300_pmu2", DisplayName = "S-300PMU-2 Long-Range SAM", Category = "SAM", Era = "ColdWar", UnitClass = UnitClass.Artillery, Domain = Domain.Land, ArmorFrontMm = 25, ArmorSideMm = 15, ArmorRearMm = 15, RangeMeters = 6200, RadarRadiusMeters = 4000, SpeedKph = 45, CostMinor = 760000, UpkeepMinor = 52000, MunitionsPerSortie = 20, PrefabTag = "civis:sam_s300" });
            AddDefault(new RosterUnitEntry { Id = "drone_loitering_strike", DisplayName = "Loitering Munition Swarm (UAV)", Category = "Drone", Era = "Modern", UnitClass = UnitClass.CAS, Domain = Domain.Air, ArmorFrontMm = 5, ArmorSideMm = 5, ArmorRearMm = 5, RangeMeters = 5000, RadarRadiusMeters = 1400, SpeedKph = 185, CostMinor = 140000, UpkeepMinor = 9500, MunitionsPerSortie = 8, PrefabTag = "civis:drone_loitering" });
            AddDefault(new RosterUnitEntry { Id = "drone_male_recon", DisplayName = "MALE Recon & Strike Drone", Category = "Drone", Era = "Modern", UnitClass = UnitClass.Recon, Domain = Domain.Air, ArmorFrontMm = 5, ArmorSideMm = 5, ArmorRearMm = 5, RangeMeters = 6500, RadarRadiusMeters = 2600, SpeedKph = 220, CostMinor = 210000, UpkeepMinor = 14000, MunitionsPerSortie = 10, PrefabTag = "civis:drone_recon" });
            AddDefault(new RosterUnitEntry { Id = "air_interceptor_f16v", DisplayName = "F-16V Viper Multirole Interceptor", Category = "Interceptor", Era = "Modern", UnitClass = UnitClass.Fighter, Domain = Domain.Air, ArmorFrontMm = 15, ArmorSideMm = 10, ArmorRearMm = 10, RangeMeters = 8000, RadarRadiusMeters = 3600, SpeedKph = 1450, CostMinor = 950000, UpkeepMinor = 68000, MunitionsPerSortie = 20, PrefabTag = "civis:air_interceptor" });
            AddDefault(new RosterUnitEntry { Id = "nav_patrol_craft", DisplayName = "Coastal Missile Patrol Craft", Category = "Naval", Era = "Modern", UnitClass = UnitClass.PatrolCraft, Domain = Domain.Sea, ArmorFrontMm = 45, ArmorSideMm = 35, ArmorRearMm = 25, RangeMeters = 3800, RadarRadiusMeters = 2200, SpeedKph = 64, CostMinor = 440000, UpkeepMinor = 31000, MunitionsPerSortie = 16, PrefabTag = "civis:nav_patrol" });
            AddDefault(new RosterUnitEntry { Id = "nav_landing_barge", DisplayName = "Amphibious Landing Barge (LCU)", Category = "Naval", Era = "ColdWar", UnitClass = UnitClass.LandingCraft, Domain = Domain.Sea, ArmorFrontMm = 55, ArmorSideMm = 40, ArmorRearMm = 25, RangeMeters = 1400, RadarRadiusMeters = 800, SpeedKph = 28, CostMinor = 310000, UpkeepMinor = 21000, MunitionsPerSortie = 8, PrefabTag = "civis:nav_landing_barge" });

            ActivePackId = "modern-default";
            ActivePackName = "Cold War to Today's Modern Combined Arms";
            ActiveEra = "ColdWar-Modern";
            if (_loadedPacks.Count == 0)
            {
                _loadedPacks.Add("modern-default (embedded)");
            }
        }

        private void AddDefault(RosterUnitEntry entry)
        {
            _unitsById[entry.Id] = entry;
            _orderedIds.Add(entry.Id);
        }

        private static bool HasString(Dictionary<string, object?> map, string key)
        {
            return map.TryGetValue(key, out object? v) && v is string;
        }

        private static string ReadString(Dictionary<string, object?> map, string key, string fallback)
        {
            return map.TryGetValue(key, out object? v) && v is string s ? s : fallback;
        }

        private static bool ReadBool(Dictionary<string, object?> map, string key, bool fallback)
        {
            if (!map.TryGetValue(key, out object? v) || v == null)
            {
                return fallback;
            }

            if (v is bool b) return b;
            if (v is string s && bool.TryParse(s, out bool parsed)) return parsed;
            return fallback;
        }

        private static int ReadInt(Dictionary<string, object?> map, string key, int fallback)
        {
            if (!map.TryGetValue(key, out object? v) || v == null)
            {
                return fallback;
            }

            if (v is long l) return (int)Math.Max(int.MinValue, Math.Min(int.MaxValue, l));
            if (v is double d) return (int)Math.Round(d);
            if (v is string s && int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed)) return parsed;
            return fallback;
        }

        private static long ReadLong(Dictionary<string, object?> map, string key, long fallback)
        {
            if (!map.TryGetValue(key, out object? v) || v == null)
            {
                return fallback;
            }

            if (v is long l) return l;
            if (v is double d) return (long)Math.Round(d);
            if (v is string s && long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out long parsed)) return parsed;
            return fallback;
        }

        private static UnitClass ParseUnitClass(string raw, UnitClass fallback)
        {
            if (Enum.TryParse<UnitClass>(raw, ignoreCase: true, out UnitClass parsed))
            {
                return parsed;
            }

            return fallback;
        }

        private static Domain ParseDomain(string raw, Domain fallback)
        {
            if (Enum.TryParse<Domain>(raw, ignoreCase: true, out Domain parsed))
            {
                return parsed;
            }

            return fallback;
        }

        /// <summary>
        /// Minimal pure-BCL RFC-8259 JSON parser (zero Newtonsoft/System.Text.Json dependency)
        /// so ModernRosterCatalog compiles identically in netstandard2.1 and net8.0 tests.
        /// </summary>
        private sealed class SimpleJsonParser
        {
            private readonly string _src;
            private int _pos;

            private SimpleJsonParser(string src)
            {
                _src = src;
                _pos = 0;
            }

            public static object? Parse(string src)
            {
                var p = new SimpleJsonParser(src);
                object? val = p.ReadValue();
                p.SkipWhitespace();
                if (p._pos < p._src.Length)
                {
                    throw new InvalidDataException("Unexpected trailing JSON content at index " + p._pos);
                }

                return val;
            }

            private object? ReadValue()
            {
                SkipWhitespace();
                if (_pos >= _src.Length)
                {
                    throw new InvalidDataException("Unexpected end of JSON input.");
                }

                char c = _src[_pos];
                switch (c)
                {
                    case '{': return ReadObject();
                    case '[': return ReadArray();
                    case '"': return ReadString();
                    case 't': ConsumeLiteral("true"); return true;
                    case 'f': ConsumeLiteral("false"); return false;
                    case 'n': ConsumeLiteral("null"); return null;
                    default:
                        if (c == '-' || (c >= '0' && c <= '9'))
                        {
                            return ReadNumber();
                        }

                        throw new InvalidDataException("Unexpected JSON token '" + c + "' at index " + _pos);
                }
            }

            private Dictionary<string, object?> ReadObject()
            {
                var map = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
                _pos++; // '{'
                SkipWhitespace();
                if (_pos < _src.Length && _src[_pos] == '}')
                {
                    _pos++;
                    return map;
                }

                while (true)
                {
                    SkipWhitespace();
                    if (_pos >= _src.Length || _src[_pos] != '"')
                    {
                        throw new InvalidDataException("Expected string key in JSON object at index " + _pos);
                    }

                    string key = ReadString();
                    SkipWhitespace();
                    if (_pos >= _src.Length || _src[_pos] != ':')
                    {
                        throw new InvalidDataException("Expected ':' after key '" + key + "' at index " + _pos);
                    }

                    _pos++;
                    map[key] = ReadValue();
                    SkipWhitespace();
                    if (_pos < _src.Length && _src[_pos] == ',')
                    {
                        _pos++;
                        continue;
                    }

                    if (_pos < _src.Length && _src[_pos] == '}')
                    {
                        _pos++;
                        return map;
                    }

                    throw new InvalidDataException("Expected ',' or '}' in JSON object at index " + _pos);
                }
            }

            private List<object?> ReadArray()
            {
                var list = new List<object?>();
                _pos++; // '['
                SkipWhitespace();
                if (_pos < _src.Length && _src[_pos] == ']')
                {
                    _pos++;
                    return list;
                }

                while (true)
                {
                    list.Add(ReadValue());
                    SkipWhitespace();
                    if (_pos < _src.Length && _src[_pos] == ',')
                    {
                        _pos++;
                        continue;
                    }

                    if (_pos < _src.Length && _src[_pos] == ']')
                    {
                        _pos++;
                        return list;
                    }

                    throw new InvalidDataException("Expected ',' or ']' in JSON array at index " + _pos);
                }
            }

            private string ReadString()
            {
                _pos++; // opening '"'
                var sb = new StringBuilder();
                while (_pos < _src.Length)
                {
                    char c = _src[_pos++];
                    if (c == '"')
                    {
                        return sb.ToString();
                    }

                    if (c == '\\')
                    {
                        if (_pos >= _src.Length)
                        {
                            throw new InvalidDataException("Unterminated escape sequence in JSON string.");
                        }

                        char esc = _src[_pos++];
                        switch (esc)
                        {
                            case '"': sb.Append('"'); break;
                            case '\\': sb.Append('\\'); break;
                            case '/': sb.Append('/'); break;
                            case 'b': sb.Append('\b'); break;
                            case 'f': sb.Append('\f'); break;
                            case 'n': sb.Append('\n'); break;
                            case 'r': sb.Append('\r'); break;
                            case 't': sb.Append('\t'); break;
                            case 'u':
                                if (_pos + 4 > _src.Length)
                                {
                                    throw new InvalidDataException("Incomplete \\u escape in JSON string.");
                                }

                                string hex = _src.Substring(_pos, 4);
                                _pos += 4;
                                sb.Append((char)int.Parse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                                break;
                            default:
                                throw new InvalidDataException("Invalid JSON escape '\\" + esc + "'.");
                        }
                    }
                    else
                    {
                        sb.Append(c);
                    }
                }

                throw new InvalidDataException("Unterminated JSON string.");
            }

            private object ReadNumber()
            {
                int start = _pos;
                if (_src[_pos] == '-') _pos++;
                while (_pos < _src.Length && _src[_pos] >= '0' && _src[_pos] <= '9') _pos++;

                bool isFloat = false;
                if (_pos < _src.Length && _src[_pos] == '.')
                {
                    isFloat = true;
                    _pos++;
                    while (_pos < _src.Length && _src[_pos] >= '0' && _src[_pos] <= '9') _pos++;
                }

                if (_pos < _src.Length && (_src[_pos] == 'e' || _src[_pos] == 'E'))
                {
                    isFloat = true;
                    _pos++;
                    if (_pos < _src.Length && (_src[_pos] == '+' || _src[_pos] == '-')) _pos++;
                    while (_pos < _src.Length && _src[_pos] >= '0' && _src[_pos] <= '9') _pos++;
                }

                string token = _src.Substring(start, _pos - start);
                if (!isFloat && long.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out long lVal))
                {
                    return lVal;
                }

                return double.Parse(token, NumberStyles.Float, CultureInfo.InvariantCulture);
            }

            private void ConsumeLiteral(string literal)
            {
                if (_pos + literal.Length > _src.Length ||
                    string.CompareOrdinal(_src, _pos, literal, 0, literal.Length) != 0)
                {
                    throw new InvalidDataException("Expected JSON literal '" + literal + "' at index " + _pos);
                }

                _pos += literal.Length;
            }

            private void SkipWhitespace()
            {
                while (_pos < _src.Length)
                {
                    char c = _src[_pos];
                    if (c == ' ' || c == '\t' || c == '\r' || c == '\n')
                    {
                        _pos++;
                    }
                    else
                    {
                        break;
                    }
                }
            }
        }
    }
}
