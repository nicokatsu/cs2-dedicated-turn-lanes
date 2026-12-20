using System;
using System.Collections.Generic;
using System.Linq;
using Colossal.Entities;
using Game.Common;
using Game.Net;
using Game.Notifications;
using PocketTurnLanes.Tool.Traffic;
using Unity.Collections;
using Unity.Entities;

namespace PocketTurnLanes.Systems.Tool.SplitLaneConnectionFix
{
    public partial class SplitLaneConnectionFixSystem
    {
        // Two-edge splits cannot be hovered as intersections. Sample lane icons once on tool entry.
        [System.Diagnostics.Conditional("DEBUG"), System.Diagnostics.Conditional("DEDICATED_TURN_LANES_DEV")]
        internal void LogLaneWarnings()
        {
            if (!Diagnostics.ModLogger.DiagnosticLoggingEnabled)
            {
                return;
            }

            try
            {
                using (var query = EntityManager.CreateEntityQuery(
                    ComponentType.ReadOnly<IconElement>(), ComponentType.ReadOnly<EdgeLane>(),
                    ComponentType.ReadOnly<CarLane>(), ComponentType.ReadOnly<Lane>(), ComponentType.ReadOnly<Owner>(),
                    ComponentType.Exclude<Deleted>(), ComponentType.Exclude<Game.Tools.Temp>()))
                using (var lanes = query.ToEntityArray(Allocator.Temp))
                {
                    Mod.LogDiagnostic($"[SplitTraffic] toolEntry lanesWithIcons={lanes.Length} sampleLimit=16.");
                    var sampled = new HashSet<Entity>();
                    foreach (Entity lane in lanes)
                    {
                        Entity road = EntityManager.GetComponentData<Owner>(lane).m_Owner;
                        if (!EntityManager.TryGetComponent(road, out Edge edge) || !sampled.Add(road))
                        {
                            continue;
                        }

                        Lane path = EntityManager.GetComponentData<Lane>(lane);
                        Mod.LogDiagnostic($"[SplitTraffic] laneIcon lane={FormatEntity(lane)} edge={FormatEntity(road)} start={FormatEntity(edge.m_Start)} end={FormatEntity(edge.m_End)} " +
                            $"laneIndices={path.m_StartNode.GetLaneIndex() & 255}/{path.m_MiddleNode.GetLaneIndex() & 255}/{path.m_EndNode.GetLaneIndex() & 255}.");
                        LogSplitTraffic(edge.m_Start, road, "laneIcon");
                        LogSplitTraffic(edge.m_End, road, "laneIcon");
                        if (sampled.Count >= 16)
                        {
                            break;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Mod.LogException(ex, "[SplitTraffic] lane icon snapshot failed.");
            }
        }

        [System.Diagnostics.Conditional("DEBUG"), System.Diagnostics.Conditional("DEDICATED_TURN_LANES_DEV")]
        internal void LogSplitTraffic(Entity node, Entity pocket, string stage)
        {
            if (!Diagnostics.ModLogger.DiagnosticLoggingEnabled)
            {
                return;
            }

            try
            {
                if (!EntityManager.TryGetBuffer(node, true, out DynamicBuffer<ConnectedEdge> edges) ||
                    edges.Length != 2 || (edges[0].m_Edge != pocket && edges[1].m_Edge != pocket))
                {
                    return;
                }

                Entity outer = edges[0].m_Edge == pocket ? edges[1].m_Edge : edges[0].m_Edge;
                TrafficApi api = m_TrafficApi;
                if (api == null && !TrafficApi.TryCreate(out api, out string error))
                {
                    Mod.LogDiagnostic($"[SplitTraffic] stage={stage} node={FormatEntity(node)} Traffic unavailable reason={error}.");
                    return;
                }

                var saved = new List<TrafficSourceSnapshot>();
                TryReadTrafficSourceSnapshots(api, node, null, null, saved, out _, out string detail);
                string records = string.Join(", ", saved.Select(s =>
                    $"{FormatEntity(s.SourceEdge)}:{s.SourceLaneIndex}@{FormatEntity(s.ModifiedConnectionEntity)}=" +
                    (!s.HasGeneratedBuffer ? "missingBuffer" : s.Connections.Length == 0 ? "empty" :
                        string.Join("+", s.Connections.Select(c => $"{FormatEntity(c.TargetEdge)}:{c.TargetLaneIndex}[{c.Method}]")))));

                CollectEdgeCarLaneEndpoints(pocket, node, EndpointRole.SourceEndAtNode, m_ReverseSourceLanes);
                CollectEdgeCarLaneEndpoints(outer, node, EndpointRole.TargetStartAtNode, m_ReverseTargetLanes);
                m_ExistingConnectorLanes.Clear();
                if (EntityManager.TryGetBuffer(node, true, out DynamicBuffer<SubLane> lanes))
                {
                    CollectSplitNodeConnectorLanes(node, outer, pocket, lanes, m_ExistingConnectorLanes);
                    m_ExistingConnectorLanes.RemoveAll(c => (c.PathMethods & Game.Pathfind.PathMethod.Road) == 0);
                }
                Mod.LogDiagnostic($"[SplitTraffic] stage={stage} frame={UnityEngine.Time.frameCount} node={FormatEntity(node)} from={FormatEntity(pocket)} to={FormatEntity(outer)} " +
                    $"{detail} saved=[{records}] actual=[{FormatConnectorLanes(m_ExistingConnectorLanes)}] " +
                    $"sources=[{FormatLaneOrder(m_ReverseSourceLanes)}] targets=[{FormatLaneOrder(m_ReverseTargetLanes)}]");

                // A second widening can replace the shared road after the first split was verified.
                if (stage == "verified" && EntityManager.TryGetComponent(outer, out Edge shared))
                {
                    Entity far = shared.m_Start == node ? shared.m_End : shared.m_Start;
                    if (EntityManager.TryGetBuffer(far, true, out DynamicBuffer<ConnectedEdge> pair) && pair.Length == 2)
                    {
                        LogSplitTraffic(far, pair[0].m_Edge == outer ? pair[1].m_Edge : pair[0].m_Edge, "adjacent");
                    }
                }
            }
            catch (Exception ex)
            {
                Mod.LogException(ex, $"[SplitTraffic] snapshot failed stage={stage} node={FormatEntity(node)} pocket={FormatEntity(pocket)}.");
            }
        }

        private delegate bool TrafficSourceSnapshotPredicate(TrafficSourceSnapshot source);

        private delegate bool TrafficGeneratedSnapshotPredicate(
            TrafficSourceSnapshot source,
            TrafficGeneratedSnapshot generated);

        private bool TryReadTrafficSourceSnapshots(
            TrafficApi trafficApi,
            Entity node,
            TrafficSourceSnapshotPredicate sourceFilter,
            TrafficGeneratedSnapshotPredicate generatedFilter,
            List<TrafficSourceSnapshot> snapshots,
            out TrafficSnapshotReadStats stats,
            out string detail)
        {
            stats = default;
            detail = "none";
            snapshots.Clear();
            if (trafficApi == null ||
                node == Entity.Null ||
                !EntityManager.Exists(node) ||
                !trafficApi.HasModifiedLaneConnectionsBuffer(EntityManager, node))
            {
                detail = "trafficBuffer=missing";
                return false;
            }

            object modifiedBuffer = trafficApi.GetModifiedLaneConnectionsBuffer(EntityManager, node, true);
            ReadTrafficSourceSnapshotsFromBuffer(
                trafficApi,
                modifiedBuffer,
                sourceFilter,
                generatedFilter,
                snapshots,
                ref stats);
            detail = TrafficSnapshotHelpers.FormatReadStats(stats);
            return true;
        }

        private void ReadTrafficSourceSnapshotsFromBuffer(
            TrafficApi trafficApi,
            object modifiedBuffer,
            TrafficSourceSnapshotPredicate sourceFilter,
            TrafficGeneratedSnapshotPredicate generatedFilter,
            List<TrafficSourceSnapshot> snapshots,
            ref TrafficSnapshotReadStats stats)
        {
            snapshots.Clear();
            if (trafficApi == null || modifiedBuffer == null)
            {
                return;
            }

            int length = trafficApi.GetBufferLength(modifiedBuffer);
            stats.ModifiedSources = length;
            for (int i = 0; i < length; i++)
            {
                object modified = trafficApi.GetBufferItem(modifiedBuffer, i);
                TrafficSourceSnapshot source = TrafficSnapshotHelpers.CreateSourceSnapshot(trafficApi, modified);
                if (sourceFilter != null && !sourceFilter(source))
                {
                    stats.SkippedSources++;
                    continue;
                }

                stats.AcceptedSources++;
                Entity modifiedEntity = source.ModifiedConnectionEntity;
                if (modifiedEntity == Entity.Null ||
                    !EntityManager.Exists(modifiedEntity) ||
                    !trafficApi.HasGeneratedConnectionBuffer(EntityManager, modifiedEntity))
                {
                    stats.MissingGeneratedBuffers++;
                    source.HasGeneratedBuffer = false;
                    source.Connections = Array.Empty<TrafficGeneratedSnapshot>();
                    snapshots.Add(source);
                    continue;
                }

                source.HasGeneratedBuffer = true;
                List<TrafficGeneratedSnapshot> generatedSnapshots = new List<TrafficGeneratedSnapshot>(4);
                object generatedBuffer = trafficApi.GetGeneratedConnectionBuffer(EntityManager, modifiedEntity, true);
                int generatedLength = trafficApi.GetBufferLength(generatedBuffer);
                for (int generatedIndex = 0; generatedIndex < generatedLength; generatedIndex++)
                {
                    object generated = trafficApi.GetBufferItem(generatedBuffer, generatedIndex);
                    TrafficGeneratedSnapshot generatedSnapshot = TrafficSnapshotHelpers.CreateGeneratedSnapshot(trafficApi, generated);
                    stats.GeneratedConnections++;
                    if (generatedFilter != null && !generatedFilter(source, generatedSnapshot))
                    {
                        stats.SkippedGeneratedConnections++;
                        continue;
                    }

                    stats.AcceptedGeneratedConnections++;
                    generatedSnapshots.Add(generatedSnapshot);
                }

                source.Connections = generatedSnapshots.ToArray();
                snapshots.Add(source);
            }
        }

        private bool TryReadTrafficGeneratedSnapshots(
            TrafficApi trafficApi,
            Entity modifiedEntity,
            List<TrafficGeneratedSnapshot> snapshots)
        {
            snapshots.Clear();
            if (trafficApi == null ||
                modifiedEntity == Entity.Null ||
                !EntityManager.Exists(modifiedEntity) ||
                !trafficApi.HasGeneratedConnectionBuffer(EntityManager, modifiedEntity))
            {
                return false;
            }

            object generatedBuffer = trafficApi.GetGeneratedConnectionBuffer(EntityManager, modifiedEntity, true);
            int generatedLength = trafficApi.GetBufferLength(generatedBuffer);
            for (int i = 0; i < generatedLength; i++)
            {
                snapshots.Add(TrafficSnapshotHelpers.CreateGeneratedSnapshot(trafficApi, trafficApi.GetBufferItem(generatedBuffer, i)));
            }

            return true;
        }

        private bool TryWriteTrafficSourceSnapshot(
            TrafficApi trafficApi,
            Entity ownerNode,
            object modifiedBuffer,
            TrafficSourceSnapshot source,
            out int writtenConnections)
        {
            writtenConnections = 0;
            if (trafficApi == null || modifiedBuffer == null)
            {
                return false;
            }

            Entity modifiedConnectionEntity = CreateTrafficModifiedConnectionEntity(
                trafficApi,
                ownerNode,
                out object generatedBuffer);

            TrafficGeneratedSnapshot[] connections = source.Connections ?? Array.Empty<TrafficGeneratedSnapshot>();
            for (int i = 0; i < connections.Length; i++)
            {
                TrafficSnapshotHelpers.WriteGeneratedSnapshot(trafficApi, generatedBuffer, connections[i]);
                writtenConnections++;
            }

            trafficApi.AddBufferElement(modifiedBuffer, trafficApi.CreateModifiedLaneConnection(
                source.SourceLaneIndex,
                source.SourceCarriagewayAndGroup,
                source.SourceLanePosition,
                source.SourceEdge,
                modifiedConnectionEntity));
            return true;
        }

        private int RemoveTrafficBufferSourcesForRewrite(
            TrafficApi trafficApi,
            object modifiedBuffer,
            HashSet<SourceLaneKey> rewriteSourceKeys)
        {
            m_KeptTrafficConnections.Clear();
            int removedExisting = 0;
            int originalLength = trafficApi.GetBufferLength(modifiedBuffer);
            for (int i = 0; i < originalLength; i++)
            {
                object existing = trafficApi.GetBufferItem(modifiedBuffer, i);
                SourceLaneKey existingKey = new SourceLaneKey(
                    trafficApi.GetModifiedConnectionEdge(existing),
                    trafficApi.GetModifiedConnectionLaneIndex(existing));
                Entity modifiedEntity = trafficApi.GetModifiedConnectionEntity(existing);
                if (rewriteSourceKeys.Contains(existingKey))
                {
                    removedExisting++;
                    if (modifiedEntity != Entity.Null && EntityManager.Exists(modifiedEntity))
                    {
                        AddMarkerIfMissing<Deleted>(modifiedEntity);
                    }

                    continue;
                }

                m_KeptTrafficConnections.Add(existing);
            }

            trafficApi.ClearBuffer(modifiedBuffer);
            for (int i = 0; i < m_KeptTrafficConnections.Count; i++)
            {
                trafficApi.AddBufferElement(modifiedBuffer, m_KeptTrafficConnections[i]);
            }

            return removedExisting;
        }
    }
}
