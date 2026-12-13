using System;
using System.Collections.Generic;
using Csm.Optimality.Core.Statecraft;

namespace Csm.Optimality.Shared
{
    /// <summary>
    /// Immutable snapshot published by Csm.Statecraft.Mod for Csm.CivicPulse.Mod (and any companion mod).
    /// </summary>
    public sealed class StatecraftBusSnapshot
    {
        public StatecraftState StateCopy { get; }
        public ApprovalBreakdown Approval { get; }
        public StatecraftTickResult? LastTickResult { get; }
        public IReadOnlyList<DistrictDefinition> Districts { get; }
        public CityMacroInput LastMacro { get; }
        public long UpdatedAtUnixMs { get; }

        public StatecraftBusSnapshot(
            StatecraftState stateCopy,
            ApprovalBreakdown approval,
            StatecraftTickResult? lastTickResult,
            IReadOnlyList<DistrictDefinition> districts,
            CityMacroInput lastMacro,
            long updatedAtUnixMs)
        {
            StateCopy = stateCopy;
            Approval = approval;
            LastTickResult = lastTickResult;
            Districts = districts;
            LastMacro = lastMacro;
            UpdatedAtUnixMs = updatedAtUnixMs;
        }
    }

    /// <summary>
    /// Static thread-safe bridge allowing Csm.Statecraft.Mod to publish its latest state,
    /// ApprovalBreakdown, StatecraftTickResult, and districts to Csm.CivicPulse.Mod.
    /// Works gracefully when only one of the two mods is loaded.
    /// </summary>
    public static class CrossModBus
    {
        private static readonly object Gate = new object();
        private static bool _statecraftLoaded;
        private static StatecraftBusSnapshot? _latestStatecraft;

        public static bool IsStatecraftLoaded
        {
            get
            {
                lock (Gate)
                {
                    return _statecraftLoaded;
                }
            }
        }

        public static void RegisterStatecraftLoaded()
        {
            lock (Gate)
            {
                _statecraftLoaded = true;
            }
        }

        public static void PublishStatecraft(
            StatecraftState liveState,
            StatecraftTickResult? lastTickResult,
            CityMacroInput lastMacro)
        {
            if (liveState == null)
            {
                return;
            }

            StatecraftState clone = CloneState(liveState);
            var snapshot = new StatecraftBusSnapshot(
                clone,
                clone.Approval,
                lastTickResult,
                Array.AsReadOnly(clone.Districts.ToArray()),
                lastMacro,
                DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());

            lock (Gate)
            {
                _statecraftLoaded = true;
                _latestStatecraft = snapshot;
            }
        }

        public static void ClearCityStatecraft()
        {
            lock (Gate)
            {
                _latestStatecraft = null;
            }
        }

        public static StatecraftBusSnapshot? TryGetStatecraftSnapshot()
        {
            lock (Gate)
            {
                return _latestStatecraft;
            }
        }

        private static StatecraftState CloneState(StatecraftState src)
        {
            var dst = new StatecraftState
            {
                WorldSeed = src.WorldSeed,
                LastMonthIndex = src.LastMonthIndex,
                LastYear = src.LastYear,
                Compass = src.Compass,
                VoterBlocs = src.VoterBlocs,
                Approval = src.Approval,
                ElectionCycleMonths = src.ElectionCycleMonths,
                MonthsUntilElection = src.MonthsUntilElection,
                ElectionsHeld = src.ElectionsHeld,
                RulingCoalition = src.RulingCoalition,
                IsAutocracy = src.IsAutocracy,
                PolicyShockCooldownMonths = src.PolicyShockCooldownMonths,
                PolicyShockBp = src.PolicyShockBp,
                GiniBp = src.GiniBp,
                UnrestScoreBp = src.UnrestScoreBp,
                UnrestLevel = src.UnrestLevel
            };

            dst.CentralBank.PolicyRateBp = src.CentralBank.PolicyRateBp;
            dst.CentralBank.MonthlyMoneyPrintMinor = src.CentralBank.MonthlyMoneyPrintMinor;
            dst.CentralBank.CumulativePrintedMinor = src.CentralBank.CumulativePrintedMinor;
            dst.CentralBank.AnnualizedInflationBp = src.CentralBank.AnnualizedInflationBp;
            dst.CentralBank.CreditRating = src.CentralBank.CreditRating;

            foreach (KeyValuePair<string, int> kv in src.ActivePolicyStances)
            {
                dst.ActivePolicyStances[kv.Key] = kv.Value;
            }

            for (int i = 0; i < src.Districts.Count; i++)
            {
                DistrictDefinition d = src.Districts[i];
                var ord = new DistrictOrdinances
                {
                    TaxSurchargeBp = d.Ordinances.TaxSurchargeBp,
                    RentControl = d.Ordinances.RentControl,
                    HistoricPreservation = d.Ordinances.HistoricPreservation,
                    SpecialEconomicZone = d.Ordinances.SpecialEconomicZone,
                    QuietPolicingOrdinance = d.Ordinances.QuietPolicingOrdinance
                };
                dst.Districts.Add(new DistrictDefinition(d.Id, d.Name, d.Polygon, ord));
            }

            for (int i = 0; i < src.RecentNews.Count; i++)
            {
                dst.RecentNews.Add(src.RecentNews[i]);
            }

            return dst;
        }
    }
}
