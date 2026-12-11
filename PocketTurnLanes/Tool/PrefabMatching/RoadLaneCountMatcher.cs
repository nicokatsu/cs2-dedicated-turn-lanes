using Game.Prefabs;

namespace PocketTurnLanes.Tool.PrefabMatching
{
    internal struct RoadLaneCounts
    {
        public int Forward;
        public int Backward;
        public int BicycleOnly;

        public int Total => Forward + Backward;

        public bool IsEmpty => Forward == 0 && Backward == 0;

        public bool IsAsymmetric => Forward != Backward;

        public RoadLaneCounts Swapped()
        {
            return new RoadLaneCounts
            {
                Forward = Backward,
                Backward = Forward,
                BicycleOnly = BicycleOnly
            };
        }

        public static RoadLaneCounts Add(RoadLaneCounts first, RoadLaneCounts second)
        {
            return new RoadLaneCounts
            {
                Forward = first.Forward + second.Forward,
                Backward = first.Backward + second.Backward,
                BicycleOnly = first.BicycleOnly + second.BicycleOnly
            };
        }

        public int GetIncomingAtNode(bool nodeIsStart)
        {
            return nodeIsStart ? Backward : Forward;
        }

        public int GetOutgoingAtNode(bool nodeIsStart)
        {
            return nodeIsStart ? Forward : Backward;
        }

        public RoadLaneCounts WithAddedIncomingAtNode(bool nodeIsStart)
        {
            RoadLaneCounts counts = this;
            if (nodeIsStart)
            {
                counts.Backward++;
            }
            else
            {
                counts.Forward++;
            }

            return counts;
        }

        public override string ToString()
        {
            return BicycleOnly > 0
                ? $"{Forward}/{Backward};bikeOnly={BicycleOnly}"
                : $"{Forward}/{Backward}";
        }
    }

    // Keep the requirement relative to the intersection. Replacement and merge can reverse the edge.
    internal readonly struct PocketCarLaneRequirement
    {
        private readonly int m_Incoming;
        private readonly int m_Outgoing;
        private readonly int m_RestrictedIncoming;
        private readonly int m_RestrictedOutgoing;
        private readonly bool m_SourceNodeIsStart;

        public PocketCarLaneRequirement(in RoadLaneProfile source, bool nodeIsStart)
        {
            m_Incoming = source.PersonalCarCounts.GetIncomingAtNode(nodeIsStart) + 1;
            m_Outgoing = source.PersonalCarCounts.GetOutgoingAtNode(nodeIsStart);
            m_RestrictedIncoming = source.RestrictedCarCounts.GetIncomingAtNode(nodeIsStart);
            m_RestrictedOutgoing = source.RestrictedCarCounts.GetOutgoingAtNode(nodeIsStart);
            m_SourceNodeIsStart = nodeIsStart;
        }

        public bool MatchesCandidate(in RoadLaneProfile target, bool invert) =>
            Matches(target, m_SourceNodeIsStart != invert);

        public bool TryOrientRoadLayout(in RoadLaneProfile target, RoadLaneCounts desired, out bool invert)
        {
            if (!RoadLaneCountMatcher.TryMatch(target.RoadCounts, desired, out invert))
            {
                return false;
            }

            // Physical symmetry does not guarantee the same vehicle access on both sides.
            // Check final eligibility after selecting any upgrades.
            if (!target.RoadCounts.IsAsymmetric && !MatchesCandidate(target, false) && MatchesCandidate(target, true))
            {
                invert = true;
            }

            return true;
        }

        public bool Matches(in RoadLaneProfile target, bool nodeIsStart)
        {
            // Converting a bus-only lane into a car lane cannot supply the extra turn lane.
            return target.PersonalCarCounts.GetIncomingAtNode(nodeIsStart) >= m_Incoming &&
                   target.PersonalCarCounts.GetOutgoingAtNode(nodeIsStart) >= m_Outgoing &&
                   target.RestrictedCarCounts.GetIncomingAtNode(nodeIsStart) >= m_RestrictedIncoming &&
                   target.RestrictedCarCounts.GetOutgoingAtNode(nodeIsStart) >= m_RestrictedOutgoing;
        }

        public override string ToString() =>
            $"incoming>={m_Incoming} outgoing>={m_Outgoing} restrictedIn>={m_RestrictedIncoming} restrictedOut>={m_RestrictedOutgoing}";
    }

    internal static class RoadLaneCountMatcher
    {
        public static void CountRoadLane(LaneFlags flags, ref RoadLaneCounts counts)
        {
            if ((flags & (LaneFlags.Master | LaneFlags.Road)) != LaneFlags.Road)
            {
                return;
            }

            if ((flags & LaneFlags.BicyclesOnly) != (LaneFlags)0)
            {
                counts.BicycleOnly++;
                return;
            }

            if ((flags & LaneFlags.Invert) != (LaneFlags)0)
            {
                counts.Backward++;
            }
            else
            {
                counts.Forward++;
            }
        }

        public static bool TryMatch(RoadLaneCounts candidateCounts, RoadLaneCounts desiredCounts, out bool invert)
        {
            if (candidateCounts.Forward == desiredCounts.Forward &&
                candidateCounts.Backward == desiredCounts.Backward)
            {
                invert = false;
                return true;
            }

            if (candidateCounts.Forward == desiredCounts.Backward &&
                candidateCounts.Backward == desiredCounts.Forward)
            {
                invert = true;
                return true;
            }

            invert = false;
            return false;
        }

        public static bool CountsEqual(RoadLaneCounts first, RoadLaneCounts second)
        {
            return first.Forward == second.Forward &&
                   first.Backward == second.Backward;
        }

        public static bool CountsMatchForOrientation(
            RoadLaneCounts candidateCounts,
            RoadLaneCounts desiredCounts,
            bool invert)
        {
            return invert
                ? CountsEqual(candidateCounts, desiredCounts.Swapped())
                : CountsEqual(candidateCounts, desiredCounts);
        }

        public static bool CountsMatchAtNodeSides(
            RoadLaneCounts targetCounts,
            bool targetNodeIsStart,
            RoadLaneCounts continuationCounts,
            bool continuationNodeIsStart)
        {
            return targetCounts.GetIncomingAtNode(targetNodeIsStart) == continuationCounts.GetIncomingAtNode(continuationNodeIsStart) &&
                   targetCounts.GetOutgoingAtNode(targetNodeIsStart) == continuationCounts.GetOutgoingAtNode(continuationNodeIsStart);
        }
    }
}
