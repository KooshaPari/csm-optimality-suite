using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;
using Wsii.Civis.Core;

namespace Csm.CivisMetropolis.Mod.Data
{
    /// <summary>
    /// Weapon Control Order (WCON) governing engagement authorization.
    /// </summary>
    public enum WeaponControlOrder : byte
    {
        Free = 0,
        Tight = 1,
        Hold = 2
    }

    /// <summary>
    /// 4-tier direct-control authority preserving the Anti-X4 Guarantee:
    /// placing one battalion into PlayerDirect NEVER stalls or cancels sibling formations.
    /// </summary>
    public enum DirectControlAuthority : byte
    {
        AiDoctrine = 0,
        PlayerRts = 1,
        PlayerDirect = 2
    }

    public sealed class UnitTacticalState
    {
        public uint UnitId;
        public string RosterId = "mbt_abrams_m1a2";
        public WeaponControlOrder Wcon = WeaponControlOrder.Tight;
        public DirectControlAuthority Authority = DirectControlAuthority.AiDoctrine;
    }

    public sealed class CivisOverlayFlags
    {
        public bool ShowBorders = true;
        public bool ShowSupplyRoutes = true;
        public bool ShowRadarRings = true;
        public bool ShowUnits = true;
    }

    /// <summary>
    /// Manages WCON &amp; Direct-Control Authority per unit while strictly enforcing the Anti-X4 Guarantee:
    /// at most one unit holds PlayerDirect at any moment, and promoting a unit to PlayerDirect never
    /// changes sibling battalions out of AiDoctrine/PlayerRts.
    /// </summary>
    public sealed class TacticalAuthorityRegistry
    {
        private readonly Dictionary<uint, UnitTacticalState> _units = new Dictionary<uint, UnitTacticalState>();

        public WeaponControlOrder GlobalDefaultWcon { get; set; } = WeaponControlOrder.Tight;
        public uint? ActiveDirectUnitId { get; private set; }

        public UnitTacticalState GetOrCreate(uint unitId, string defaultRosterId = "mbt_abrams_m1a2")
        {
            if (!_units.TryGetValue(unitId, out UnitTacticalState? state))
            {
                state = new UnitTacticalState
                {
                    UnitId = unitId,
                    RosterId = defaultRosterId,
                    Wcon = GlobalDefaultWcon,
                    Authority = DirectControlAuthority.AiDoctrine
                };
                _units[unitId] = state;
            }

            return state;
        }

        public void SetGlobalWcon(WeaponControlOrder wcon)
        {
            GlobalDefaultWcon = wcon;
            foreach (UnitTacticalState u in _units.Values)
            {
                u.Wcon = wcon;
            }
        }

        public void SetUnitWcon(uint unitId, WeaponControlOrder wcon)
        {
            GetOrCreate(unitId).Wcon = wcon;
        }

        /// <summary>
        /// Assigns authority to a unit while preserving sibling autonomy (Anti-X4 Guarantee):
        /// if another unit previously held PlayerDirect, only that previous unit returns to PlayerRts;
        /// all AiDoctrine sibling formations remain untouched and active.
        /// </summary>
        public void SetUnitAuthority(uint unitId, DirectControlAuthority authority)
        {
            UnitTacticalState target = GetOrCreate(unitId);

            if (authority == DirectControlAuthority.PlayerDirect)
            {
                if (ActiveDirectUnitId.HasValue && ActiveDirectUnitId.Value != unitId &&
                    _units.TryGetValue(ActiveDirectUnitId.Value, out UnitTacticalState? prev))
                {
                    prev.Authority = DirectControlAuthority.PlayerRts;
                }

                target.Authority = DirectControlAuthority.PlayerDirect;
                ActiveDirectUnitId = unitId;
                return;
            }

            target.Authority = authority;
            if (ActiveDirectUnitId.HasValue && ActiveDirectUnitId.Value == unitId)
            {
                ActiveDirectUnitId = null;
            }
        }

        public int CountAutonomousSiblings(uint? excludeUnitId = null)
        {
            int count = 0;
            foreach (UnitTacticalState u in _units.Values)
            {
                if (excludeUnitId.HasValue && u.UnitId == excludeUnitId.Value)
                {
                    continue;
                }

                if (u.Authority == DirectControlAuthority.AiDoctrine || u.Authority == DirectControlAuthority.PlayerRts)
                {
                    count++;
                }
            }

            return count;
        }

        public void Clear()
        {
            _units.Clear();
            ActiveDirectUnitId = null;
        }
    }

    /// <summary>
    /// Immutable warfare summary published for CivicPulse MCP/HTTP snapshots and companion mods.
    /// </summary>
    public sealed class CivisWarfareSummary
    {
        public string ModVersion { get; }
        public string CoreVersion { get; }
        public string ActiveRosterPack { get; }
        public float WorldSizeMeters { get; }
        public int GridDimension { get; }
        public long CurrentTick { get; }
        public int PolityCount { get; }
        public int ActiveWars { get; }
        public int SiteCount { get; }
        public int UnitCount { get; }
        public int ActiveConvoyCount { get; }
        public float RoadCongestionPercent { get; }
        public WeaponControlOrder GlobalWcon { get; }
        public uint? ActiveDirectUnitId { get; }
        public string StateChecksum { get; }
        public long UpdatedAtUnixMs { get; }

        public CivisWarfareSummary(
            string modVersion,
            string coreVersion,
            string activeRosterPack,
            float worldSizeMeters,
            int gridDimension,
            long currentTick,
            int polityCount,
            int activeWars,
            int siteCount,
            int unitCount,
            int activeConvoyCount,
            float roadCongestionPercent,
            WeaponControlOrder globalWcon,
            uint? activeDirectUnitId,
            string stateChecksum,
            long updatedAtUnixMs)
        {
            ModVersion = modVersion;
            CoreVersion = coreVersion;
            ActiveRosterPack = activeRosterPack;
            WorldSizeMeters = worldSizeMeters;
            GridDimension = gridDimension;
            CurrentTick = currentTick;
            PolityCount = polityCount;
            ActiveWars = activeWars;
            SiteCount = siteCount;
            UnitCount = unitCount;
            ActiveConvoyCount = activeConvoyCount;
            RoadCongestionPercent = roadCongestionPercent;
            GlobalWcon = globalWcon;
            ActiveDirectUnitId = activeDirectUnitId;
            StateChecksum = stateChecksum;
            UpdatedAtUnixMs = updatedAtUnixMs;
        }

        public string ToJson()
        {
            var sb = new StringBuilder(512);
            sb.Append('{');
            sb.Append("\"modVersion\":").Append(JsonEscape(ModVersion));
            sb.Append(",\"coreVersion\":").Append(JsonEscape(CoreVersion));
            sb.Append(",\"activeRosterPack\":").Append(JsonEscape(ActiveRosterPack));
            sb.Append(",\"worldSizeMeters\":").Append(WorldSizeMeters.ToString("0.0", CultureInfo.InvariantCulture));
            sb.Append(",\"gridDimension\":").Append(GridDimension.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"currentTick\":").Append(CurrentTick.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"polityCount\":").Append(PolityCount.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"activeWars\":").Append(ActiveWars.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"siteCount\":").Append(SiteCount.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"unitCount\":").Append(UnitCount.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"activeConvoyCount\":").Append(ActiveConvoyCount.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"roadCongestionPct\":").Append(RoadCongestionPercent.ToString("0.00", CultureInfo.InvariantCulture));
            sb.Append(",\"globalWcon\":").Append(JsonEscape(GlobalWcon.ToString()));
            sb.Append(",\"activeDirectUnitId\":").Append(ActiveDirectUnitId.HasValue ? ActiveDirectUnitId.Value.ToString(CultureInfo.InvariantCulture) : "null");
            sb.Append(",\"stateChecksum\":").Append(JsonEscape(StateChecksum));
            sb.Append(",\"updatedAtUnixMs\":").Append(UpdatedAtUnixMs.ToString(CultureInfo.InvariantCulture));
            sb.Append('}');
            return sb.ToString();
        }

        private static string JsonEscape(string? raw)
        {
            if (string.IsNullOrEmpty(raw))
            {
                return "\"\"";
            }

            var sb = new StringBuilder(raw!.Length + 2);
            sb.Append('"');
            for (int i = 0; i < raw.Length; i++)
            {
                char c = raw[i];
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\t': sb.Append("\\t"); break;
                    default: sb.Append(c); break;
                }
            }

            sb.Append('"');
            return sb.ToString();
        }
    }

    /// <summary>
    /// Thread-safe cross-mod publisher for Civis Metropolis warfare telemetry.
    /// Exposes both a direct static snapshot, an AppDomain slot ("csm.optimality.bus.civis_warfare_json"),
    /// and soft reflection publishing into Csm.Optimality.Shared.CrossModBus (zero merge conflict with Wave 2).
    /// </summary>
    public static class CivisCrossModPublisher
    {
        public const string AppDomainJsonSlot = "csm.optimality.bus.civis_warfare_json";
        public const string CrossModExtensionKey = "civis_metropolis";

        private static readonly object Gate = new object();
        private static CivisWarfareSummary? _latest;
        private static string _latestJson = "{}";

        public static CivisWarfareSummary? TryGetLatest()
        {
            lock (Gate)
            {
                return _latest;
            }
        }

        public static string GetLatestJson()
        {
            lock (Gate)
            {
                return _latestJson;
            }
        }

        public static CivisWarfareSummary BuildAndPublish(
            CivisWorldState world,
            ModernRosterCatalog roster,
            TacticalAuthorityRegistry tactical,
            float roadCongestionPct,
            string modVersion,
            string coreVersion)
        {
            int activeWars = 0;
            foreach (DiplomaticRelationState rel in world.Relations.Values)
            {
                if (rel.State == DiplomaticState.ActiveConflict)
                {
                    activeWars++;
                }
            }

            int activeConvoys = 0;
            foreach (SliceConvoyState c in world.Convoys.Values)
            {
                if (c.Status == ConvoyStatus.InTransit ||
                    c.Status == ConvoyStatus.Held ||
                    c.Status == ConvoyStatus.Returning)
                {
                    activeConvoys++;
                }
            }

            var summary = new CivisWarfareSummary(
                modVersion: modVersion,
                coreVersion: coreVersion,
                activeRosterPack: roster.ActivePackId,
                worldSizeMeters: world.WorldSizeMeters,
                gridDimension: world.GridDimension,
                currentTick: world.CurrentTick,
                polityCount: world.Polities.Count,
                activeWars: activeWars,
                siteCount: world.Sites.Count,
                unitCount: world.Units.Count,
                activeConvoyCount: activeConvoys,
                roadCongestionPercent: roadCongestionPct,
                globalWcon: tactical.GlobalDefaultWcon,
                activeDirectUnitId: tactical.ActiveDirectUnitId,
                stateChecksum: world.ComputeStateChecksum(),
                updatedAtUnixMs: DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());

            string json = summary.ToJson();
            lock (Gate)
            {
                _latest = summary;
                _latestJson = json;
            }

            try
            {
                AppDomain.CurrentDomain.SetData(AppDomainJsonSlot, json);
            }
            catch
            {
                // Ignore restricted AppDomain environments.
            }

            TryInvokeSharedCrossModBusExtension(json);
            return summary;
        }

        public static void Clear()
        {
            lock (Gate)
            {
                _latest = null;
                _latestJson = "{}";
            }

            try
            {
                AppDomain.CurrentDomain.SetData(AppDomainJsonSlot, null);
            }
            catch
            {
                // Ignore.
            }
        }

        private static void TryInvokeSharedCrossModBusExtension(string json)
        {
            try
            {
                Type? busType = Type.GetType("Csm.Optimality.Shared.CrossModBus, Csm.Optimality.Shared", throwOnError: false);
                if (busType == null)
                {
                    return;
                }

                MethodInfo? extMethod = busType.GetMethod(
                    "PublishExtensionJson",
                    BindingFlags.Public | BindingFlags.Static,
                    binder: null,
                    types: new[] { typeof(string), typeof(string) },
                    modifiers: null);

                if (extMethod != null)
                {
                    extMethod.Invoke(null, new object[] { CrossModExtensionKey, json });
                }
            }
            catch
            {
                // Companion CrossModBus extension is strictly optional and soft-guarded.
            }
        }
    }
}
