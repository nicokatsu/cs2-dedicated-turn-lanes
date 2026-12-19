using System;
using System.Collections.Generic;
using System.Linq;
using Colossal.Entities;
using Game.Common;
using Game.Net;
using PocketTurnLanes.Tool.Traffic;
using Unity.Entities;

namespace PocketTurnLanes.Systems.Tool.SplitLaneConnectionFix
{
    public partial class SplitLaneConnectionFixSystem
    {
        [System.Diagnostics.Conditional("DEBUG"), System.Diagnostics.Conditional("DEDICATED_TURN_LANES_DEV")]
        internal void LogSplitTraffic(Entity node, Entity pocket, string stage)
        {
            if (!Diagnostics.ModLogger.DiagnosticLoggingEnabled || m_TrafficApi == null)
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
                var saved = new List<TrafficSourceSnapshot>();
                TryReadTrafficSourceSnapshots(m_TrafficApi, node, s => s.SourceEdge == pocket, null, saved, out _, out string detail);
                string records = string.Join(", ", saved.Select(s =>
                    $"{s.SourceLaneIndex}@{FormatEntity(s.ModifiedConnectionEntity)}=" +
                    (!s.HasGeneratedBuffer ? "missingBuffer" : s.Connections.Length == 0 ? "empty" :
                        string.Join("+", s.Connections.Select(c => $"{FormatEntity(c.TargetEdge)}:{c.TargetLaneIndex}[{c.Method}]")))));

                CollectEdgeCarLaneEndpoints(pocket, node, EndpointRole.SourceEndAtNode, m_ReverseSourceLanes);
                CollectEdgeCarLaneEndpoints(outer, node, EndpointRole.TargetStartAtNode, m_ReverseTargetLanes);
                CollectConnectorLanes(node, pocket, outer, m_ExistingConnectorLanes);
                Mod.LogDiagnostic($"[SplitTraffic] stage={stage} frame={UnityEngine.Time.frameCount} node={FormatEntity(node)} pocket={FormatEntity(pocket)} outer={FormatEntity(outer)} " +
                    $"{detail} saved=[{records}] actual=[{FormatConnectorLanes(m_ExistingConnectorLanes)}] " +
                    $"sources=[{FormatLaneOrder(m_ReverseSourceLanes)}] targets=[{FormatLaneOrder(m_ReverseTargetLanes)}]");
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
