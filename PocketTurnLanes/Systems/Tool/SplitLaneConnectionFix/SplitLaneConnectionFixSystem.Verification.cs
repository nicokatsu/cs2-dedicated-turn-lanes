using System.Collections.Generic;
using PocketTurnLanes.Tool.Traffic;
using Unity.Entities;
namespace PocketTurnLanes.Systems.Tool.SplitLaneConnectionFix
{
    public partial class SplitLaneConnectionFixSystem
    {
        private bool VerifyConnectorLanes(Request request)
        {
            RoadDirectionPlan forwardDirection = GetRoadDirectionPlan(request, RoadDirection.Forward);
            bool forwardMatches = VerifyRoadDirection(request, forwardDirection, out string forwardDetail);

            RoadDirectionPlan reverseDirection = GetRoadDirectionPlan(request, RoadDirection.Reverse);
            bool reverseMatches = VerifyRoadDirection(request, reverseDirection, out string reverseDetail);

            int staleUturnCount = CountStaleSplitNodeUturnConnectorLanes(request.SplitNode, request.OuterEdge, request.PocketEdge, out string staleUturnSummary);
            bool reverseUturn = request.ReverseWatch != null && m_StaleConnectorLanes.Exists(lane =>
                lane.SourceEdge == request.PocketEdge &&
                (lane.PathMethods & Game.Pathfind.PathMethod.Road) != 0 &&
                !request.ReverseWatch.Protected.Contains(lane.SourceLaneIndex) &&
                TrafficLaneEndpointHelpers.FindOrder(request.ReverseSourceLanes, lane.SourceLaneIndex) >= 0);
            if (request.ReverseWatch?.Lanes.Count > 0 && !request.ReverseWatch.InitialCheckDone &&
                (!reverseMatches || reverseUturn))
            {
                request.ReverseWatch.PendingInitialCheck = true;
            }
            bool tolerateRuntimeStaleUturn =
                request.TrafficWritten &&
                !reverseUturn &&
                staleUturnCount > 0;
            bool matches = forwardMatches && reverseMatches && (staleUturnCount == 0 || tolerateRuntimeStaleUturn);
            if (!matches)
            {
                Mod.LogDiagnostic($"[SplitLaneConnectionFix] Connector verification mismatch splitNode={FormatEntity(request.SplitNode)} mode={request.Mode} forward={forwardDetail} reverse={reverseDetail} staleUturnCount={staleUturnCount} staleUturns={staleUturnSummary}.");
            }
            else if (tolerateRuntimeStaleUturn)
            {
                Mod.LogDiagnostic($"[SplitLaneConnectionFix] Connector verification road-stable with runtime stale U-turns left in place splitNode={FormatEntity(request.SplitNode)} mode={request.Mode} forward={forwardDetail} reverse={reverseDetail} staleUturnCount={staleUturnCount} staleUturns={staleUturnSummary} directDeletion=False reason={RuntimeStaleUturnDirectDeletionDisabledReason}.");
            }

            return matches;
        }

        private bool VerifyRoadDirection(Request request, RoadDirectionPlan direction, out string detail)
        {
            detail = GetRoadDirectionInitialReason(direction);
            if (direction.State != RoadDirectionState.Prepared)
            {
                return true;
            }

            return direction.Mappings != null &&
                   direction.Mappings.Length > 0 &&
                   VerifyConnectorDirection(
                       request,
                       direction.Mappings,
                       direction.SourceEdge,
                       direction.TargetEdge,
                       direction.Label,
                       out detail);
        }

        private bool VerifyConnectorDirection(
            Request request,
            LaneMapping[] mappings,
            Entity sourceEdge,
            Entity targetEdge,
            string direction,
            out string detail)
        {
            HashSet<ConnectionKey> expected = TrafficConnectionKeySets.FromMappings(mappings);

            CollectConnectorLanes(request.SplitNode, sourceEdge, targetEdge, m_ExistingConnectorLanes);
            ExcludeRestrictedConnectors(request, m_ExistingConnectorLanes);
            HashSet<ConnectionKey> actual = TrafficConnectionKeySets.FromConnectors(m_ExistingConnectorLanes);
            bool usable = true;
            if (sourceEdge == request.PocketEdge && request.ReverseWatch != null)
            {
                ReverseWatch watch = request.ReverseWatch;
                expected.RemoveWhere(key => watch.Protected.Contains(key.SourceLaneIndex));
                actual.RemoveWhere(key => watch.Protected.Contains(key.SourceLaneIndex));
                watch.HasSkippedConnection = false;
                ReadSplitConnectors(watch, targetEdge);
                foreach (ReverseLane lane in watch.Lanes)
                {
                    if (TrafficReversePolicy.ExcludeSkippedConnection(lane.Expected, request.ReverseSourceLanes,
                            request.ReverseTargetLanes, m_ConnectorLanes, expected))
                    {
                        watch.HasSkippedConnection = true;
                    }
                    else if (lane.UsesDefault || (lane.Written.Connections?.Length == 1 &&
                             TrafficReversePolicy.IsRoadOnly(lane.Expected.Method)))
                    {
                        // Set equality loses duplicate targets and forbidden/unsafe flags.
                        usable &= TrafficReversePolicy.IsStraight(lane.Expected, m_ConnectorLanes);
                    }
                }
            }

            bool matches = usable && expected.SetEquals(actual);
            detail = $"{direction} source={FormatEntity(sourceEdge)} target={FormatEntity(targetEdge)} expected={FormatConnectionSet(expected)} actual={FormatConnectionSet(actual)} connectors={m_ExistingConnectorLanes.Count}";
            return matches;
        }
    }
}
