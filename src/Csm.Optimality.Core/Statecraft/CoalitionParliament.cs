using System;
using System.Collections.Generic;

namespace Csm.Optimality.Core.Statecraft
{
    public enum PoliticalParty
    {
        SocialDemocrats = 0,
        LiberalCenter = 1,
        Conservatives = 2,
        Libertarians = 3,
        Nationalists = 4
    }

    public readonly struct PartySeats
    {
        public PoliticalParty Party { get; }
        public int Seats { get; }
        public bool InRulingCoalition { get; }

        public PartySeats(PoliticalParty party, int seats, bool inRulingCoalition)
        {
            Party = party;
            Seats = seats;
            InRulingCoalition = inRulingCoalition;
        }
    }

    public readonly struct PolicySupportPreview
    {
        public int YesSeats { get; }
        public int NoSeats { get; }
        public int AbstainSeats { get; }
        public bool WillPass => YesSeats >= CoalitionParliament.MajorityThreshold;
        public bool IsCoalitionSplit { get; }
        public string Summary { get; }

        public PolicySupportPreview(
            int yesSeats,
            int noSeats,
            int abstainSeats,
            bool isCoalitionSplit,
            string summary)
        {
            YesSeats = yesSeats;
            NoSeats = noSeats;
            AbstainSeats = abstainSeats;
            IsCoalitionSplit = isCoalitionSplit;
            Summary = summary ?? throw new ArgumentNullException(nameof(summary));
        }
    }

    /// <summary>
    /// Deterministic 100-seat municipal parliament snapshot apportioned from VoterBlocShares.
    /// Zero floating-point math; strict 100-seat conservation.
    /// </summary>
    public sealed class ParliamentSnapshot
    {
        public int SocialDemocratsSeats { get; }
        public int LiberalCenterSeats { get; }
        public int ConservativesSeats { get; }
        public int LibertariansSeats { get; }
        public int NationalistsSeats { get; }
        public IReadOnlyList<PoliticalParty> RulingParties { get; }
        public int RulingCoalitionSeats { get; }
        public bool HasMajority => RulingCoalitionSeats >= CoalitionParliament.MajorityThreshold;
        public int CoalitionStabilityBp { get; }
        public bool VoteOfNoConfidenceTriggered { get; }
        public int NoConfidenceCount { get; }
        public int SnapElectionsCalled { get; }

        public int TotalAllocatedSeats =>
            SocialDemocratsSeats +
            LiberalCenterSeats +
            ConservativesSeats +
            LibertariansSeats +
            NationalistsSeats;

        public ParliamentSnapshot(
            int socialDemocratsSeats,
            int liberalCenterSeats,
            int conservativesSeats,
            int libertariansSeats,
            int nationalistsSeats,
            IReadOnlyList<PoliticalParty> rulingParties,
            int rulingCoalitionSeats,
            int coalitionStabilityBp,
            bool voteOfNoConfidenceTriggered,
            int noConfidenceCount,
            int snapElectionsCalled)
        {
            SocialDemocratsSeats = socialDemocratsSeats;
            LiberalCenterSeats = liberalCenterSeats;
            ConservativesSeats = conservativesSeats;
            LibertariansSeats = libertariansSeats;
            NationalistsSeats = nationalistsSeats;
            RulingParties = rulingParties ?? throw new ArgumentNullException(nameof(rulingParties));
            RulingCoalitionSeats = rulingCoalitionSeats;
            CoalitionStabilityBp = Math.Clamp(coalitionStabilityBp, 0, 10000);
            VoteOfNoConfidenceTriggered = voteOfNoConfidenceTriggered;
            NoConfidenceCount = Math.Max(0, noConfidenceCount);
            SnapElectionsCalled = Math.Max(0, snapElectionsCalled);
        }

        public int GetSeats(PoliticalParty party)
        {
            switch (party)
            {
                case PoliticalParty.SocialDemocrats: return SocialDemocratsSeats;
                case PoliticalParty.LiberalCenter: return LiberalCenterSeats;
                case PoliticalParty.Conservatives: return ConservativesSeats;
                case PoliticalParty.Libertarians: return LibertariansSeats;
                case PoliticalParty.Nationalists: return NationalistsSeats;
                default: return 0;
            }
        }

        public bool IsInCoalition(PoliticalParty party)
        {
            for (int i = 0; i < RulingParties.Count; i++)
            {
                if (RulingParties[i] == party)
                {
                    return true;
                }
            }

            return false;
        }

        public IReadOnlyList<PartySeats> GetPartyBreakdown()
        {
            return new PartySeats[5]
            {
                new PartySeats(PoliticalParty.SocialDemocrats, SocialDemocratsSeats, IsInCoalition(PoliticalParty.SocialDemocrats)),
                new PartySeats(PoliticalParty.LiberalCenter, LiberalCenterSeats, IsInCoalition(PoliticalParty.LiberalCenter)),
                new PartySeats(PoliticalParty.Conservatives, ConservativesSeats, IsInCoalition(PoliticalParty.Conservatives)),
                new PartySeats(PoliticalParty.Libertarians, LibertariansSeats, IsInCoalition(PoliticalParty.Libertarians)),
                new PartySeats(PoliticalParty.Nationalists, NationalistsSeats, IsInCoalition(PoliticalParty.Nationalists))
            };
        }
    }

    /// <summary>
    /// Coalition Parliament mechanics: 100-seat Hamilton largest-remainder apportionment,
    /// ruling coalition majority &amp; stability calculation, Vote of No Confidence trigger,
    /// and deterministic legislative support preview. Pure integer math.
    /// </summary>
    public static class CoalitionParliament
    {
        public const int TotalSeats = 100;
        public const int MajorityThreshold = 51;
        public const int NoConfidenceApprovalThresholdBp = 3000; // < 30.00% approval
        public const int FracturedCoalitionStabilityThresholdBp = 3500;

        /// <summary>
        /// Deterministically allocates exactly 100 parliamentary seats across the 5 parties
        /// from VoterBlocShares using Hamilton's largest-remainder apportionment.
        /// </summary>
        public static int[] AllocateSeats(VoterBlocShares blocs)
        {
            long[] weights = new long[5]
            {
                Math.Max(0L, blocs.LeftBp),
                Math.Max(0L, blocs.CenterBp),
                Math.Max(0L, blocs.RightBp),
                Math.Max(0L, blocs.LibertarianBp),
                Math.Max(0L, blocs.AuthoritarianBp)
            };

            long total = 0L;
            for (int i = 0; i < 5; i++)
            {
                total += weights[i];
            }

            if (total <= 0L)
            {
                return new int[5] { 22, 32, 22, 14, 10 };
            }

            int[] seats = new int[5];
            long[] remainders = new long[5];
            int assigned = 0;

            for (int i = 0; i < 5; i++)
            {
                long scaled = weights[i] * TotalSeats;
                seats[i] = (int)(scaled / total);
                remainders[i] = scaled % total;
                assigned += seats[i];
            }

            int remaining = TotalSeats - assigned;
            while (remaining > 0)
            {
                int bestIndex = 0;
                long bestRem = -1L;
                for (int i = 0; i < 5; i++)
                {
                    if (remainders[i] > bestRem)
                    {
                        bestRem = remainders[i];
                        bestIndex = i;
                    }
                }

                seats[bestIndex]++;
                remainders[bestIndex] = -1L;
                remaining--;
            }

            return seats;
        }

        public static ParliamentSnapshot Evaluate(
            VoterBlocShares blocs,
            RulingCoalition rulingCoalition,
            int approvalBp,
            int unrestScoreBp,
            bool isAutocracy,
            int noConfidenceCount = 0,
            int snapElectionsCalled = 0)
        {
            int[] seats = AllocateSeats(blocs);
            int clampedApproval = Math.Clamp(approvalBp, 0, 10000);
            int clampedUnrest = Math.Clamp(unrestScoreBp, 0, 10000);

            PoliticalParty anchor = GetAnchorParty(rulingCoalition);
            PoliticalParty partner = GetNaturalPartner(rulingCoalition, seats);

            var rulingList = new List<PoliticalParty>(2) { anchor };
            int coalitionSeats = seats[(int)anchor];

            if (coalitionSeats < MajorityThreshold && partner != anchor && seats[(int)partner] > 0)
            {
                rulingList.Add(partner);
                coalitionSeats += seats[(int)partner];
            }

            bool hasMajority = coalitionSeats >= MajorityThreshold;

            // Coalition stability (0..10_000 bp)
            int seatCushionBp = (coalitionSeats - 50) * 80;
            int approvalContribBp = (clampedApproval - 5000) / 2;
            int unrestDragBp = clampedUnrest / 3;
            int multiPartyFrictionBp = rulingList.Count > 1 ? 400 : 0;
            int minorityPenaltyBp = hasMajority ? 0 : 1500;

            int stabilityBp = 4500 + seatCushionBp + approvalContribBp - unrestDragBp - multiPartyFrictionBp - minorityPenaltyBp;
            stabilityBp = Math.Clamp(stabilityBp, 0, 10000);

            // Vote of No Confidence triggers in democratic regimes when approval < 30%
            // AND coalition is either a minority (<51 seats) or severely fractured (<35% stability).
            bool voteOfNoConfidence =
                !isAutocracy &&
                clampedApproval < NoConfidenceApprovalThresholdBp &&
                (!hasMajority || stabilityBp < FracturedCoalitionStabilityThresholdBp);

            return new ParliamentSnapshot(
                socialDemocratsSeats: seats[0],
                liberalCenterSeats: seats[1],
                conservativesSeats: seats[2],
                libertariansSeats: seats[3],
                nationalistsSeats: seats[4],
                rulingParties: rulingList.AsReadOnly(),
                rulingCoalitionSeats: coalitionSeats,
                coalitionStabilityBp: stabilityBp,
                voteOfNoConfidenceTriggered: voteOfNoConfidence,
                noConfidenceCount: noConfidenceCount,
                snapElectionsCalled: snapElectionsCalled);
        }

        public static PolicySupportPreview PreviewPolicySupport(
            ParliamentSnapshot parliament,
            PolicyEffects effects,
            bool isAutocracy)
        {
            if (parliament == null) throw new ArgumentNullException(nameof(parliament));

            if (isAutocracy)
            {
                return new PolicySupportPreview(
                    yesSeats: TotalSeats,
                    noSeats: 0,
                    abstainSeats: 0,
                    isCoalitionSplit: false,
                    summary: "100-0 (Executive Decree)");
            }

            int yesSeats = 0;
            int noSeats = 0;
            int abstainSeats = 0;
            bool coalitionSawYes = false;
            bool coalitionSawNo = false;

            bool whipActive = parliament.CoalitionStabilityBp >= 4500;

            for (int i = 0; i < 5; i++)
            {
                PoliticalParty party = (PoliticalParty)i;
                int seatCount = parliament.GetSeats(party);
                if (seatCount <= 0)
                {
                    continue;
                }

                int score = ComputePartyAlignmentScore(party, effects);
                bool inCoalition = parliament.IsInCoalition(party);
                if (inCoalition && whipActive)
                {
                    score += 150;
                }

                if (score > 50)
                {
                    yesSeats += seatCount;
                    if (inCoalition) coalitionSawYes = true;
                }
                else if (score < -50)
                {
                    noSeats += seatCount;
                    if (inCoalition) coalitionSawNo = true;
                }
                else
                {
                    abstainSeats += seatCount;
                }
            }

            bool coalitionSplit = coalitionSawYes && coalitionSawNo;
            string verdict = yesSeats >= MajorityThreshold ? "PASSES" : "FAILS";
            string splitNote = coalitionSplit ? " [Coalition Split]" : string.Empty;
            string summary = $"{yesSeats} Yes / {noSeats} No / {abstainSeats} Abstain -> {verdict}{splitNote}";

            return new PolicySupportPreview(
                yesSeats: yesSeats,
                noSeats: noSeats,
                abstainSeats: abstainSeats,
                isCoalitionSplit: coalitionSplit,
                summary: summary);
        }

        public static string GetPartyDisplayName(PoliticalParty party)
        {
            switch (party)
            {
                case PoliticalParty.SocialDemocrats: return "Social Democrats";
                case PoliticalParty.LiberalCenter: return "Liberal Center";
                case PoliticalParty.Conservatives: return "Conservatives";
                case PoliticalParty.Libertarians: return "Libertarians";
                case PoliticalParty.Nationalists: return "Nationalists";
                default: return party.ToString();
            }
        }

        private static PoliticalParty GetAnchorParty(RulingCoalition coalition)
        {
            switch (coalition)
            {
                case RulingCoalition.LeftCoalition: return PoliticalParty.SocialDemocrats;
                case RulingCoalition.CenterCoalition: return PoliticalParty.LiberalCenter;
                case RulingCoalition.RightCoalition: return PoliticalParty.Conservatives;
                case RulingCoalition.LibertarianCoalition: return PoliticalParty.Libertarians;
                case RulingCoalition.AuthoritarianRegime: return PoliticalParty.Nationalists;
                default: return PoliticalParty.LiberalCenter;
            }
        }

        private static PoliticalParty GetNaturalPartner(RulingCoalition coalition, int[] seats)
        {
            switch (coalition)
            {
                case RulingCoalition.LeftCoalition:
                    return PoliticalParty.LiberalCenter;
                case RulingCoalition.CenterCoalition:
                    return seats[(int)PoliticalParty.SocialDemocrats] >= seats[(int)PoliticalParty.Conservatives]
                        ? PoliticalParty.SocialDemocrats
                        : PoliticalParty.Conservatives;
                case RulingCoalition.RightCoalition:
                    return PoliticalParty.Libertarians;
                case RulingCoalition.LibertarianCoalition:
                    return PoliticalParty.LiberalCenter;
                case RulingCoalition.AuthoritarianRegime:
                    return PoliticalParty.Conservatives;
                default:
                    return PoliticalParty.LiberalCenter;
            }
        }

        private static int ComputePartyAlignmentScore(PoliticalParty party, PolicyEffects fx)
        {
            int upkeepPenalty = (int)Math.Clamp(fx.UpkeepPerCapitaMinor / 5L, -400L, 400L);

            switch (party)
            {
                case PoliticalParty.SocialDemocrats:
                    return (-fx.EconomicFreedomBp / 2) +
                           (fx.SocialMobilityBp) +
                           (fx.QoLBp) +
                           (fx.TaxRevenueBp / 2) +
                           (fx.CivilLibertiesBp / 4) -
                           (fx.UnrestBp / 2);

                case PoliticalParty.LiberalCenter:
                    return (fx.QoLBp) +
                           (fx.BusinessDemandBp / 2) +
                           (fx.SocialMobilityBp / 2) +
                           (fx.ResidentialDemandBp / 2) -
                           (Math.Abs(fx.EconomicFreedomBp) / 4) -
                           (Math.Abs(fx.CivilLibertiesBp) / 4) -
                           (fx.UnrestBp);

                case PoliticalParty.Conservatives:
                    return (fx.EconomicFreedomBp / 2) +
                           (fx.SecurityBp) +
                           (fx.LandValueBp / 2) +
                           (fx.BusinessDemandBp / 2) -
                           upkeepPenalty -
                           (fx.UnrestBp / 2);

                case PoliticalParty.Libertarians:
                    return (fx.EconomicFreedomBp) +
                           (fx.CivilLibertiesBp) +
                           (fx.BusinessDemandBp / 2) -
                           (fx.TaxRevenueBp) -
                           upkeepPenalty;

                case PoliticalParty.Nationalists:
                    return (fx.SecurityBp) -
                           (fx.CivilLibertiesBp / 2) +
                           (fx.ProductivityBp / 2) -
                           (fx.UnrestBp / 2);

                default:
                    return 0;
            }
        }
    }
}
