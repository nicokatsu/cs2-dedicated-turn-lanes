using System;
using System.Collections.Generic;
using System.Linq;
using Colossal.Entities;
using Colossal.Serialization.Entities;
using Game;
using Game.Common;
using Game.Net;
using Game.Prefabs;
using PocketTurnLanes.Tool.Traffic;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace PocketTurnLanes.Systems.Tool.SplitLaneConnectionFix
{
    public partial class SplitLaneConnectionFixSystem
    {
        private readonly Dictionary<Entity, ReverseWatch> m_ReverseWatches = new Dictionary<Entity, ReverseWatch>();
        private readonly HashSet<Entity> m_ReverseChanged = new HashSet<Entity>();
        private readonly HashSet<Entity> m_ReversePending = new HashSet<Entity>();
        private readonly List<Entity> m_ReverseReady = new List<Entity>();
        private EntityQuery m_ChangedRoadEdges;
        private EntityQuery m_ChangedRoadNodes;

        private EntityQuery ChangedRoadOwners(ComponentType owner)
        {
            return GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { owner },
                Any = new[] { ComponentType.ReadOnly<Updated>(), ComponentType.ReadOnly<Deleted>() },
                None = new[] { ComponentType.ReadOnly<Game.Tools.Temp>() }
            });
        }

        protected override void OnGamePreload(Purpose purpose, GameMode mode)
        {
            base.OnGamePreload(purpose, mode);
            m_ReverseWatches.Clear();
            m_ReverseChanged.Clear();
            m_ReversePending.Clear();
            m_Requests.Clear();
        }

        private void ForgetReverseWatch(Entity node)
        {
            m_ReverseWatches.Remove(node);
            m_ReversePending.Remove(node);
            m_ReverseChanged.Remove(node);
        }

        private void StartReverseWatch(Request request)
        {
            ReverseWatch watch = request.ReverseWatch;
            if (watch == null || watch.Lanes.Count == 0)
            {
                return;
            }

            // Verification ended the construction attempt. The next road update gets its own retry.
            watch.Retried = false;
            m_ReverseWatches[watch.Node] = watch;
            LogReverseState(watch, "verified");
        }

        private void NoteReverseChange(Entity node)
        {
            if (m_ReverseWatches.ContainsKey(node))
            {
                m_ReverseChanged.Add(node);
            }
        }

        private void ObserveReverseUpdates()
        {
            if (m_ReverseWatches.Count == 0)
            {
                return;
            }

            // Query road deltas, not all SubLane owners (which also include buildings).
            m_ReverseChanged.Clear();
            if (!m_ChangedRoadNodes.IsEmptyIgnoreFilter)
            {
                using (var nodes = m_ChangedRoadNodes.ToEntityArray(Allocator.Temp))
                {
                    foreach (Entity node in nodes)
                    {
                        NoteReverseChange(node);
                    }
                }
            }
            if (!m_ChangedRoadEdges.IsEmptyIgnoreFilter)
            {
                using (var edges = m_ChangedRoadEdges.ToComponentDataArray<Edge>(Allocator.Temp))
                {
                    foreach (Edge edge in edges)
                    {
                        NoteReverseChange(edge.m_Start);
                        NoteReverseChange(edge.m_End);
                    }
                }
            }

            // Wait for a quiet pass after Traffic has generated the lanes. A preview or an
            // intermediate empty buffer must never cause a permanent connection rewrite.
            m_ReverseReady.Clear();
            int frame = UnityEngine.Time.frameCount;
            foreach (Entity node in m_ReversePending)
            {
                if (!m_ReverseChanged.Contains(node) && frame >= m_ReverseWatches[node].CheckFrame)
                {
                    m_ReverseReady.Add(node);
                }
            }

            foreach (Entity node in m_ReverseReady)
            {
                m_ReversePending.Remove(node);
                ReverseWatch watch = m_ReverseWatches[node];
                try
                {
                    if (!CheckReverseWatch(watch))
                    {
                        ForgetReverseWatch(node);
                    }
                    else if (watch.Retried)
                    {
                        m_ReversePending.Add(node);
                    }
                }
                catch (Exception ex)
                {
                    ForgetReverseWatch(node);
                    Mod.LogException(ex, $"[ReverseSplit] stopped after recheck failure node={FormatEntity(node)}.");
                }
            }

            foreach (Entity node in m_ReverseChanged)
            {
                ReverseWatch watch = m_ReverseWatches[node];
                watch.CheckFrame = frame + 1;
                if (m_ReversePending.Add(node))
                {
                    LogReverseState(watch, "before-generation");
                }
            }
        }

        private void CheckPendingReverseUpdates()
        {
            foreach (Entity node in m_ReverseChanged)
            {
                LogReverseState(m_ReverseWatches[node], "after-generation");
            }
        }

        private bool TryGetLiveOuter(ReverseWatch watch, out Entity outer)
        {
            outer = Entity.Null;
            if (!EntityManager.Exists(watch.Node) || EntityManager.HasComponent<Deleted>(watch.Node) ||
                !IsEdgeConnectedToNode(watch.Pocket, watch.Node) ||
                !EntityManager.TryGetComponent(watch.Pocket, out PrefabRef pocket) ||
                pocket.m_Prefab != watch.PocketPrefab ||
                !EntityManager.TryGetBuffer(watch.Node, true, out DynamicBuffer<ConnectedEdge> edges) ||
                edges.Length != 2)
            {
                return false;
            }

            outer = edges[0].m_Edge == watch.Pocket ? edges[1].m_Edge :
                    edges[1].m_Edge == watch.Pocket ? edges[0].m_Edge : Entity.Null;
            return outer != watch.Pocket && IsEdgeConnectedToNode(outer, watch.Node) &&
                   !EntityManager.HasComponent<Game.Tools.Temp>(outer) &&
                   EntityManager.TryGetComponent(outer, out PrefabRef prefab) && prefab.m_Prefab == watch.OuterPrefab;
        }

        private bool CheckReverseWatch(ReverseWatch watch, bool initial = false)
        {
            if (!TryGetLiveOuter(watch, out Entity outer) || (initial && outer != watch.Outer))
            {
                Mod.LogDiagnostic($"[ReverseSplit] stop node={FormatEntity(watch.Node)} reason=topologyChanged.");
                return false;
            }

            CollectEdgeCarLaneEndpoints(watch.Pocket, watch.Node, EndpointRole.SourceEndAtNode, m_ReverseSourceLanes);
            CollectEdgeCarLaneEndpoints(outer, watch.Node, EndpointRole.TargetStartAtNode, m_ReverseTargetLanes);
            if (m_ReverseSourceLanes.Count != watch.LaneCount || m_ReverseTargetLanes.Count != watch.LaneCount)
            {
                Mod.LogDiagnostic($"[ReverseSplit] stop node={FormatEntity(watch.Node)} reason=ambiguousLayout expected={watch.LaneCount} sources={m_ReverseSourceLanes.Count} targets={m_ReverseTargetLanes.Count}.");
                return false;
            }

            OrderReverseEndpoints();
            // The initial request still holds endpoint arrays for both directions. If a road
            // changed under it, never fall through to direct reconstruction using those arrays.
            if (initial && watch.Lanes.Exists(l =>
                TrafficLaneEndpointHelpers.FindOrder(m_ReverseSourceLanes, l.Expected.SourceLaneIndex) < 0 ||
                TrafficLaneEndpointHelpers.FindOrder(m_ReverseTargetLanes, l.Expected.TargetLaneIndex) < 0))
            {
                return false;
            }
            ReadSplitConnectors(watch, outer);
            List<TrafficSourceSnapshot> sources = ReadReverseSources(watch);
            bool? blocked = ReadBlockUTurn(watch.Pocket, watch.Node);
            bool refresh = false;
            for (int i = watch.Lanes.Count - 1; i >= 0; i--)
            {
                ReverseLane lane = watch.Lanes[i];
                LaneMapping expected = lane.Expected;
                int sourceIndex = expected.SourceLaneIndex;
                int rank = TrafficLaneEndpointHelpers.FindOrder(m_ReverseSourceLanes, sourceIndex);
                if (rank < 0)
                {
                    watch.ReleaseLane(i);
                    continue;
                }

                LaneEndpoint source = m_ReverseSourceLanes[rank];
                LaneEndpoint target = m_ReverseTargetLanes[rank];
                bool unique = TrafficReversePolicy.HasUniqueRank(m_ReverseSourceLanes, rank) &&
                              TrafficReversePolicy.HasUniqueRank(m_ReverseTargetLanes, rank) &&
                              TrafficReversePolicy.IsOrdinaryPair(source, target) &&
                              TrafficPathMethods.GetMappingMethod(source, target) == expected.Method;
                bool stale = expected.TargetEdge != outer || expected.TargetLaneIndex != target.LaneIndex;
                if (stale && expected.TargetEdge == outer &&
                    TrafficLaneEndpointHelpers.FindOrder(m_ReverseTargetLanes, expected.TargetLaneIndex) >= 0)
                {
                    unique = false;
                }

                int count = sources.Count(s => s.SourceLaneIndex == sourceIndex);
                TrafficSourceSnapshot current = sources.Find(s => s.SourceLaneIndex == sourceIndex);
                bool unchanged = lane.UsesDefault ? count == 0 :
                    count == 1 && TrafficReversePolicy.SameOverride(lane.Written, current);
                expected.TargetEdge = outer;
                expected.TargetLaneIndex = target.LaneIndex;
                bool straight = TrafficReversePolicy.IsStraight(expected, m_ConnectorLanes);
                if (!straight && TrafficReversePolicy.MaySkipNodeLane(expected, m_ConnectorLanes,
                    math.distance(source.Position, target.Position)))
                {
                    // Absence alone is inconclusive. A stale override or a lost ban still matters.
                    Mod.LogDiagnostic($"[ReverseSplit] node={FormatEntity(watch.Node)} source={sourceIndex} possibleSkipLane=True.");
                    straight = true;
                }
                ReverseAction action = TrafficReversePolicy.Decide(unchanged, unique, lane.UsesDefault,
                    blocked, stale, straight, watch.Retried);
                Mod.LogDiagnostic($"[ReverseSplit] settled node={FormatEntity(watch.Node)} source={sourceIndex} oldTarget={FormatEntity(lane.Expected.TargetEdge)}:{lane.Expected.TargetLaneIndex} target={FormatEntity(outer)}:{target.LaneIndex} blockUTurn={blocked?.ToString() ?? "unknown"} unchanged={unchanged} unique={unique} straight={straight} retried={watch.Retried} action={action}.");
                if (action == ReverseAction.Protect)
                {
                    if (watch.Retried && unchanged && unique)
                    {
                        Mod.LogEssential($"[ReverseSplit] recheck unresolved node={FormatEntity(watch.Node)} source={sourceIndex} target={target.LaneIndex} straight={straight} stale={stale}. No further writes.");
                    }
                    watch.ReleaseLane(i);
                    continue;
                }

                if (action == ReverseAction.SpecifyStraight || action == ReverseAction.Retarget)
                {
                    if (!TryWriteReverseTarget(watch, lane, expected, source))
                    {
                        watch.ReleaseLane(i);
                        continue;
                    }
                }
                lane.Expected = expected;
                refresh |= action != ReverseAction.Keep;
            }

            watch.Outer = outer;
            watch.Retried = refresh;
            if (refresh)
            {
                MarkUpdatedIfExists(watch.Node);
                MarkUpdatedIfExists(watch.Pocket);
                MarkUpdatedIfExists(outer);
                watch.CheckFrame = UnityEngine.Time.frameCount + 1;
                Mod.LogEssential($"[ReverseSplit] requested one local rebuild node={FormatEntity(watch.Node)} pocket={FormatEntity(watch.Pocket)} outer={FormatEntity(outer)}.");
            }
            // Losing ownership of the reverse lanes must not cancel forward verification.
            return initial || watch.Lanes.Count != 0;
        }
    }
}
