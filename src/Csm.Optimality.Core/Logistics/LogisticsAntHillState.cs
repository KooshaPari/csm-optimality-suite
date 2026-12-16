using System;
using System.Collections.Generic;
using System.Globalization;
using Csm.Optimality.Core.AntHill;
using Csm.Optimality.Core.CivicPulse;
using Csm.Optimality.Core.Persistence;

namespace Csm.Optimality.Core.Logistics
{
    /// <summary>
    /// Deterministic KeyedSaveCodec persistence container for Mod 4 (Anno/W&amp;R Production + Ant-Hill Agents).
    /// Preserves per-lot FIFO inventory batches, in-transit truck cargo escrow, 24h commuter state,
    /// service dispatches, and exact integer conservation counters across StrictTagMismatch roundtrips.
    /// </summary>
    public sealed class LogisticsAntHillState
    {
        private static readonly HashSet<string> KnownExactKeys = new HashSet<string>(StringComparer.Ordinal)
        {
            "lh.seed",
            "lh.min_x_mm",
            "lh.max_x_mm",
            "lh.min_z_mm",
            "lh.max_z_mm",
            "lh.tick",
            "lh.imp_spend",
            "lh.tariff_rev",
            "lh.freight_sur",
            "lh.exp_rev",
            "lh.global_tariff_bp",
            "lh.global_visa_quota",
            "lh.fac_count",
            "lh.next_agent_id",
            "lh.deliv_done",
            "lh.units_done",
            "lh.comm_done",
            "lh.svc_done",
            "lh.trk_count",
            "lh.com_count",
            "lh.svc_count"
        };

        private static readonly string[] KnownPrefixes =
        {
            "lh.c.",
            "lh.fac.",
            "lh.trk.",
            "lh.com.",
            "lh.svc."
        };

        public ulong WorldSeed { get; set; } = 1UL;
        public MapBounds Bounds { get; set; } = new MapBounds(-4096f, 4096f, -4096f, 4096f);
        public AnnoWrProductionEngine Production { get; }
        public AntHillAgentEngine Agents { get; }

        public LogisticsAntHillState(
            ulong worldSeed = 1UL,
            MapBounds? bounds = null,
            AnnoWrProductionEngine? production = null,
            AntHillAgentEngine? agents = null)
        {
            WorldSeed = worldSeed;
            Bounds = bounds ?? new MapBounds(-4096f, 4096f, -4096f, 4096f);
            Production = production ?? new AnnoWrProductionEngine();
            Agents = agents ?? new AntHillAgentEngine();
        }

        public KeyedSaveBlock SaveToBlock()
        {
            var block = new KeyedSaveBlock();
            block.SetInt64("lh.seed", unchecked((long)WorldSeed));
            block.SetInt64("lh.min_x_mm", ToMm(Bounds.MinX));
            block.SetInt64("lh.max_x_mm", ToMm(Bounds.MaxX));
            block.SetInt64("lh.min_z_mm", ToMm(Bounds.MinZ));
            block.SetInt64("lh.max_z_mm", ToMm(Bounds.MaxZ));

            block.SetInt64("lh.tick", Production.TickIndex);
            block.SetInt64("lh.imp_spend", Production.CumulativeImportSpendMinor);
            block.SetInt64("lh.tariff_rev", Production.CumulativeTariffRevenueMinor);
            block.SetInt64("lh.freight_sur", Production.CumulativeFreightSurchargeMinor);
            block.SetInt64("lh.exp_rev", Production.CumulativeExportRevenueMinor);
            block.SetInt32("lh.global_tariff_bp", Production.GlobalImportTariffBp);
            block.SetInt32("lh.global_visa_quota", Production.GlobalGuestWorkerQuota);

            Production.ExportConservationCounters(
                out long[] init,
                out long[] prod,
                out long[] imp,
                out long[] cons,
                out long[] exp);

            for (int g = 0; g < LogisticsCatalog.GoodCount; g++)
            {
                string gp = "lh.c.g" + g.ToString(CultureInfo.InvariantCulture) + ".";
                block.SetInt64(gp + "init", init[g]);
                block.SetInt64(gp + "prod", prod[g]);
                block.SetInt64(gp + "imp", imp[g]);
                block.SetInt64(gp + "cons", cons[g]);
                block.SetInt64(gp + "exp", exp[g]);
            }

            // Facilities (sorted deterministically by LotId)
            var facilities = new List<FacilityNode>(Production.Facilities.Values);
            facilities.Sort((a, b) => a.LotId.CompareTo(b.LotId));
            block.SetInt32("lh.fac_count", facilities.Count);

            for (int i = 0; i < facilities.Count; i++)
            {
                FacilityNode f = facilities[i];
                string fp = "lh.fac." + i.ToString(CultureInfo.InvariantCulture) + ".";
                block.SetInt32(fp + "id", f.LotId);
                block.SetString(fp + "lbl", f.Label);
                block.SetInt32(fp + "role", (int)f.Role);
                block.SetInt32(fp + "tier", (int)f.ResidentialTier);
                block.SetInt64(fp + "x_mm", ToMm(f.WorldX));
                block.SetInt64(fp + "z_mm", ToMm(f.WorldZ));
                block.SetInt32(fp + "rnode", f.RoadNodeId);
                block.SetInt32(fp + "pgood", (int)f.PrimaryGood);
                block.SetInt32(fp + "rich", f.DepositRichnessBp);
                block.SetInt32(fp + "wrk", f.Workers);
                block.SetInt32(fp + "job", f.Jobs);
                block.SetInt32(fp + "res", f.Residents);
                block.SetBool(fp + "pdes", f.IsPlayerDesignated);
                block.SetBool(fp + "rural", f.IsRuralFarm);
                block.SetInt32(fp + "sat", f.NeedSatisfactionBp);
                block.SetInt32(fp + "pmul", f.ProductivityMultiplierBp);
                block.SetInt32(fp + "miss", f.PrimaryMissingGood.HasValue ? (int)f.PrimaryMissingGood.Value : -1);
                block.SetString(fp + "trace", f.LastCausalShortageTrace);
                block.SetInt32(fp + "sur_bp", f.SurplusThresholdBp);
                block.SetInt32(fp + "def_bp", f.DeficitThresholdBp);
                block.SetInt32(fp + "max_trk", f.MaxActiveTrucks);
                block.SetInt64(fp + "trk_cap", f.TruckCapacityUnits);
                block.SetInt32(fp + "act_trk", f.ActiveTruckCount);
                block.SetBytes(fp + "src_ids", PackIntArray(f.LinkedSourceLotIds));
                block.SetBytes(fp + "snk_ids", PackIntArray(f.LinkedSinkLotIds));
                block.SetInt32(fp + "tar_bp", f.ImportTariffBp);
                block.SetInt32(fp + "f_sur_bp", f.FreightSurchargeBp);
                block.SetInt32(fp + "visa_q", f.GuestWorkerVisaQuota);
                block.SetInt32(fp + "act_gw", f.ActiveGuestWorkers);

                var slots = new List<LotInventorySlot>(f.Inventory.Values);
                slots.Sort((a, b) => ((int)a.Good).CompareTo((int)b.Good));
                block.SetInt32(fp + "slot_n", slots.Count);
                for (int s = 0; s < slots.Count; s++)
                {
                    LotInventorySlot slot = slots[s];
                    string sp = fp + "s" + s.ToString(CultureInfo.InvariantCulture) + ".";
                    block.SetInt32(sp + "g", (int)slot.Good);
                    block.SetInt64(sp + "cap", slot.CapacityUnits);
                    block.SetInt64(sp + "esc", slot.IncomingEscrowUnits);
                    block.SetInt32(sp + "bn", slot.Batches.Count);
                    for (int b = 0; b < slot.Batches.Count; b++)
                    {
                        FifoCargoBatch batch = slot.Batches[b];
                        string bp = sp + "b" + b.ToString(CultureInfo.InvariantCulture) + ".";
                        block.SetInt64(bp + "u", batch.Units);
                        block.SetInt64(bp + "c", batch.UnitCostMinor);
                        block.SetInt32(bp + "src", batch.SourceLotId);
                    }
                }
            }

            // AntHill Agents
            block.SetInt32("lh.next_agent_id", Agents.NextAgentId);
            block.SetInt32("lh.deliv_done", Agents.TotalDeliveriesCompleted);
            block.SetInt64("lh.units_done", Agents.TotalCargoUnitsDelivered);
            block.SetInt32("lh.comm_done", Agents.TotalCommuterTripsCompleted);
            block.SetInt32("lh.svc_done", Agents.TotalServiceDispatchesCompleted);

            var trucks = new List<FreightTruck>(Agents.FreightTrucks);
            trucks.Sort((a, b) => a.AgentId.CompareTo(b.AgentId));
            block.SetInt32("lh.trk_count", trucks.Count);
            for (int i = 0; i < trucks.Count; i++)
            {
                FreightTruck t = trucks[i];
                string tp = "lh.trk." + i.ToString(CultureInfo.InvariantCulture) + ".";
                block.SetInt32(tp + "id", t.AgentId);
                block.SetString(tp + "lbl", t.Label);
                block.SetInt32(tp + "do_id", t.DistributionOfficeLotId);
                block.SetInt32(tp + "o_id", t.OriginLotId);
                block.SetString(tp + "o_lbl", t.OriginLabel);
                block.SetInt32(tp + "d_id", t.DestinationLotId);
                block.SetString(tp + "d_lbl", t.DestinationLabel);
                block.SetInt32(tp + "good", (int)t.Good);
                block.SetInt64(tp + "qty", t.QuantityUnits);
                block.SetInt64(tp + "cost", t.CargoCostMinor);
                block.SetBool(tp + "imp", t.IsImportFromCustoms);
                block.SetBool(tp + "exp", t.IsExportToCustoms);
                block.SetInt32(tp + "s_node", t.StartNodeId);
                block.SetInt32(tp + "t_node", t.TargetNodeId);
                block.SetBytes(tp + "edges", PackIntArray(t.EdgeIds));
                block.SetInt32(tp + "cur", t.CurrentEdgeCursor);
                block.SetInt32(tp + "prog", t.EdgeProgressBp);
                SaveVec3(block, tp + "pos.", t.Position);
                SaveVec3(block, tp + "fwd.", t.Forward);
                block.SetInt32(tp + "elap_ms", (int)Math.Round(t.ElapsedTravelSeconds * 1000f));
                block.SetInt32(tp + "est_ms", (int)Math.Round(t.EstimatedTotalSeconds * 1000f));
                block.SetInt32(tp + "cong", t.CurrentCongestionBp);
                block.SetInt32(tp + "bjunc", t.BottleneckJunctionId);
                block.SetInt32(tp + "bcong", t.BottleneckCongestionBp);
            }

            var commuters = new List<PersistentCommuter>(Agents.Commuters);
            commuters.Sort((a, b) => a.AgentId.CompareTo(b.AgentId));
            block.SetInt32("lh.com_count", commuters.Count);
            for (int i = 0; i < commuters.Count; i++)
            {
                PersistentCommuter c = commuters[i];
                string cp = "lh.com." + i.ToString(CultureInfo.InvariantCulture) + ".";
                block.SetInt32(cp + "id", c.AgentId);
                block.SetString(cp + "name", c.CitizenName);
                block.SetInt32(cp + "tier", (int)c.Tier);
                block.SetInt32(cp + "h_id", c.HomeLotId);
                block.SetString(cp + "h_lbl", c.HomeLabel);
                block.SetInt32(cp + "h_node", c.HomeNodeId);
                block.SetInt32(cp + "w_id", c.WorkLotId);
                block.SetString(cp + "w_lbl", c.WorkLabel);
                block.SetInt32(cp + "w_node", c.WorkNodeId);
                block.SetInt32(cp + "s_id", c.ShopLotId);
                block.SetString(cp + "s_lbl", c.ShopLabel);
                block.SetInt32(cp + "s_node", c.ShopNodeId);
                block.SetInt32(cp + "ws", c.WorkStartMinuteOfDay);
                block.SetInt32(cp + "we", c.WorkEndMinuteOfDay);
                block.SetInt32(cp + "sdur", c.ShopDurationMinutes);
                block.SetInt32(cp + "ldisp", c.LastDispatchMinuteOfDay);
                block.SetInt32(cp + "leg", (int)c.CurrentLeg);
                block.SetBytes(cp + "edges", PackIntArray(c.EdgeIds));
                block.SetInt32(cp + "cur", c.CurrentEdgeCursor);
                block.SetInt32(cp + "prog", c.EdgeProgressBp);
                SaveVec3(block, cp + "pos.", c.Position);
                SaveVec3(block, cp + "fwd.", c.Forward);
                block.SetInt32(cp + "elap_ms", (int)Math.Round(c.CurrentLegElapsedSeconds * 1000f));
                block.SetInt32(cp + "last_s", c.LastCompletedTripSeconds);
                block.SetInt32(cp + "cong", c.CurrentCongestionBp);
                block.SetInt32(cp + "bjunc", c.BottleneckJunctionId);
                block.SetInt32(cp + "bcong", c.BottleneckCongestionBp);
                block.SetInt32(cp + "trips", c.TripsCompleted);
            }

            var services = new List<ServiceDispatch>(Agents.ServiceDispatches);
            services.Sort((a, b) => a.AgentId.CompareTo(b.AgentId));
            block.SetInt32("lh.svc_count", services.Count);
            for (int i = 0; i < services.Count; i++)
            {
                ServiceDispatch s = services[i];
                string sp = "lh.svc." + i.ToString(CultureInfo.InvariantCulture) + ".";
                block.SetInt32(sp + "id", s.AgentId);
                block.SetInt32(sp + "kind", (int)s.Kind);
                block.SetString(sp + "lbl", s.Label);
                block.SetInt32(sp + "o_id", s.OriginLotId);
                block.SetString(sp + "o_lbl", s.OriginLabel);
                block.SetInt32(sp + "d_id", s.DestinationLotId);
                block.SetString(sp + "d_lbl", s.DestinationLabel);
                block.SetInt32(sp + "s_node", s.StartNodeId);
                block.SetInt32(sp + "t_node", s.TargetNodeId);
                block.SetBool(sp + "ret", s.ReturningToBase);
                block.SetBytes(sp + "edges", PackIntArray(s.EdgeIds));
                block.SetInt32(sp + "cur", s.CurrentEdgeCursor);
                block.SetInt32(sp + "prog", s.EdgeProgressBp);
                SaveVec3(block, sp + "pos.", s.Position);
                SaveVec3(block, sp + "fwd.", s.Forward);
                block.SetInt32(sp + "elap_ms", (int)Math.Round(s.ElapsedSeconds * 1000f));
                block.SetInt32(sp + "cong", s.CurrentCongestionBp);
                block.SetInt32(sp + "bjunc", s.BottleneckJunctionId);
                block.SetInt32(sp + "bcong", s.BottleneckCongestionBp);
                block.SetInt32(sp + "done", s.DispatchesCompleted);
            }

            return block;
        }

        public void LoadFromBlock(KeyedSaveBlock block, SaveReadMode mode = SaveReadMode.LenientProduction)
        {
            if (block == null) throw new ArgumentNullException(nameof(block));
            block.ValidateKnownKeys(KnownExactKeys, KnownPrefixes, mode);

            Production.Clear();
            Agents.Clear();

            if (block.TryGetInt64("lh.seed", out long seedVal, mode))
            {
                WorldSeed = unchecked((ulong)seedVal);
            }

            if (block.TryGetInt64("lh.min_x_mm", out long minX, mode) &&
                block.TryGetInt64("lh.max_x_mm", out long maxX, mode) &&
                block.TryGetInt64("lh.min_z_mm", out long minZ, mode) &&
                block.TryGetInt64("lh.max_z_mm", out long maxZ, mode) &&
                maxX > minX && maxZ > minZ)
            {
                Bounds = new MapBounds(FromMm(minX), FromMm(maxX), FromMm(minZ), FromMm(maxZ));
            }

            if (block.TryGetInt64("lh.tick", out long tick, mode)) Production.TickIndex = Math.Max(0L, tick);
            if (block.TryGetInt64("lh.imp_spend", out long impSpend, mode)) Production.CumulativeImportSpendMinor = impSpend;
            if (block.TryGetInt64("lh.tariff_rev", out long tariffRev, mode)) Production.CumulativeTariffRevenueMinor = tariffRev;
            if (block.TryGetInt64("lh.freight_sur", out long freightSur, mode)) Production.CumulativeFreightSurchargeMinor = freightSur;
            if (block.TryGetInt64("lh.exp_rev", out long expRev, mode)) Production.CumulativeExportRevenueMinor = expRev;
            if (block.TryGetInt32("lh.global_tariff_bp", out int gTariff, mode)) Production.GlobalImportTariffBp = Math.Clamp(gTariff, 0, 4000);
            if (block.TryGetInt32("lh.global_visa_quota", out int gVisa, mode)) Production.GlobalGuestWorkerQuota = Math.Clamp(gVisa, 0, 50000);

            int facCount = block.TryGetInt32("lh.fac_count", out int fc, mode) ? Math.Max(0, fc) : 0;
            for (int i = 0; i < facCount; i++)
            {
                string fp = "lh.fac." + i.ToString(CultureInfo.InvariantCulture) + ".";
                if (!block.TryGetInt32(fp + "id", out int lotId, mode)) continue;

                string label = block.TryGetString(fp + "lbl", out string l, mode) ? l : $"Lot #{lotId}";
                FacilityRole role = block.TryGetInt32(fp + "role", out int r, mode) ? (FacilityRole)r : FacilityRole.Extractor;
                ResidentialTier tier = block.TryGetInt32(fp + "tier", out int tr, mode) ? (ResidentialTier)tr : ResidentialTier.None;
                float wx = block.TryGetInt64(fp + "x_mm", out long xmm, mode) ? FromMm(xmm) : 0f;
                float wz = block.TryGetInt64(fp + "z_mm", out long zmm, mode) ? FromMm(zmm) : 0f;
                LogisticsGood pGood = block.TryGetInt32(fp + "pgood", out int pg, mode) ? (LogisticsGood)Math.Clamp(pg, 0, LogisticsCatalog.GoodCount - 1) : LogisticsGood.Grain;

                var node = new FacilityNode(lotId, label, role, wx, wz, pGood, tier);
                if (block.TryGetInt32(fp + "rnode", out int rn, mode)) node.RoadNodeId = rn;
                if (block.TryGetInt32(fp + "rich", out int rich, mode)) node.DepositRichnessBp = rich;
                if (block.TryGetInt32(fp + "wrk", out int wrk, mode)) node.Workers = wrk;
                if (block.TryGetInt32(fp + "job", out int job, mode)) node.Jobs = job;
                if (block.TryGetInt32(fp + "res", out int res, mode)) node.Residents = res;
                if (block.TryGetBool(fp + "pdes", out bool pdes, mode)) node.IsPlayerDesignated = pdes;
                if (block.TryGetBool(fp + "rural", out bool rural, mode)) node.IsRuralFarm = rural;
                if (block.TryGetInt32(fp + "sat", out int sat, mode)) node.NeedSatisfactionBp = sat;
                if (block.TryGetInt32(fp + "pmul", out int pmul, mode)) node.ProductivityMultiplierBp = pmul;
                if (block.TryGetInt32(fp + "miss", out int miss, mode) && miss >= 0 && miss < LogisticsCatalog.GoodCount)
                {
                    node.PrimaryMissingGood = (LogisticsGood)miss;
                }
                if (block.TryGetString(fp + "trace", out string trace, mode)) node.LastCausalShortageTrace = trace;
                if (block.TryGetInt32(fp + "sur_bp", out int surBp, mode)) node.SurplusThresholdBp = surBp;
                if (block.TryGetInt32(fp + "def_bp", out int defBp, mode)) node.DeficitThresholdBp = defBp;
                if (block.TryGetInt32(fp + "max_trk", out int maxTrk, mode)) node.MaxActiveTrucks = maxTrk;
                if (block.TryGetInt64(fp + "trk_cap", out long trkCap, mode)) node.TruckCapacityUnits = trkCap;
                if (block.TryGetInt32(fp + "act_trk", out int actTrk, mode)) node.ActiveTruckCount = actTrk;
                if (block.TryGetBytes(fp + "src_ids", out byte[] srcIds, mode)) node.LinkedSourceLotIds.AddRange(UnpackIntArray(srcIds));
                if (block.TryGetBytes(fp + "snk_ids", out byte[] snkIds, mode)) node.LinkedSinkLotIds.AddRange(UnpackIntArray(snkIds));
                if (block.TryGetInt32(fp + "tar_bp", out int tarBp, mode)) node.ImportTariffBp = tarBp;
                if (block.TryGetInt32(fp + "f_sur_bp", out int fSurBp, mode)) node.FreightSurchargeBp = fSurBp;
                if (block.TryGetInt32(fp + "visa_q", out int visaQ, mode)) node.GuestWorkerVisaQuota = visaQ;
                if (block.TryGetInt32(fp + "act_gw", out int actGw, mode)) node.ActiveGuestWorkers = actGw;

                int slotCount = block.TryGetInt32(fp + "slot_n", out int sn, mode) ? Math.Max(0, sn) : 0;
                for (int s = 0; s < slotCount; s++)
                {
                    string sp = fp + "s" + s.ToString(CultureInfo.InvariantCulture) + ".";
                    if (!block.TryGetInt32(sp + "g", out int sg, mode)) continue;
                    LogisticsGood good = (LogisticsGood)Math.Clamp(sg, 0, LogisticsCatalog.GoodCount - 1);
                    long cap = block.TryGetInt64(sp + "cap", out long sc, mode) ? sc : 160L;
                    long esc = block.TryGetInt64(sp + "esc", out long se, mode) ? se : 0L;
                    LotInventorySlot slot = node.GetOrCreateSlot(good, cap);
                    slot.Clear();
                    slot.CapacityUnits = Math.Max(1L, cap);
                    slot.IncomingEscrowUnits = Math.Max(0L, esc);

                    int batchCount = block.TryGetInt32(sp + "bn", out int bn, mode) ? Math.Max(0, bn) : 0;
                    for (int b = 0; b < batchCount; b++)
                    {
                        string bp = sp + "b" + b.ToString(CultureInfo.InvariantCulture) + ".";
                        long u = block.TryGetInt64(bp + "u", out long bu, mode) ? bu : 0L;
                        long c = block.TryGetInt64(bp + "c", out long bc, mode) ? bc : 0L;
                        int src = block.TryGetInt32(bp + "src", out int bs, mode) ? bs : lotId;
                        if (u > 0L)
                        {
                            slot.Enqueue(u, c, src, allowOverCapacity: true);
                        }
                    }
                }

                Production.AddOrUpdateFacility(node);
            }

            // Import exact conservation counters AFTER adding facilities so initial stock is never double-counted
            var init = new long[LogisticsCatalog.GoodCount];
            var prod = new long[LogisticsCatalog.GoodCount];
            var imp = new long[LogisticsCatalog.GoodCount];
            var cons = new long[LogisticsCatalog.GoodCount];
            var exp = new long[LogisticsCatalog.GoodCount];
            for (int g = 0; g < LogisticsCatalog.GoodCount; g++)
            {
                string gp = "lh.c.g" + g.ToString(CultureInfo.InvariantCulture) + ".";
                if (block.TryGetInt64(gp + "init", out long iv, mode)) init[g] = iv;
                if (block.TryGetInt64(gp + "prod", out long pv, mode)) prod[g] = pv;
                if (block.TryGetInt64(gp + "imp", out long mv, mode)) imp[g] = mv;
                if (block.TryGetInt64(gp + "cons", out long cv, mode)) cons[g] = cv;
                if (block.TryGetInt64(gp + "exp", out long xv, mode)) exp[g] = xv;
            }
            Production.ImportConservationCounters(init, prod, imp, cons, exp);

            if (block.TryGetInt32("lh.next_agent_id", out int nextAid, mode)) Agents.NextAgentId = Math.Max(1, nextAid);
            if (block.TryGetInt32("lh.deliv_done", out int delDone, mode)) Agents.TotalDeliveriesCompleted = Math.Max(0, delDone);
            if (block.TryGetInt64("lh.units_done", out long unitsDone, mode)) Agents.TotalCargoUnitsDelivered = Math.Max(0L, unitsDone);
            if (block.TryGetInt32("lh.comm_done", out int commDone, mode)) Agents.TotalCommuterTripsCompleted = Math.Max(0, commDone);
            if (block.TryGetInt32("lh.svc_done", out int svcDone, mode)) Agents.TotalServiceDispatchesCompleted = Math.Max(0, svcDone);

            int trkCount = block.TryGetInt32("lh.trk_count", out int tc, mode) ? Math.Max(0, tc) : 0;
            for (int i = 0; i < trkCount; i++)
            {
                string tp = "lh.trk." + i.ToString(CultureInfo.InvariantCulture) + ".";
                if (!block.TryGetInt32(tp + "id", out int id, mode)) continue;
                string lbl = block.TryGetString(tp + "lbl", out string tl, mode) ? tl : $"Truck #{id}";
                int doId = block.TryGetInt32(tp + "do_id", out int doi, mode) ? doi : -1;
                int oId = block.TryGetInt32(tp + "o_id", out int oi, mode) ? oi : -1;
                string oLbl = block.TryGetString(tp + "o_lbl", out string ol, mode) ? ol : string.Empty;
                int dId = block.TryGetInt32(tp + "d_id", out int di, mode) ? di : -1;
                string dLbl = block.TryGetString(tp + "d_lbl", out string dl, mode) ? dl : string.Empty;
                LogisticsGood good = block.TryGetInt32(tp + "good", out int tg, mode) ? (LogisticsGood)Math.Clamp(tg, 0, LogisticsCatalog.GoodCount - 1) : LogisticsGood.Grain;
                long qty = block.TryGetInt64(tp + "qty", out long tq, mode) ? tq : 0L;
                long cost = block.TryGetInt64(tp + "cost", out long tcost, mode) ? tcost : 0L;
                bool isImp = block.TryGetBool(tp + "imp", out bool timp, mode) && timp;
                bool isExp = block.TryGetBool(tp + "exp", out bool texp, mode) && texp;
                int sNode = block.TryGetInt32(tp + "s_node", out int sn, mode) ? sn : -1;
                int tNode = block.TryGetInt32(tp + "t_node", out int tn, mode) ? tn : -1;
                int[] edges = block.TryGetBytes(tp + "edges", out byte[] eb, mode) ? UnpackIntArray(eb) : Array.Empty<int>();
                int cur = block.TryGetInt32(tp + "cur", out int cIdx, mode) ? cIdx : 0;
                int prog = block.TryGetInt32(tp + "prog", out int pr, mode) ? pr : 0;
                Vec3F pos = LoadVec3(block, tp + "pos.", mode, Vec3F.Zero);
                Vec3F fwd = LoadVec3(block, tp + "fwd.", mode, new Vec3F(0f, 0f, 1f));
                float elap = block.TryGetInt32(tp + "elap_ms", out int ems, mode) ? ems / 1000f : 0f;
                float est = block.TryGetInt32(tp + "est_ms", out int stms, mode) ? stms / 1000f : 1f;
                int cong = block.TryGetInt32(tp + "cong", out int cg, mode) ? cg : 0;
                int bj = block.TryGetInt32(tp + "bjunc", out int bji, mode) ? bji : -1;
                int bc = block.TryGetInt32(tp + "bcong", out int bci, mode) ? bci : 0;

                var truck = new FreightTruck(id, lbl, doId, oId, oLbl, dId, dLbl, good, qty, cost, isImp, isExp, sNode, tNode, edges, est, bj, bc, pos, fwd)
                {
                    CurrentEdgeCursor = cur,
                    EdgeProgressBp = prog,
                    ElapsedTravelSeconds = elap,
                    CurrentCongestionBp = cong
                };
                Agents.AddRestoredTruck(truck);
            }

            int comCount = block.TryGetInt32("lh.com_count", out int cc, mode) ? Math.Max(0, cc) : 0;
            for (int i = 0; i < comCount; i++)
            {
                string cp = "lh.com." + i.ToString(CultureInfo.InvariantCulture) + ".";
                if (!block.TryGetInt32(cp + "id", out int id, mode)) continue;
                string name = block.TryGetString(cp + "name", out string cn, mode) ? cn : $"Citizen #{id}";
                ResidentialTier tier = block.TryGetInt32(cp + "tier", out int tr, mode) ? (ResidentialTier)tr : ResidentialTier.LowClass;
                int hId = block.TryGetInt32(cp + "h_id", out int hi, mode) ? hi : 0;
                string hLbl = block.TryGetString(cp + "h_lbl", out string hl, mode) ? hl : string.Empty;
                int hNode = block.TryGetInt32(cp + "h_node", out int hn, mode) ? hn : -1;
                int wId = block.TryGetInt32(cp + "w_id", out int wi, mode) ? wi : 0;
                string wLbl = block.TryGetString(cp + "w_lbl", out string wl, mode) ? wl : string.Empty;
                int wNode = block.TryGetInt32(cp + "w_node", out int wn, mode) ? wn : -1;
                int sId = block.TryGetInt32(cp + "s_id", out int si, mode) ? si : 0;
                string sLbl = block.TryGetString(cp + "s_lbl", out string sl, mode) ? sl : string.Empty;
                int sNode = block.TryGetInt32(cp + "s_node", out int sn, mode) ? sn : -1;
                int ws = block.TryGetInt32(cp + "ws", out int wsi, mode) ? wsi : 480;
                int we = block.TryGetInt32(cp + "we", out int wei, mode) ? wei : 1020;
                int sdur = block.TryGetInt32(cp + "sdur", out int sdi, mode) ? sdi : 35;
                int ldisp = block.TryGetInt32(cp + "ldisp", out int ldi, mode) ? ldi : -1;
                CommuterTripLeg leg = block.TryGetInt32(cp + "leg", out int lg, mode) ? (CommuterTripLeg)lg : CommuterTripLeg.AtHome;
                int[] edges = block.TryGetBytes(cp + "edges", out byte[] eb, mode) ? UnpackIntArray(eb) : Array.Empty<int>();
                int cur = block.TryGetInt32(cp + "cur", out int cIdx, mode) ? cIdx : 0;
                int prog = block.TryGetInt32(cp + "prog", out int pr, mode) ? pr : 0;
                Vec3F pos = LoadVec3(block, cp + "pos.", mode, Vec3F.Zero);
                Vec3F fwd = LoadVec3(block, cp + "fwd.", mode, new Vec3F(0f, 0f, 1f));
                float elap = block.TryGetInt32(cp + "elap_ms", out int ems, mode) ? ems / 1000f : 0f;
                int lastS = block.TryGetInt32(cp + "last_s", out int lsi, mode) ? lsi : 0;
                int cong = block.TryGetInt32(cp + "cong", out int cg, mode) ? cg : 0;
                int bj = block.TryGetInt32(cp + "bjunc", out int bji, mode) ? bji : -1;
                int bc = block.TryGetInt32(cp + "bcong", out int bci, mode) ? bci : 0;
                int trips = block.TryGetInt32(cp + "trips", out int tps, mode) ? tps : 0;

                var com = new PersistentCommuter(id, name, tier, hId, hLbl, hNode, wId, wLbl, wNode, sId, sLbl, sNode, ws, we, sdur, pos)
                {
                    LastDispatchMinuteOfDay = ldisp,
                    CurrentLeg = leg,
                    EdgeIds = edges,
                    CurrentEdgeCursor = cur,
                    EdgeProgressBp = prog,
                    Forward = fwd,
                    CurrentLegElapsedSeconds = elap,
                    LastCompletedTripSeconds = lastS,
                    CurrentCongestionBp = cong,
                    BottleneckJunctionId = bj,
                    BottleneckCongestionBp = bc,
                    TripsCompleted = trips
                };
                Agents.AddRestoredCommuter(com);
            }

            int svcCount = block.TryGetInt32("lh.svc_count", out int scnt, mode) ? Math.Max(0, scnt) : 0;
            for (int i = 0; i < svcCount; i++)
            {
                string sp = "lh.svc." + i.ToString(CultureInfo.InvariantCulture) + ".";
                if (!block.TryGetInt32(sp + "id", out int id, mode)) continue;
                ServiceDispatchKind kind = block.TryGetInt32(sp + "kind", out int k, mode) ? (ServiceDispatchKind)k : ServiceDispatchKind.Maintenance;
                string lbl = block.TryGetString(sp + "lbl", out string sl, mode) ? sl : $"{kind} #{id}";
                int oId = block.TryGetInt32(sp + "o_id", out int oi, mode) ? oi : -1;
                string oLbl = block.TryGetString(sp + "o_lbl", out string ol, mode) ? ol : string.Empty;
                int dId = block.TryGetInt32(sp + "d_id", out int di, mode) ? di : -1;
                string dLbl = block.TryGetString(sp + "d_lbl", out string dl, mode) ? dl : string.Empty;
                int sNode = block.TryGetInt32(sp + "s_node", out int sn, mode) ? sn : -1;
                int tNode = block.TryGetInt32(sp + "t_node", out int tn, mode) ? tn : -1;
                bool ret = block.TryGetBool(sp + "ret", out bool rVal, mode) && rVal;
                int[] edges = block.TryGetBytes(sp + "edges", out byte[] eb, mode) ? UnpackIntArray(eb) : Array.Empty<int>();
                int cur = block.TryGetInt32(sp + "cur", out int cIdx, mode) ? cIdx : 0;
                int prog = block.TryGetInt32(sp + "prog", out int pr, mode) ? pr : 0;
                Vec3F pos = LoadVec3(block, sp + "pos.", mode, Vec3F.Zero);
                Vec3F fwd = LoadVec3(block, sp + "fwd.", mode, new Vec3F(0f, 0f, 1f));
                float elap = block.TryGetInt32(sp + "elap_ms", out int ems, mode) ? ems / 1000f : 0f;
                int cong = block.TryGetInt32(sp + "cong", out int cg, mode) ? cg : 0;
                int bj = block.TryGetInt32(sp + "bjunc", out int bji, mode) ? bji : -1;
                int bc = block.TryGetInt32(sp + "bcong", out int bci, mode) ? bci : 0;
                int done = block.TryGetInt32(sp + "done", out int dn, mode) ? dn : 0;

                var svc = new ServiceDispatch(id, kind, lbl, oId, oLbl, dId, dLbl, sNode, tNode, edges, bj, bc, pos, fwd)
                {
                    ReturningToBase = ret,
                    CurrentEdgeCursor = cur,
                    EdgeProgressBp = prog,
                    ElapsedSeconds = elap,
                    CurrentCongestionBp = cong,
                    DispatchesCompleted = done
                };
                Agents.AddRestoredService(svc);
            }
        }

        private static void SaveVec3(KeyedSaveBlock block, string prefix, Vec3F v)
        {
            block.SetInt64(prefix + "x", ToMm(v.X));
            block.SetInt64(prefix + "y", ToMm(v.Y));
            block.SetInt64(prefix + "z", ToMm(v.Z));
        }

        private static Vec3F LoadVec3(KeyedSaveBlock block, string prefix, SaveReadMode mode, Vec3F fallback)
        {
            if (block.TryGetInt64(prefix + "x", out long x, mode) &&
                block.TryGetInt64(prefix + "y", out long y, mode) &&
                block.TryGetInt64(prefix + "z", out long z, mode))
            {
                return new Vec3F(FromMm(x), FromMm(y), FromMm(z));
            }

            return fallback;
        }

        private static long ToMm(float meters) => (long)Math.Round(meters * 1000.0);
        private static float FromMm(long mm) => mm / 1000f;

        private static byte[] PackIntArray(IReadOnlyList<int> items)
        {
            if (items == null || items.Count == 0)
            {
                return Array.Empty<byte>();
            }

            var bytes = new byte[items.Count * 4];
            for (int i = 0; i < items.Count; i++)
            {
                int v = items[i];
                int off = i * 4;
                bytes[off] = (byte)(v & 0xFF);
                bytes[off + 1] = (byte)((v >> 8) & 0xFF);
                bytes[off + 2] = (byte)((v >> 16) & 0xFF);
                bytes[off + 3] = (byte)((v >> 24) & 0xFF);
            }

            return bytes;
        }

        private static int[] UnpackIntArray(byte[] bytes)
        {
            if (bytes == null || bytes.Length < 4)
            {
                return Array.Empty<int>();
            }

            int count = bytes.Length / 4;
            var arr = new int[count];
            for (int i = 0; i < count; i++)
            {
                int off = i * 4;
                arr[i] = bytes[off] | (bytes[off + 1] << 8) | (bytes[off + 2] << 16) | (bytes[off + 3] << 24);
            }

            return arr;
        }
    }
}
