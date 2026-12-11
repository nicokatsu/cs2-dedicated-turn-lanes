using System.Collections.Generic;
using Colossal.Entities;
using Game.Common;
using Game.Net;
using Game.Prefabs;
using Game.Tools;
using PocketTurnLanes.Tool;
using PocketTurnLanes.Tool.SplitGeometry;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using static PocketTurnLanes.Tool.SplitGeometry.SplitGeometryMath;

namespace PocketTurnLanes.Systems.Tool.IntersectionTool
{
    public partial class IntersectionToolSystem
    {
        private const float PreviewGeometryTolerance = 1f;
        private int m_PreviewBatch;
        private bool m_UseApproximateShortEdges;
        private readonly List<ShortEdgePreviewPlan> m_ShortEdgeGeometryPlans = new List<ShortEdgePreviewPlan>();

        internal IReadOnlyList<ShortEdgePreviewPlan> PendingShortEdgeGeometry =>
            IsToolEnabled && m_ToolSystem.activeTool == this && m_PreviewState.VisualPending &&
            m_PreviewIntersection == m_HoveredIntersection && m_ShortEdgeGeometryPlans.Count > 0
                ? m_ShortEdgeGeometryPlans : null;

        private void QueueShortEdgeReplacementPreviews(ref JobHandle result)
        {
            int queued = 0;
            foreach (NodeMergeCandidate candidate in m_PreviewNodeMergeCandidates)
            {
                if (TryQueueShortEdgeReplacementPreview(candidate, ref result))
                {
                    queued++;
                }
            }

            Mod.LogDiagnostic($"[IntersectionTool] Short-edge batch={m_PreviewBatch} shown={queued}/{m_PreviewNodeMergeCandidates.Count} definitions={m_ShortEdgeReplacementPreviewQueuedCount} precisePlans={m_ShortEdgeGeometryPlans.Count} approximateReplay={m_UseApproximateShortEdges}.");
        }

        private bool TryQueueShortEdgeReplacementPreview(NodeMergeCandidate candidate, ref JobHandle result)
        {
            if (candidate.ShortEdge == Entity.Null ||
                candidate.TargetPrefab == Entity.Null ||
                !EntityManager.Exists(candidate.ShortEdge))
            {
                Mod.LogDiagnostic($"[IntersectionTool] Short-edge replacement hover preview downgraded: missing short edge or target prefab shortEdge={FormatEntity(candidate.ShortEdge)} targetPrefab={GetPrefabNameFromPrefab(candidate.TargetPrefab)}; road-node merge apply candidate remains queued.");
                return false;
            }

            Entity previewOriginalEdge = candidate.ShortEdge;
            string previewSource = "LiveShortEdge";
            string previewSourceDetail = "no temp short-edge source was requested";
            bool mixed = m_PreviewCandidates.Count > 0;
            if (mixed)
            {
                if (TryFindPreviewShortEdgeSource(candidate, out Entity tempShortEdge, out previewSourceDetail))
                {
                    previewOriginalEdge = tempShortEdge;
                    previewSource = "TempShortEdge";
                }
                else
                {
                    Mod.LogDiagnostic($"[IntersectionTool] Short-edge replacement hover preview downgraded: normal split preview is active but no temp short-edge source could be found shortEdge={FormatEntity(candidate.ShortEdge)} removableNode={FormatEntity(candidate.RemovableNode)} targetPrefab={GetPrefabNameFromPrefab(candidate.TargetPrefab)} detail={previewSourceDetail}; road-node merge apply candidate remains queued.");
                    return false;
                }
            }

            ReplacementCandidate replacementCandidate = CreateShortEdgeReplacementCandidate(
                candidate,
                Entity.Null,
                previewOriginalEdge,
                false);

            if (!TryBuildReplacementDefinitionRequest(replacementCandidate, out ReplacementDefinitionRequest request))
            {
                Mod.LogDiagnostic($"[IntersectionTool] Short-edge replacement hover preview downgraded: could not build replacement definition shortEdge={FormatEntity(candidate.ShortEdge)} targetPrefab={GetPrefabNameFromPrefab(candidate.TargetPrefab)}; road-node merge apply candidate remains queued.");
                return false;
            }

            // Start with the original geometry. Only a complete, uniquely owned pair may
            // be reshaped between vanilla node and edge generation.
            bool precise = !m_UseApproximateShortEdges && candidate.Mode != NodeMergeMode.ShortEdgeReplacementOnly;
            bool needsCompanion = mixed && candidate.Mode == NodeMergeMode.SourcePrefabContinuation;
            ReplacementDefinitionRequest outer = default;
            ShortEdgePreviewPlan plan = null;
            string detail = "single segment";
            if (precise || needsCompanion)
            {
                bool built = TryBuildContinuationPreview(candidate, previewOriginalEdge, mixed,
                    out Entity anchor, out outer, out detail);
                if (precise && built && ShortEdgePreviewGeometry.TryCreate(
                        candidate.MergeRequest.MergedCurve, candidate.ExpectedSplitPosition,
                        candidate.MergeRequest.StartNode == candidate.Node,
                        request.StartNode == anchor, outer.StartNode == anchor, out ShortEdgePreviewGeometry geometry))
                {
                    plan = new ShortEdgePreviewPlan
                    {
                        Batch = m_PreviewBatch,
                        ShortEdge = candidate.ShortEdge,
                        RemovableNode = candidate.RemovableNode,
                        Anchor = anchor,
                        Continuation = candidate.ContinuationEdge,
                        Pocket = PreviewPart(request),
                        Outer = PreviewPart(outer),
                        Geometry = geometry
                    };
                }
                else if (precise)
                {
                    Mod.LogDiagnostic($"[IntersectionTool] Short-edge geometry unavailable shortEdge={FormatEntity(candidate.ShortEdge)} mode={candidate.Mode} companion={built} split={candidate.ExpectedSplitPosition:0.###} detail={detail}. Keeping original length.");
                }

                if (!built && needsCompanion)
                {
                    Mod.LogDiagnostic($"[IntersectionTool] Missing mixed source companion shortEdge={FormatEntity(candidate.ShortEdge)} detail={detail}. Apply candidate retained.");
                    return false;
                }
            }

            request.PreviewOnly = true;
            result = ScheduleReplacementDefinition(request, result);
            m_HasReplacementPreviewDefinitions = true;
            m_ShortEdgeReplacementPreviewQueuedCount++;
            if (plan != null || needsCompanion)
            {
                outer.PreviewOnly = true;
                result = ScheduleReplacementDefinition(outer, result);
                m_ShortEdgeReplacementPreviewQueuedCount++;
                if (plan != null)
                {
                    m_ShortEdgeGeometryPlans.Add(plan);
                }
            }

            Mod.LogDiagnostic($"[IntersectionTool] Queued short-edge preview batch={m_PreviewBatch} mode={candidate.Mode} shortEdge={FormatEntity(candidate.ShortEdge)} source={previewSource}:{FormatEntity(previewOriginalEdge)} continuation={FormatEntity(candidate.ContinuationEdge)} precise={plan != null} originalLength={candidate.ShortEdgeLength:0.##}m expectedSplit={candidate.ExpectedSplitDistance:0.##}m invert={candidate.InvertTarget} postMergeInvert={candidate.PostMergeInvertTarget} sourceDetail={previewSourceDetail} continuationDetail={detail}.");
            return true;
        }

        private static ShortEdgePreviewPart PreviewPart(ReplacementDefinitionRequest request)
        {
            return new ShortEdgePreviewPart
            {
                Source = request.OriginalEdge,
                Prefab = request.Prefab,
                Start = request.StartNode,
                End = request.EndNode
            };
        }

        private bool MatchesGeneratedPart(ShortEdgePreviewPart part, Edge edge, Entity prefab, Entity middle, Entity anchor)
        {
            // Generated temp edges may have no original. Check both oriented endpoints
            // so the two halves of a balanced pair cannot be confused.
            return prefab == part.Prefab && (part.Start == anchor
                ? edge.m_Start == middle && TempEntityHelpers.IsSameOrTempOriginal(EntityManager, edge.m_End, part.End)
                : edge.m_End == middle && TempEntityHelpers.IsSameOrTempOriginal(EntityManager, edge.m_Start, part.Start));
        }

        private bool VerifyShortEdgePreviewGeometry(ref JobHandle result)
        {
            if (m_ShortEdgeGeometryPlans.Count == 0)
            {
                return true;
            }

            int elapsed = UnityEngine.Time.frameCount - m_NormalReplacementPreviewCompletedFrame;
            using (NativeArray<Entity> edges = m_TempPreviewEdgeQuery.ToEntityArray(Allocator.Temp))
            {
                foreach (ShortEdgePreviewPlan plan in m_ShortEdgeGeometryPlans)
                {
                    float positionError = float.PositiveInfinity;
                    float pocketError = float.PositiveInfinity;
                    float outerError = float.PositiveInfinity;
                    if (plan.AdjustedNode != Entity.Null &&
                        EntityManager.TryGetComponent(plan.AdjustedNode, out Temp temp) &&
                        TempEntityHelpers.IsUsableTemp(temp) && temp.m_Original == plan.Anchor &&
                        !EntityManager.HasComponent<Deleted>(plan.AdjustedNode) &&
                        EntityManager.TryGetComponent(plan.AdjustedNode, out Node node))
                    {
                        positionError = math.distance(node.m_Position, plan.Geometry.Split);
                        for (int i = 0; i < edges.Length; i++)
                        {
                            Entity entity = edges[i];
                            Edge edge = EntityManager.GetComponentData<Edge>(entity);
                            if (edge.m_Start != plan.AdjustedNode && edge.m_End != plan.AdjustedNode)
                            {
                                continue;
                            }

                            Temp edgeTemp = EntityManager.GetComponentData<Temp>(entity);
                            if (!TempEntityHelpers.IsUsableTemp(edgeTemp))
                            {
                                continue;
                            }

                            Entity prefab = EntityManager.GetComponentData<PrefabRef>(entity).m_Prefab;
                            float length = GetCurveLength(EntityManager.GetComponentData<Curve>(entity));
                            if (MatchesGeneratedPart(plan.Pocket, edge, prefab, plan.AdjustedNode, plan.Anchor))
                            {
                                pocketError = math.abs(length - plan.Geometry.PocketLength);
                            }
                            else if (MatchesGeneratedPart(plan.Outer, edge, prefab, plan.AdjustedNode, plan.Anchor))
                            {
                                outerError = math.abs(length - plan.Geometry.OuterLength);
                            }
                        }
                    }

                    bool verified = positionError <= PreviewGeometryTolerance &&
                                    pocketError <= PreviewGeometryTolerance && outerError <= PreviewGeometryTolerance;
                    if (!verified && elapsed < MaxReplacementPreviewWaitFrames)
                    {
                        return false;
                    }

                    Mod.LogDiagnostic($"[IntersectionTool] Short-edge preview check batch={plan.Batch} edge={FormatEntity(plan.ShortEdge)} adjustedNode={FormatEntity(plan.AdjustedNode)} verified={verified} elapsed={elapsed} positionError={positionError:0.##}m pocketError={pocketError:0.##}m outerError={outerError:0.##}m.");
                    if (!verified)
                    {
                        // Never append a second replacement to a dirty graph. Replay the
                        // validated splits once, leaving the captured apply candidates intact.
                        applyMode = ApplyMode.Clear;
                        result = DestroyToolDefinitions(result);
                        ResetVisualBatch();
                        m_UseApproximateShortEdges = true;
                        foreach (SplitCandidate split in m_PreviewCandidates)
                        {
                            result = ScheduleSplitDefinition(CapturedSplitRequest(split), result);
                        }

                        Mod.LogDiagnostic($"[IntersectionTool] Rebuilding original-length hover preview node={FormatEntity(m_PreviewIntersection)} batch={m_PreviewBatch} candidatesRetained={m_PreviewEdgeCount}.");
                        return false;
                    }
                }
            }

            return true;
        }

        private bool TryFindPreviewShortEdgeSource(
            NodeMergeCandidate candidate,
            out Entity previewEdge,
            out string detail)
        {
            previewEdge = Entity.Null;
            detail = string.Empty;

            if (!EntityManager.TryGetComponent(candidate.ShortEdge, out Edge shortEdge) ||
                !EntityManager.TryGetComponent(candidate.ShortEdge, out Curve shortCurve))
            {
                detail = "missing live shortEdge Edge/Curve";
                return false;
            }

            float expectedLength = shortCurve.m_Length > 0.01f
                ? shortCurve.m_Length
                : candidate.ShortEdgeLength;
            return TryFindTempPreviewSourceEdge(
                candidate.ShortEdge,
                shortEdge,
                candidate.SourcePrefab,
                candidate.TargetPrefab,
                expectedLength,
                0.5f,
                false,
                "sourceOrTargetPrefabMatches",
                out previewEdge,
                out detail);
        }

        private bool TryBuildContinuationPreview(
            NodeMergeCandidate candidate, Entity previewShortEdge, bool mixed,
            out Entity anchor, out ReplacementDefinitionRequest request, out string detail)
        {
            request = default;
            if (!TryGetPreviewShortEdgeRemovableNode(candidate, previewShortEdge, out anchor, out detail))
            {
                return false;
            }

            // Balanced merges preserve the opposite target on the far side.
            Entity prefab = candidate.MergeRequest.Prefab;
            Entity source = candidate.ContinuationEdge;
            if (mixed && TryFindPreviewSourceEdge(source, prefab, "continuation", out Entity temp, out _))
            {
                source = temp;
            }

            if (!EntityManager.TryGetComponent(source, out Edge edge) ||
                !EntityManager.TryGetComponent(source, out Curve curve) ||
                !EntityManager.TryGetComponent(source, out PrefabRef prefabRef) ||
                prefabRef.m_Prefab != prefab || EntityManager.HasComponent<Owner>(source) ||
                EntityManager.HasComponent<Deleted>(source))
            {
                detail = $"invalid continuation={FormatEntity(source)} expectedPrefab={FormatEntity(prefab)}";
                return false;
            }

            bool start = TempEntityHelpers.IsSameOrTempOriginal(EntityManager, edge.m_Start, candidate.RemovableNode);
            bool end = TempEntityHelpers.IsSameOrTempOriginal(EntityManager, edge.m_End, candidate.RemovableNode);
            if (start == end || !TempEntityHelpers.IsSameOrTempOriginal(
                    EntityManager, start ? edge.m_End : edge.m_Start, candidate.FarNode))
            {
                detail = $"ambiguous continuation={FormatEntity(source)} removable={FormatEntity(candidate.RemovableNode)} far={FormatEntity(candidate.FarNode)}";
                return false;
            }

            // A live continuation must use the same temp anchor as the short definition.
            detail = $"source={FormatEntity(source)} live={source == candidate.ContinuationEdge} anchor={FormatEntity(anchor)} start={start}";
            return TryBuildPreviewSourceDefinitionRequest(source, prefab,
                start ? anchor : edge.m_Start, end ? anchor : edge.m_End,
                curve.m_Bezier, curve.m_Length, out request);
        }

        private bool TryGetPreviewShortEdgeRemovableNode(
            NodeMergeCandidate candidate,
            Entity previewShortEdge,
            out Entity previewRemovableNode,
            out string detail)
        {
            previewRemovableNode = Entity.Null;
            detail = string.Empty;

            if (!EntityManager.TryGetComponent(previewShortEdge, out Edge previewEdge))
            {
                detail = $"missing preview short-edge Edge previewShortEdge={FormatEntity(previewShortEdge)}";
                return false;
            }

            bool startMatches = TempEntityHelpers.IsSameOrTempOriginal(EntityManager, previewEdge.m_Start, candidate.RemovableNode);
            bool endMatches = TempEntityHelpers.IsSameOrTempOriginal(EntityManager, previewEdge.m_End, candidate.RemovableNode);
            if (startMatches == endMatches)
            {
                detail = $"ambiguous removable endpoint previewShortEdge={FormatEntity(previewShortEdge)} start={FormatEntity(previewEdge.m_Start)} end={FormatEntity(previewEdge.m_End)} removableNode={FormatEntity(candidate.RemovableNode)} startMatches={startMatches} endMatches={endMatches}";
                return false;
            }

            if (!TempEntityHelpers.IsSameOrTempOriginal(EntityManager,
                    startMatches ? previewEdge.m_End : previewEdge.m_Start, candidate.Node))
            {
                detail = $"short edge no longer touches the intersection node={FormatEntity(candidate.Node)}";
                return false;
            }

            previewRemovableNode = startMatches ? previewEdge.m_Start : previewEdge.m_End;
            detail = $"previewRemovableNode={FormatEntity(previewRemovableNode)} previewShortStart={FormatEntity(previewEdge.m_Start)} previewShortEnd={FormatEntity(previewEdge.m_End)} removableSide={(startMatches ? "start" : "end")}";
            return true;
        }

        private bool TryFindPreviewSourceEdge(
            Entity sourceEdge,
            Entity sourcePrefab,
            string label,
            out Entity previewEdge,
            out string detail)
        {
            previewEdge = Entity.Null;
            detail = string.Empty;

            if (!EntityManager.TryGetComponent(sourceEdge, out Edge sourceEdgeData) ||
                !EntityManager.TryGetComponent(sourceEdge, out Curve sourceCurve))
            {
                detail = $"missing live {label} Edge/Curve";
                return false;
            }

            float expectedLength = GetCurveLength(sourceCurve);
            return TryFindTempPreviewSourceEdge(
                sourceEdge,
                sourceEdgeData,
                sourcePrefab,
                Entity.Null,
                expectedLength,
                0f,
                true,
                "sourcePrefabMatches",
                out previewEdge,
                out detail);
        }

        private bool TryFindTempPreviewSourceEdge(
            Entity sourceEdge,
            Edge sourceEdgeData,
            Entity sourcePrefab,
            Entity alternatePrefab,
            float expectedLength,
            float alternatePrefabPenalty,
            bool includeLengthToleranceInDetail,
            string prefabMatchCountName,
            out Entity previewEdge,
            out string detail)
        {
            previewEdge = Entity.Null;
            detail = string.Empty;

            EdgeLookupSelection selection = EdgeLookupSelection.Create();
            EdgeLookupRejectedCandidate bestRejected = EdgeLookupRejectedCandidate.CreateLength();
            int tempEdgeCount = 0;
            int identityMatches = 0;
            int prefabMatches = 0;

            using (NativeArray<Entity> entities = m_TempPreviewEdgeQuery.ToEntityArray(Allocator.Temp))
            using (NativeArray<Temp> temps = m_TempPreviewEdgeQuery.ToComponentDataArray<Temp>(Allocator.Temp))
            {
                for (int i = 0; i < entities.Length; i++)
                {
                    Entity edgeEntity = entities[i];
                    Temp temp = temps[i];
                    if (!TempEntityHelpers.IsUsableTemp(temp) ||
                        !EntityManager.TryGetComponent(edgeEntity, out Edge edge) ||
                        !EntityManager.TryGetComponent(edgeEntity, out Curve curve) ||
                        !EntityManager.TryGetComponent(edgeEntity, out PrefabRef prefabRef))
                    {
                        continue;
                    }

                    tempEdgeCount++;
                    bool originalMatch = temp.m_Original == sourceEdge;
                    bool endpointMatch = TempEntityHelpers.HasSameOrTempOriginalUndirectedEndpoints(
                        EntityManager,
                        edge.m_Start,
                        edge.m_End,
                        sourceEdgeData.m_Start,
                        sourceEdgeData.m_End);
                    if (!originalMatch && !endpointMatch)
                    {
                        continue;
                    }

                    identityMatches++;
                    if (prefabRef.m_Prefab != sourcePrefab &&
                        (alternatePrefab == Entity.Null || prefabRef.m_Prefab != alternatePrefab))
                    {
                        continue;
                    }

                    prefabMatches++;
                    float lengthError = math.abs(curve.m_Length - expectedLength);
                    float prefabPenalty = prefabRef.m_Prefab == sourcePrefab ? 0f : alternatePrefabPenalty;
                    float score = lengthError + prefabPenalty + (originalMatch ? 0f : 0.25f);
                    if (lengthError > PocketEdgeLengthTolerance)
                    {
                        bestRejected.RecordLength(edgeEntity, lengthError);
                        continue;
                    }

                    selection.Record(edgeEntity, score, lengthError);
                }
            }

            string lengthToleranceDetail = includeLengthToleranceInDetail
                ? $" lengthTolerance={PocketEdgeLengthTolerance:0.##}m"
                : string.Empty;
            if (selection.Edge != Entity.Null)
            {
                previewEdge = selection.Edge;
                detail = $"tempPreviewEdge={FormatEntity(previewEdge)} expectedLength={expectedLength:0.##}m{lengthToleranceDetail} tempEdges={tempEdgeCount} identityMatches={identityMatches} {prefabMatchCountName}={prefabMatches}";
                return true;
            }

            detail = $"expectedLength={expectedLength:0.##}m{lengthToleranceDetail} tempEdges={tempEdgeCount} identityMatches={identityMatches} {prefabMatchCountName}={prefabMatches} bestRejectedEdge={FormatEntity(bestRejected.Edge)} bestRejectedLengthError={FormatMeters(bestRejected.LengthError)}";
            return false;
        }

    }
}
