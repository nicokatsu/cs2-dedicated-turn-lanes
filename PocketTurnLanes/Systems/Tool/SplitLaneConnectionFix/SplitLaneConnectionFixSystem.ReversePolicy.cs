using System.Collections.Generic;
using Colossal.Entities;
using Game.Net;
using Game.Prefabs;
using PocketTurnLanes.Tool.Traffic;
using Unity.Entities;
using SubLane = Game.Net.SubLane;

namespace PocketTurnLanes.Systems.Tool.SplitLaneConnectionFix
{
    public partial class SplitLaneConnectionFixSystem
    {
        private sealed class ReverseLane
        {
            public LaneMapping Expected;
            public bool UsesDefault;
            public TrafficSourceSnapshot Written;
        }

        // Only evidence from this tool application can authorize later correction.
        private sealed class ReverseWatch
        {
            public Entity Node;
            public Entity Pocket;
            public Entity Outer;
            public Entity OuterPrefab;
            public Entity PocketPrefab;
            public int LaneCount;
            public readonly HashSet<int> Protected = new HashSet<int>();
            public readonly List<ReverseLane> Lanes = new List<ReverseLane>();
            public bool PendingInitialCheck;
            public bool InitialCheckDone;
            public bool HasSkippedConnection;
            public int CheckFrame;
            public bool Retried;

            public void ReleaseLane(int index)
            {
                Protected.Add(Lanes[index].Expected.SourceLaneIndex);
                Lanes.RemoveAt(index);
            }
        }

        private bool? ReadBlockUTurn(Entity pocket, Entity node)
        {
            if (!EntityManager.TryGetComponent(pocket, out Edge edge) ||
                !EntityManager.TryGetComponent(pocket, out Composition composition))
            {
                return null;
            }

            Entity end = edge.m_Start == node ? composition.m_StartNode :
                edge.m_End == node ? composition.m_EndNode : Entity.Null;
            if (end == Entity.Null || !EntityManager.TryGetComponent(end, out NetCompositionData data))
            {
                return null;
            }

            return (data.m_State & CompositionState.BlockUTurn) != 0;
        }

        private ReverseWatch PrepareReverseWatch(TrafficApi api, Request request, object modifiedBuffer)
        {
            if (request.Mode != RepairMode.Standard || request.ReverseRoadState != RoadDirectionState.Prepared ||
                !EntityManager.TryGetComponent(request.OuterEdge, out PrefabRef outer) ||
                !EntityManager.TryGetComponent(request.PocketEdge, out PrefabRef pocket))
            {
                return null;
            }

            var watch = new ReverseWatch
            {
                Node = request.SplitNode, Pocket = request.PocketEdge, Outer = request.OuterEdge,
                OuterPrefab = outer.m_Prefab, PocketPrefab = pocket.m_Prefab,
                LaneCount = request.ReverseMappings.Length
            };
            for (int i = 0; i < api.GetBufferLength(modifiedBuffer); i++)
            {
                object entry = api.GetBufferItem(modifiedBuffer, i);
                if (api.GetModifiedConnectionEdge(entry) == watch.Pocket)
                {
                    watch.Protected.Add(api.GetModifiedConnectionLaneIndex(entry));
                }
            }

            bool? blocked = ReadBlockUTurn(watch.Pocket, watch.Node);
            ReadSplitConnectors(watch, watch.Outer);
            for (int i = 0; i < watch.LaneCount; i++)
            {
                LaneMapping mapping = request.ReverseMappings[i];
                if (watch.Protected.Contains(mapping.SourceLaneIndex))
                {
                    continue;
                }

                LaneEndpoint source = request.ReverseSourceLanes[i];
                LaneEndpoint target = request.ReverseTargetLanes[i];
                bool ranked = source.LaneIndex == mapping.SourceLaneIndex && target.LaneIndex == mapping.TargetLaneIndex &&
                              TrafficReversePolicy.HasUniqueRank(request.ReverseSourceLanes, i) &&
                              TrafficReversePolicy.HasUniqueRank(request.ReverseTargetLanes, i);
                bool useDefault = ranked && TrafficReversePolicy.IsOrdinaryPair(source, target) &&
                    TrafficReversePolicy.CanUseDefault(blocked, mapping, m_ConnectorLanes);
                watch.Lanes.Add(new ReverseLane { Expected = mapping, UsesDefault = useDefault });
            }

            Mod.LogDiagnostic($"[ReverseSplit] prepare node={FormatEntity(watch.Node)} pocket={FormatEntity(watch.Pocket)} outer={FormatEntity(watch.Outer)} blockUTurn={blocked?.ToString() ?? "unknown"} managed={watch.Lanes.Count} protected={watch.Protected.Count}.");
            return watch;
        }

        private void ReadSplitConnectors(ReverseWatch watch, Entity outer)
        {
            m_ConnectorLanes.Clear();
            if (EntityManager.TryGetBuffer(watch.Node, true, out DynamicBuffer<SubLane> lanes))
            {
                CollectSplitNodeConnectorLanes(watch.Node, outer, watch.Pocket, lanes, m_ConnectorLanes);
            }
        }

        private static void ApplyReversePolicy(ReverseWatch watch, TrafficMappingPlan plan)
        {
            if (watch == null)
            {
                return;
            }

            // Decide after merging preservation layers. A leftover source, even with no targets,
            // would suppress Traffic's default road connection for that lane.
            foreach (int index in watch.Protected)
            {
                TrafficReversePolicy.LeaveSourceUntouched(plan, new SourceLaneKey(watch.Pocket, index));
            }
            foreach (ReverseLane lane in watch.Lanes)
            {
                LaneMapping expected = lane.Expected;
                lane.UsesDefault = lane.UsesDefault && TrafficReversePolicy.TryLeaveDefault(plan, expected);
                Mod.LogDiagnostic($"[ReverseSplit] policy node={FormatEntity(watch.Node)} source={expected.SourceLaneIndex} target={expected.TargetLaneIndex} useDefault={lane.UsesDefault}.");
            }
        }

        private List<TrafficSourceSnapshot> ReadReverseSources(ReverseWatch watch)
        {
            var sources = new List<TrafficSourceSnapshot>(watch.LaneCount);
            TryReadTrafficSourceSnapshots(m_TrafficApi, watch.Node, source => source.SourceEdge == watch.Pocket,
                null, sources, out _, out _);
            return sources;
        }

        private void CaptureReverseWrites(ReverseWatch watch)
        {
            if (watch == null || watch.Lanes.Count == 0)
            {
                return;
            }

            List<TrafficSourceSnapshot> sources = ReadReverseSources(watch);
            foreach (ReverseLane lane in watch.Lanes)
            {
                if (!lane.UsesDefault)
                {
                    lane.Written = sources.Find(s => s.SourceLaneIndex == lane.Expected.SourceLaneIndex);
                }
            }
        }
    }
}
