using System.Collections.Generic;
using Game.Net;
using Game.Pathfind;
using Unity.Entities;
using Unity.Mathematics;

namespace PocketTurnLanes.Tool.Traffic
{
    internal enum ReverseAction
    {
        Keep,
        Protect,
        Refresh,
        Retarget,
        SpecifyStraight
    }

    // Only standard, one-to-one car lanes are candidates. ECS lifetime belongs to the system.
    internal static class TrafficReversePolicy
    {
        public static bool IsRoadOnly(PathMethod method)
        {
            return (method & PathMethod.Road) != 0 &&
                   (method & ~(PathMethod.Road | PathMethod.Bicycle)) == 0;
        }

        public static bool IsOrdinaryPair(LaneEndpoint source, LaneEndpoint target)
        {
            return !source.PersonalCarsRestricted && !target.PersonalCarsRestricted &&
                   !source.HasNetTrackLane && !target.HasNetTrackLane &&
                   TrafficPathMethods.SupportsRoadPath(source) && TrafficPathMethods.SupportsRoadPath(target) &&
                   IsRoadOnly(TrafficPathMethods.GetMappingMethod(source, target));
        }

        public static bool HasUniqueRank(IReadOnlyList<LaneEndpoint> lanes, int rank)
        {
            if (rank < 0 || rank >= lanes.Count)
            {
                return false;
            }

            LaneEndpoint lane = lanes[rank];
            for (int i = 0; i < lanes.Count; i++)
            {
                if (i != rank && (lanes[i].LaneIndex == lane.LaneIndex ||
                    System.Math.Abs(lanes[i].Lateral - lane.Lateral) < 0.01f))
                {
                    return false;
                }
            }
            return true;
        }

        public static bool IsStraight(LaneMapping expected, IReadOnlyList<ConnectorLane> connectors)
        {
            int matches = 0;
            for (int i = 0; i < connectors.Count; i++)
            {
                ConnectorLane lane = connectors[i];
                if (lane.SourceEdge != expected.SourceEdge || lane.SourceLaneIndex != expected.SourceLaneIndex ||
                    (lane.PathMethods & PathMethod.Road) == 0)
                {
                    continue;
                }

                if (lane.TargetEdge != expected.TargetEdge || lane.TargetLaneIndex != expected.TargetLaneIndex ||
                    (lane.CarFlags & (CarLaneFlags.Forbidden | CarLaneFlags.Unsafe)) != 0)
                {
                    return false;
                }

                matches++;
            }

            return matches == 1;
        }

        public static bool MaySkipNodeLane(LaneMapping expected, IReadOnlyList<ConnectorLane> connectors, float distance)
        {
            if (distance >= 0.1f)
            {
                return false;
            }
            for (int i = 0; i < connectors.Count; i++)
            {
                ConnectorLane lane = connectors[i];
                if (lane.SourceEdge == expected.SourceEdge && lane.SourceLaneIndex == expected.SourceLaneIndex &&
                    (lane.PathMethods & PathMethod.Road) != 0)
                {
                    return false;
                }
            }
            return true;
        }

        public static bool ExcludeSkippedConnection(LaneMapping mapping, IReadOnlyList<LaneEndpoint> sources,
            IReadOnlyList<LaneEndpoint> targets, IReadOnlyList<ConnectorLane> connectors, HashSet<ConnectionKey> expected)
        {
            return TrafficLaneEndpointHelpers.TryFind(sources, mapping.SourceLaneIndex, out LaneEndpoint source) &&
                   TrafficLaneEndpointHelpers.TryFind(targets, mapping.TargetLaneIndex, out LaneEndpoint target) &&
                   IsOrdinaryPair(source, target) &&
                   MaySkipNodeLane(mapping, connectors, math.distance(source.Position, target.Position)) &&
                   expected.Remove(new ConnectionKey(mapping.SourceLaneIndex, mapping.TargetLaneIndex));
        }

        public static bool CanUseDefault(bool? blockUTurn, LaneMapping expected, IReadOnlyList<ConnectorLane> connectors)
        {
            return blockUTurn == true && IsRoadOnly(expected.Method) &&
                   expected.SourceEdge != expected.TargetEdge && IsStraight(expected, connectors);
        }

        public static bool TryLeaveDefault(TrafficMappingPlan plan, LaneMapping expected)
        {
            var source = new SourceLaneKey(expected.SourceEdge, expected.SourceLaneIndex);
            var target = new TargetLaneKey(expected.TargetEdge, expected.TargetLaneIndex);
            if (!plan.BySource.TryGetValue(source, out var targets) || targets.Count != 1 ||
                !targets.TryGetValue(target, out LaneMapping final) || final.IsUnsafe ||
                !IsRoadOnly(final.Method) || plan.PreservationSourceKeys.Contains(source) ||
                plan.StaleUturnSourceKeys.Contains(source))
            {
                return false;
            }

            LeaveSourceUntouched(plan, source);
            return true;
        }

        public static void LeaveSourceUntouched(TrafficMappingPlan plan, SourceLaneKey key)
        {
            plan.BySource.Remove(key);
            if (plan.RoadRepairSourceKeys.Remove(key))
            {
                plan.RoadRepairConnections--;
            }
            plan.PreservationSourceKeys.Remove(key);
            plan.StaleUturnSourceKeys.Remove(key);
            plan.RuntimeNonUturnSourceKeys.Remove(key);
        }

        public static bool SameOverride(TrafficSourceSnapshot baseline, TrafficSourceSnapshot current)
        {
            if (baseline.SourceEdge != current.SourceEdge || baseline.SourceLaneIndex != current.SourceLaneIndex ||
                baseline.ModifiedConnectionEntity == Entity.Null ||
                baseline.ModifiedConnectionEntity != current.ModifiedConnectionEntity ||
                !baseline.SourceLanePosition.Equals(current.SourceLanePosition) ||
                !baseline.SourceCarriagewayAndGroup.Equals(current.SourceCarriagewayAndGroup) ||
                !baseline.HasGeneratedBuffer || !current.HasGeneratedBuffer ||
                baseline.Connections?.Length != 1 || current.Connections?.Length != 1)
            {
                return false;
            }

            TrafficGeneratedSnapshot a = baseline.Connections[0];
            TrafficGeneratedSnapshot b = current.Connections[0];
            return a.SourceEdge == b.SourceEdge && a.SourceLaneIndex == b.SourceLaneIndex &&
                   a.TargetEdge == b.TargetEdge && a.TargetLaneIndex == b.TargetLaneIndex &&
                   a.Method == b.Method && a.IsUnsafe == b.IsUnsafe &&
                   a.CarriagewayAndGroupIndexMap.Equals(b.CarriagewayAndGroupIndexMap) &&
                   a.LanePositionMap.Equals(b.LanePositionMap);
        }

        public static ReverseAction Decide(bool unchanged, bool uniqueTarget, bool usesDefault,
            bool? blockUTurn, bool staleTarget, bool straight, bool retried)
        {
            if (!unchanged || !uniqueTarget)
            {
                return ReverseAction.Protect;
            }

            if (retried)
            {
                return straight && !staleTarget && (!usesDefault || blockUTurn == true)
                    ? ReverseAction.Keep : ReverseAction.Protect;
            }

            if (usesDefault)
            {
                return blockUTurn == true && straight ? ReverseAction.Keep : ReverseAction.SpecifyStraight;
            }

            if (staleTarget)
            {
                return ReverseAction.Retarget;
            }

            return straight ? ReverseAction.Keep : ReverseAction.Refresh;
        }
    }
}
