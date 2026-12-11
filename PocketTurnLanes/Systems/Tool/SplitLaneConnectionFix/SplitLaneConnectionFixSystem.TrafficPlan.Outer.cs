using System.Collections.Generic;
using Colossal.Entities;
using Game.Net;
using Game.Pathfind;
using PocketTurnLanes.Tool.Traffic;
using Unity.Entities;
using SubLane = Game.Net.SubLane;

namespace PocketTurnLanes.Systems.Tool.SplitLaneConnectionFix
{
    public partial class SplitLaneConnectionFixSystem
    {
        private void AddRuntimeOuterPreservationMappingsToPlan(Request request, TrafficMappingPlan plan)
        {
            AddRuntimeOuterPreservationMappingsToPlan(request, plan, request.PreservationForwardMappings, "forward");
            AddRuntimeOuterPreservationMappingsToPlan(request, plan, request.PreservationReverseMappings, "reverse");
        }

        private void AddRuntimeOuterPreservationMappingsToPlan(
            Request request,
            TrafficMappingPlan plan,
            IReadOnlyList<LaneMapping> mappings,
            string direction)
        {
            if (mappings == null || mappings.Count == 0)
            {
                return;
            }

            int beforeRuntime = plan.PreservationRuntimeConnections;
            int beforeSkipped = plan.PreservationSkipped;
            HashSet<SourceLaneKey> runtimeSources = new HashSet<SourceLaneKey>();
            for (int i = 0; i < mappings.Count; i++)
            {
                LaneMapping mapping = mappings[i];

                if (!TryFindMappingEndpoint(request, mapping.SourceEdge, mapping.SourceLaneIndex, source: true, out LaneEndpoint sourceEndpoint) ||
                    !TryFindMappingEndpoint(request, mapping.TargetEdge, mapping.TargetLaneIndex, source: false, out LaneEndpoint targetEndpoint))
                {
                    plan.PreservationSkipped++;
                    continue;
                }

                PathMethod method = TrafficPathMethods.RestrictPreservedTrafficPathMethodToEndpoints(
                    TrafficPathMethods.GetOuterPreservationPathMethod(mapping.Method, sourceEndpoint, targetEndpoint),
                    sourceEndpoint,
                    targetEndpoint);
                if (method == 0)
                {
                    plan.PreservationSkipped++;
                    continue;
                }

                mapping.Method = method;
                mapping.IsPreservationOnly = true;
                mapping.HasPreservedPathMethods = true;
                SourceLaneKey sourceKey = new SourceLaneKey(mapping.SourceEdge, mapping.SourceLaneIndex);
                TrafficMappingPlanPreservation.AddOrMergePreservationMapping(
                    plan,
                    mapping,
                    sourceKey);
                plan.PreservationRuntimeConnections++;
                plan.PreservationOverlayRuntimeConnections++;
                runtimeSources.Add(sourceKey);
            }

            int added = plan.PreservationRuntimeConnections - beforeRuntime;
            int skipped = plan.PreservationSkipped - beforeSkipped;
            if (direction == "forward")
            {
                plan.ForwardPreservationConnections += added;
            }
            else
            {
                plan.ReversePreservationConnections += added;
            }

            Mod.LogDiagnostic($"[SplitLaneConnectionFix] Added runtime outer preservation mappings to unified plan splitNode={FormatEntity(request.SplitNode)} direction={direction} runtimeSources={FormatSourceLaneKeys(runtimeSources)} runtimeConnections={added} skipped={skipped} mappings={FormatMappings(mappings)}.");
        }

        private void CopyTrafficSnapshotOuterPreservationOverlayToPlan(
            TrafficApi trafficApi,
            Request request,
            object modifiedBuffer,
            TrafficMappingPlan plan)
        {
            if (trafficApi == null ||
                modifiedBuffer == null ||
                plan.BySource.Count == 0)
            {
                return;
            }

            HashSet<SourceLaneKey> sourceKeys = new HashSet<SourceLaneKey>(plan.BySource.Keys);
            List<TrafficSourceSnapshot> sourceSnapshots = new List<TrafficSourceSnapshot>(sourceKeys.Count);
            TrafficSnapshotReadStats readStats = default;
            ReadTrafficSourceSnapshotsFromBuffer(
                trafficApi,
                modifiedBuffer,
                source => sourceKeys.Contains(new SourceLaneKey(source.SourceEdge, source.SourceLaneIndex)),
                null,
                sourceSnapshots,
                ref readStats);
            plan.PreservationSkipped += readStats.MissingGeneratedBuffers;

            HashSet<SourceLaneKey> overlaySources = new HashSet<SourceLaneKey>();
            int beforeSnapshot = plan.PreservationOverlaySnapshotConnections;
            int beforeSkipped = plan.PreservationSkipped;
            int sameEdgeUturnCandidates = 0;
            for (int i = 0; i < sourceSnapshots.Count; i++)
            {
                TrafficGeneratedSnapshot[] connections =
                    sourceSnapshots[i].Connections ?? System.Array.Empty<TrafficGeneratedSnapshot>();
                for (int generatedIndex = 0; generatedIndex < connections.Length; generatedIndex++)
                {
                    TrafficGeneratedSnapshot generated = connections[generatedIndex];
                    SourceLaneKey sourceKey = new SourceLaneKey(generated.SourceEdge, generated.SourceLaneIndex);
                    if (!sourceKeys.Contains(sourceKey))
                    {
                        continue;
                    }

                    if (!TryFindMappingEndpoint(request, generated.SourceEdge, generated.SourceLaneIndex, source: true, out LaneEndpoint sourceEndpoint) ||
                        !TryFindMappingEndpoint(request, generated.TargetEdge, generated.TargetLaneIndex, source: false, out LaneEndpoint targetEndpoint))
                    {
                        plan.PreservationSkipped++;
                        continue;
                    }

                    bool sameEdgeUturn = generated.SourceEdge == generated.TargetEdge;
                    if (sameEdgeUturn)
                    {
                        sameEdgeUturnCandidates++;
                    }

                    PathMethod preservedMethod = sameEdgeUturn
                        ? TrafficPathMethods.SanitizePreservedTrafficPathMethod(generated.Method)
                        : plan.RoadRepairSourceKeys.Contains(sourceKey)
                        ? TrafficPathMethods.GetOuterPreservationPathMethod(generated.Method, sourceEndpoint, targetEndpoint)
                        : TrafficPathMethods.SanitizePreservedTrafficPathMethod(generated.Method);
                    PathMethod method = TrafficPathMethods.RestrictPreservedTrafficPathMethodToEndpoints(
                        preservedMethod,
                        sourceEndpoint,
                        targetEndpoint);
                    if (method == 0)
                    {
                        continue;
                    }

                    LaneMapping mapping = TrafficMappingPlanPreservation.CreatePreservationMapping(generated, method);
                    TrafficMappingPlanPreservation.AddOrMergePreservationMapping(
                        plan,
                        mapping,
                        sourceKey);
                    plan.PreservationOverlaySnapshotConnections++;
                    overlaySources.Add(sourceKey);
                }
            }

            int snapshotConnections = plan.PreservationOverlaySnapshotConnections - beforeSnapshot;
            int skipped = plan.PreservationSkipped - beforeSkipped;
            Mod.LogDiagnostic($"[SplitLaneConnectionFix] Traffic snapshot outer preservation overlay scan complete splitNode={FormatEntity(request.SplitNode)} sourceKeys={FormatSourceLaneKeys(sourceKeys)} overlaySources={FormatSourceLaneKeys(overlaySources)} snapshotConnections={snapshotConnections} skipped={skipped} sameEdgeUturnCandidates={sameEdgeUturnCandidates} finalUturnPolicy=outerAuditSuppress readStats=({TrafficSnapshotHelpers.FormatReadStats(readStats)}).");
        }

        private void AddSkippedRoadDirectionPreservationToPlan(
            TrafficApi trafficApi,
            Request request,
            object modifiedBuffer,
            TrafficMappingPlan plan,
            RoadDirectionPlan direction)
        {
            AddSkippedRoadDirectionPreservationToPlan(
                trafficApi,
                request,
                modifiedBuffer,
                plan,
                direction.SourceEdge,
                direction.TargetEdge,
                direction.SourceLanes,
                direction.Name,
                direction.SkipReason);
        }

        private void AddSkippedRoadDirectionPreservationToPlan(
            TrafficApi trafficApi,
            Request request,
            object modifiedBuffer,
            TrafficMappingPlan plan,
            Entity sourceEdge,
            Entity targetEdge,
            IReadOnlyList<LaneEndpoint> sourceLanes,
            string direction,
            string skipReason)
        {
            HashSet<SourceLaneKey> sourceKeys = new HashSet<SourceLaneKey>();
            if (sourceLanes != null)
            {
                for (int i = 0; i < sourceLanes.Count; i++)
                {
                    sourceKeys.Add(new SourceLaneKey(sourceEdge, sourceLanes[i].LaneIndex));
                }
            }

            if (sourceKeys.Count == 0)
            {
                plan.PreservationSkipped++;
                Mod.LogDiagnostic($"[SplitLaneConnectionFix] Skipped road preservation has no source endpoints splitNode={FormatEntity(request.SplitNode)} direction={direction} sourceEdge={FormatEntity(sourceEdge)} targetEdge={FormatEntity(targetEdge)} reason={skipReason}.");
                return;
            }

            HashSet<SourceLaneKey> trafficSnapshotSources = new HashSet<SourceLaneKey>();
            int beforeTraffic = plan.PreservationTrafficSnapshotConnections;
            int beforeRuntime = plan.PreservationRuntimeConnections;
            int beforeSkipped = plan.PreservationSkipped;

            CopyTrafficSnapshotRoadPreservationToPlan(
                trafficApi,
                request,
                modifiedBuffer,
                plan,
                sourceEdge,
                targetEdge,
                sourceKeys,
                trafficSnapshotSources,
                direction);

            HashSet<SourceLaneKey> runtimeSources = new HashSet<SourceLaneKey>();
            CollectConnectorLanes(request.SplitNode, sourceEdge, targetEdge, m_ExistingConnectorLanes);
            for (int i = 0; i < m_ExistingConnectorLanes.Count; i++)
            {
                ConnectorLane connector = m_ExistingConnectorLanes[i];
                SourceLaneKey sourceKey = new SourceLaneKey(connector.SourceEdge, connector.SourceLaneIndex);
                if (!sourceKeys.Contains(sourceKey) ||
                    trafficSnapshotSources.Contains(sourceKey) ||
                    plan.RoadRepairSourceKeys.Contains(sourceKey) ||
                    connector.TargetEdge == connector.SourceEdge)
                {
                    continue;
                }

                if (!TryFindMappingEndpoint(request, connector.SourceEdge, connector.SourceLaneIndex, source: true, out LaneEndpoint sourceEndpoint) ||
                    !TryFindMappingEndpoint(request, connector.TargetEdge, connector.TargetLaneIndex, source: false, out LaneEndpoint targetEndpoint))
                {
                    plan.PreservationSkipped++;
                    continue;
                }

                PathMethod method = TrafficPathMethods.RestrictPreservedTrafficPathMethodToEndpoints(
                    TrafficPathMethods.SanitizePreservedTrafficPathMethod(connector.PathMethods),
                    sourceEndpoint,
                    targetEndpoint);
                if (method == 0)
                {
                    plan.PreservationSkipped++;
                    continue;
                }

                LaneMapping mapping = new LaneMapping
                {
                    SourceEdge = connector.SourceEdge,
                    TargetEdge = connector.TargetEdge,
                    SourceLaneIndex = connector.SourceLaneIndex,
                    TargetLaneIndex = connector.TargetLaneIndex,
                    Method = method,
                    IsBranch = false,
                    IsPreservationOnly = true,
                    IsUnsafe = (connector.CarFlags & (CarLaneFlags.Unsafe | CarLaneFlags.Forbidden)) != 0,
                    TemplateEntity = connector.Entity,
                    TemplatePathMethods = connector.PathMethods,
                    HasPreservedPathMethods = true
                };
                TrafficMappingPlanPreservation.AddOrMergePreservationMapping(
                    plan,
                    mapping,
                    sourceKey);
                plan.PreservationRuntimeConnections++;
                runtimeSources.Add(sourceKey);
            }

            int missingSources = 0;
            foreach (SourceLaneKey sourceKey in sourceKeys)
            {
                if (!trafficSnapshotSources.Contains(sourceKey) &&
                    !runtimeSources.Contains(sourceKey) &&
                    !plan.RoadRepairSourceKeys.Contains(sourceKey))
                {
                    missingSources++;
                }
            }

            if (missingSources > 0)
            {
                plan.PreservationSkipped += missingSources;
            }

            int trafficConnections = plan.PreservationTrafficSnapshotConnections - beforeTraffic;
            int runtimeConnections = plan.PreservationRuntimeConnections - beforeRuntime;
            int skipped = plan.PreservationSkipped - beforeSkipped;
            if (direction == "forward")
            {
                plan.ForwardPreservationConnections += trafficConnections + runtimeConnections;
            }
            else
            {
                plan.ReversePreservationConnections += trafficConnections + runtimeConnections;
            }

            Mod.LogDiagnostic($"[SplitLaneConnectionFix] Added skipped road preservation to unified plan splitNode={FormatEntity(request.SplitNode)} direction={direction} sourceEdge={FormatEntity(sourceEdge)} targetEdge={FormatEntity(targetEdge)} skipReason={skipReason} sourceKeys={FormatSourceLaneKeys(sourceKeys)} trafficSnapshotSources={FormatSourceLaneKeys(trafficSnapshotSources)} runtimeFallbackSources={FormatSourceLaneKeys(runtimeSources)} trafficSnapshotConnections={trafficConnections} runtimeConnections={runtimeConnections} skipped={skipped} runtimeConnectors={FormatConnectorLanes(m_ExistingConnectorLanes)}.");
        }

        private void CopyTrafficSnapshotRoadPreservationToPlan(
            TrafficApi trafficApi,
            Request request,
            object modifiedBuffer,
            TrafficMappingPlan plan,
            Entity sourceEdge,
            Entity targetEdge,
            HashSet<SourceLaneKey> sourceKeys,
            HashSet<SourceLaneKey> trafficSnapshotSources,
            string direction)
        {
            if (modifiedBuffer == null)
            {
                plan.PreservationSkipped += sourceKeys.Count;
                return;
            }

            List<TrafficSourceSnapshot> sourceSnapshots = new List<TrafficSourceSnapshot>(sourceKeys.Count);
            TrafficSnapshotReadStats readStats = default;
            ReadTrafficSourceSnapshotsFromBuffer(
                trafficApi,
                modifiedBuffer,
                source =>
                {
                    SourceLaneKey modifiedKey = new SourceLaneKey(source.SourceEdge, source.SourceLaneIndex);
                    return sourceKeys.Contains(modifiedKey) && !plan.RoadRepairSourceKeys.Contains(modifiedKey);
                },
                null,
                sourceSnapshots,
                ref readStats);
            plan.PreservationSkipped += readStats.MissingGeneratedBuffers;

            for (int i = 0; i < sourceSnapshots.Count; i++)
            {
                TrafficGeneratedSnapshot[] connections =
                    sourceSnapshots[i].Connections ?? System.Array.Empty<TrafficGeneratedSnapshot>();
                for (int generatedIndex = 0; generatedIndex < connections.Length; generatedIndex++)
                {
                    TrafficGeneratedSnapshot generated = connections[generatedIndex];
                    SourceLaneKey sourceKey = new SourceLaneKey(generated.SourceEdge, generated.SourceLaneIndex);
                    if (generated.SourceEdge != sourceEdge ||
                        (generated.TargetEdge != targetEdge &&
                         generated.TargetEdge != sourceEdge) ||
                        !sourceKeys.Contains(sourceKey))
                    {
                        continue;
                    }

                    if (!TryFindMappingEndpoint(request, generated.SourceEdge, generated.SourceLaneIndex, source: true, out LaneEndpoint sourceEndpoint) ||
                        !TryFindMappingEndpoint(request, generated.TargetEdge, generated.TargetLaneIndex, source: false, out LaneEndpoint targetEndpoint))
                    {
                        plan.PreservationSkipped++;
                        continue;
                    }

                    PathMethod method = TrafficPathMethods.RestrictPreservedTrafficPathMethodToEndpoints(
                        TrafficPathMethods.SanitizePreservedTrafficPathMethod(generated.Method),
                        sourceEndpoint,
                        targetEndpoint);
                    if (method == 0)
                    {
                        plan.PreservationSkipped++;
                        continue;
                    }

                    LaneMapping mapping = TrafficMappingPlanPreservation.CreatePreservationMapping(generated, method);
                    TrafficMappingPlanPreservation.AddOrMergePreservationMapping(
                        plan,
                        mapping,
                        sourceKey);
                    plan.PreservationTrafficSnapshotConnections++;
                    trafficSnapshotSources.Add(sourceKey);
                }
            }

            Mod.LogDiagnostic($"[SplitLaneConnectionFix] Traffic snapshot preservation scan complete splitNode={FormatEntity(request.SplitNode)} direction={direction} sourceEdge={FormatEntity(sourceEdge)} targetEdge={FormatEntity(targetEdge)} sourceKeys={FormatSourceLaneKeys(sourceKeys)} trafficSnapshotSources={FormatSourceLaneKeys(trafficSnapshotSources)}.");
        }

        private void CollectLogicalUturnSuppressionSourcesForPlan(Request request, TrafficMappingPlan plan)
        {
            if (!EntityManager.TryGetBuffer(request.SplitNode, true, out DynamicBuffer<SubLane> subLanes))
            {
                return;
            }

            CollectStaleSplitNodeUturnConnectorLanes(request.SplitNode, request.OuterEdge, request.PocketEdge, subLanes, m_StaleConnectorLanes);
            plan.StaleUturnConnections = m_StaleConnectorLanes.Count;
            foreach (SourceLaneKey sourceKey in TrafficUturnSuppressionPlanner.BuildStaleSourceKeys(m_StaleConnectorLanes))
            {
                plan.StaleUturnSourceKeys.Add(sourceKey);
            }

            if (plan.StaleUturnSourceKeys.Count == 0)
            {
                return;
            }

            CollectSplitNodeConnectorLanes(request.SplitNode, request.OuterEdge, request.PocketEdge, subLanes, m_ConnectorLanes);
            foreach (SourceLaneKey sourceKey in plan.StaleUturnSourceKeys)
            {
                if (TrafficUturnSuppressionPlanner.CountRuntimeNonUturnConnections(sourceKey, m_ConnectorLanes) > 0)
                {
                    plan.RuntimeNonUturnSourceKeys.Add(sourceKey);
                    continue;
                }

                if (TryFindMappingEndpoint(request, sourceKey.Edge, sourceKey.LaneIndex, source: true, out _))
                {
                    TrafficUturnSuppressionPlanner.EnsureTrafficPlanSource(plan.BySource, sourceKey);
                }
            }
        }
    }
}
