using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Csm.Optimality.Core.Persistence;

namespace Csm.Optimality.Core.LivingBlocks
{
    /// <summary>
    /// Persistent state for Mod 3 (Living Blocks): per-lot parcel extensions, Civic R&amp;D unlocks,
    /// and endgame megaproject construction progress, serialized via KeyedSaveCodec.
    /// </summary>
    public sealed class LivingBlocksState
    {
        private readonly Dictionary<long, List<ParcelExtensionType>> _lotExtensions =
            new Dictionary<long, List<ParcelExtensionType>>();

        public long CivicInnovationPoints { get; set; }
        public int LastMonthIndex { get; set; }
        public HashSet<CivicTechId> UnlockedTechs { get; } = new HashSet<CivicTechId>();
        public Dictionary<MegaprojectId, MegaprojectProgress> Megaprojects { get; } =
            new Dictionary<MegaprojectId, MegaprojectProgress>();

        public IReadOnlyDictionary<long, List<ParcelExtensionType>> LotExtensions => _lotExtensions;

        public IReadOnlyList<ParcelExtensionType> GetLotExtensions(long lotId)
        {
            return _lotExtensions.TryGetValue(lotId, out List<ParcelExtensionType>? list) && list != null
                ? list
                : (IReadOnlyList<ParcelExtensionType>)Array.Empty<ParcelExtensionType>();
        }

        public bool TryInstallExtension(
            long lotId,
            int lotAreaSqm,
            ParcelExtensionType type,
            ref long cityTreasuryMinor,
            out string? error)
        {
            if (lotId < 0L)
            {
                error = "Lot ID must be non-negative.";
                return false;
            }

            ParcelExtensionDefinition def = ParcelExtensionCatalog.GetByType(type);
            if (!_lotExtensions.TryGetValue(lotId, out List<ParcelExtensionType>? list) || list == null)
            {
                list = new List<ParcelExtensionType>();
            }

            int existingSame = 0;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] == type) existingSame++;
            }

            if (!def.IsEligibleForLot(lotAreaSqm, existingSame))
            {
                error = lotAreaSqm < def.MinLotAreaSqm
                    ? $"Lot area {lotAreaSqm} sqm is below minimum {def.MinLotAreaSqm} sqm for {def.DisplayName}."
                    : $"Lot {lotId} already has the maximum ({def.MaxPerLot}) of {def.DisplayName}.";
                return false;
            }

            if (cityTreasuryMinor < def.UpfrontCostMinor)
            {
                error = $"Insufficient treasury for {def.DisplayName} ({cityTreasuryMinor} < {def.UpfrontCostMinor}).";
                return false;
            }

            cityTreasuryMinor -= def.UpfrontCostMinor;
            list.Add(type);
            _lotExtensions[lotId] = list;
            error = null;
            return true;
        }

        public bool RemoveExtension(long lotId, ParcelExtensionType type)
        {
            if (!_lotExtensions.TryGetValue(lotId, out List<ParcelExtensionType>? list) || list == null)
            {
                return false;
            }

            bool removed = list.Remove(type);
            if (list.Count == 0)
            {
                _lotExtensions.Remove(lotId);
            }

            return removed;
        }

        public ExtensionEffects GetLotEffects(long lotId)
        {
            if (!_lotExtensions.TryGetValue(lotId, out List<ParcelExtensionType>? list) || list == null || list.Count == 0)
            {
                return ExtensionEffects.Zero;
            }

            return ParcelExtensionCatalog.AggregateEffects(list);
        }

        public long GetTotalMonthlyUpkeepMinor()
        {
            long upkeep = 0L;
            foreach (KeyValuePair<long, List<ParcelExtensionType>> kv in _lotExtensions)
            {
                List<ParcelExtensionType> list = kv.Value;
                for (int i = 0; i < list.Count; i++)
                {
                    upkeep += ParcelExtensionCatalog.GetByType(list[i]).MonthlyUpkeepMinor;
                }
            }

            return upkeep;
        }

        public int CountInstalledExtensions(ParcelExtensionType type)
        {
            int count = 0;
            foreach (KeyValuePair<long, List<ParcelExtensionType>> kv in _lotExtensions)
            {
                List<ParcelExtensionType> list = kv.Value;
                for (int i = 0; i < list.Count; i++)
                {
                    if (list[i] == type) count++;
                }
            }

            return count;
        }

        public MegaprojectProgress GetOrCreateMegaprojectProgress(MegaprojectId id)
        {
            if (!Megaprojects.TryGetValue(id, out MegaprojectProgress? progress) || progress == null)
            {
                progress = new MegaprojectProgress(id);
                Megaprojects[id] = progress;
            }

            return progress;
        }

        public int CountCompletedMegaprojects()
        {
            int count = 0;
            foreach (KeyValuePair<MegaprojectId, MegaprojectProgress> kv in Megaprojects)
            {
                if (kv.Value.IsCompleted) count++;
            }

            return count;
        }

        public KeyedSaveBlock SaveToBlock()
        {
            var block = new KeyedSaveBlock(KeyedSaveBlock.CurrentVersion);
            block.SetInt64("lb.innovation_points", CivicInnovationPoints);
            block.SetInt32("lb.last_month", LastMonthIndex);

            // Deterministic sorted lot keys
            var sortedLotIds = new List<long>(_lotExtensions.Keys);
            sortedLotIds.Sort();
            block.SetInt32("lb.lot.count", sortedLotIds.Count);
            for (int i = 0; i < sortedLotIds.Count; i++)
            {
                long lotId = sortedLotIds[i];
                List<ParcelExtensionType> exts = _lotExtensions[lotId];
                var sortedExts = new List<ParcelExtensionType>(exts);
                sortedExts.Sort();

                string prefix = "lb.lot." + i.ToString(CultureInfo.InvariantCulture) + ".";
                block.SetInt64(prefix + "id", lotId);
                block.SetString(prefix + "exts", SerializeExtensionList(sortedExts));
            }

            // Deterministic sorted tech unlocks
            var sortedTechs = new List<CivicTechId>(UnlockedTechs);
            sortedTechs.Sort();
            for (int i = 0; i < sortedTechs.Count; i++)
            {
                CivicTechDefinition def = UniversityRdEngine.GetTech(sortedTechs[i]);
                block.SetBool("lb.tech." + def.Key, true);
            }

            // Deterministic megaproject progress
            IReadOnlyList<MegaprojectDefinition> allProjects = UniversityRdEngine.MegaprojectCatalog;
            for (int i = 0; i < allProjects.Count; i++)
            {
                MegaprojectDefinition def = allProjects[i];
                if (Megaprojects.TryGetValue(def.Id, out MegaprojectProgress? p) && p != null)
                {
                    string prefix = "lb.mega." + def.Key + ".";
                    block.SetInt64(prefix + "treasury", p.TreasuryContributedMinor);
                    block.SetInt64(prefix + "materials", p.MaterialsContributedUnits);
                    block.SetBool(prefix + "completed", p.IsCompleted);
                }
            }

            return block;
        }

        public void LoadFromBlock(KeyedSaveBlock block, SaveReadMode mode = SaveReadMode.LenientProduction)
        {
            if (block == null) throw new ArgumentNullException(nameof(block));

            var knownExactKeys = new HashSet<string>(StringComparer.Ordinal)
            {
                "lb.innovation_points",
                "lb.last_month",
                "lb.lot.count"
            };

            block.ValidateKnownKeys(
                knownExactKeys,
                new string[] { "lb.lot.", "lb.tech.", "lb.mega." },
                mode);

            if (block.TryGetInt64("lb.innovation_points", out long pts, mode))
            {
                CivicInnovationPoints = Math.Max(0L, pts);
            }

            if (block.TryGetInt32("lb.last_month", out int month, mode))
            {
                LastMonthIndex = Math.Max(0, month);
            }

            _lotExtensions.Clear();
            if (block.TryGetInt32("lb.lot.count", out int lotCount, mode) && lotCount > 0)
            {
                for (int i = 0; i < lotCount; i++)
                {
                    string prefix = "lb.lot." + i.ToString(CultureInfo.InvariantCulture) + ".";
                    if (block.TryGetInt64(prefix + "id", out long lotId, mode) &&
                        block.TryGetString(prefix + "exts", out string extCsv, mode))
                    {
                        List<ParcelExtensionType> parsed = DeserializeExtensionList(extCsv, mode);
                        if (parsed.Count > 0)
                        {
                            _lotExtensions[lotId] = parsed;
                        }
                    }
                }
            }

            UnlockedTechs.Clear();
            IReadOnlyList<CivicTechDefinition> allTechs = UniversityRdEngine.TechCatalog;
            for (int i = 0; i < allTechs.Count; i++)
            {
                CivicTechDefinition def = allTechs[i];
                if (block.TryGetBool("lb.tech." + def.Key, out bool unlocked, mode) && unlocked)
                {
                    UnlockedTechs.Add(def.Id);
                }
            }

            Megaprojects.Clear();
            IReadOnlyList<MegaprojectDefinition> allProjects = UniversityRdEngine.MegaprojectCatalog;
            for (int i = 0; i < allProjects.Count; i++)
            {
                MegaprojectDefinition def = allProjects[i];
                string prefix = "lb.mega." + def.Key + ".";
                bool hasT = block.TryGetInt64(prefix + "treasury", out long treasury, mode);
                bool hasM = block.TryGetInt64(prefix + "materials", out long materials, mode);
                bool hasC = block.TryGetBool(prefix + "completed", out bool completed, mode);
                if (hasT || hasM || hasC)
                {
                    Megaprojects[def.Id] = new MegaprojectProgress(def.Id, treasury, materials, completed);
                }
            }
        }

        private static string SerializeExtensionList(IReadOnlyList<ParcelExtensionType> exts)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < exts.Count; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append(ParcelExtensionCatalog.GetByType(exts[i]).Id);
            }

            return sb.ToString();
        }

        private static List<ParcelExtensionType> DeserializeExtensionList(string csv, SaveReadMode mode)
        {
            var result = new List<ParcelExtensionType>();
            if (string.IsNullOrWhiteSpace(csv)) return result;

            string[] parts = csv.Split(',');
            for (int i = 0; i < parts.Length; i++)
            {
                string token = parts[i].Trim();
                if (token.Length == 0) continue;

                if (ParcelExtensionCatalog.TryGetById(token, out ParcelExtensionDefinition? def) && def != null)
                {
                    result.Add(def.Type);
                }
                else if (mode == SaveReadMode.StrictTagMismatch)
                {
                    throw new SaveDecodeException($"Unknown parcel extension id '{token}' in LivingBlocks save block.");
                }
            }

            return result;
        }
    }
}
