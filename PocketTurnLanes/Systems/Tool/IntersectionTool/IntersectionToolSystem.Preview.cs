using System.Collections.Generic;
using Colossal.Entities;
using Colossal.Mathematics;
using Game.Common;
using Game.Net;
using Game.Prefabs;
using Game.Tools;
using PocketTurnLanes.Diagnostics;
using PocketTurnLanes.Tool;
using PocketTurnLanes.Tool.PrefabMatching;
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
        private bool HasPreviewState()
        {
            return m_PreviewState.CandidatesReady ||
                   m_PreviewState.ClickPending ||
                   m_RebuildSplitPreviewForApply ||
                   m_HasReplacementPreviewDefinitions ||
                   m_PreviewNodeMergeCandidates.Count > 0 ||
                   m_AppliedNodeMergeCandidates.Count > 0 ||
                   m_VerifyAppliedNodeMerges ||
                   m_PreviewIntersection != Entity.Null ||
                   m_PreviewEdge != Entity.Null ||
                   m_PreviewEdgeCount > 0;
        }

        private void ResetPreviewState()
        {
            m_PreviewIntersection = Entity.Null;
            m_PreviewEdge = Entity.Null;
            m_PreviewState.Reset();
            m_ApplyRetryNextFrame = false;
            m_ApplyReplacementNextFrame = false;
            m_RebuildSplitPreviewForApply = false;
            m_PreviewCreatedFrame = -1;
            m_NodeMergeVerificationStartedFrame = -1;
            m_PreviewEdgeCount = 0;
            ResetVisualBatch();
            m_NodeMergeDefinitionsReadyForApply = false;
            m_PreviewCandidates.Clear();
            m_NextPreviewCandidates.Clear();
            m_AppliedCandidates.Clear();
            m_PreviewNodeMergeCandidates.Clear();
            m_AppliedNodeMergeCandidates.Clear();
            m_VerifyAppliedSplits = false;
            m_VerifyAppliedNodeMerges = false;
            m_QueuedReplacementCandidates.Clear();
            m_AppliedReplacementCandidates.Clear();
            m_PendingLaneRepairCandidates.Clear();
            m_VerifyAppliedReplacements = false;
        }

        private void ResetVisualBatch()
        {
            m_PreviewBatch++;
            m_UseApproximateShortEdges = false;
            m_HasReplacementPreviewDefinitions = false;
            m_ShortEdgeReplacementPreviewQueuedCount = 0;
            m_ShortEdgeGeometryPlans.Clear();
            m_NormalReplacementPreviewQueuedCount = 0;
            m_NormalReplacementPreviewStartedFrame = -1;
            m_NormalReplacementPreviewCompletedFrame = -1;
            m_NormalReplacementPreviewPlanBuffer.Clear();
        }

        private JobHandle ClearPreviewDefinitions(JobHandle inputDeps, string reason)
        {
            applyMode = ApplyMode.Clear;
            JobHandle result = DestroyToolDefinitions(inputDeps);
            ResetPreviewState();
            Mod.LogDiagnostic($"[IntersectionTool] Cleared split preview definitions ({reason}).");
            return result;
        }

        private JobHandle ValidateSplitPreview(JobHandle inputDeps)
        {
            if (UnityEngine.Time.frameCount <= m_PreviewCreatedFrame)
            {
                return inputDeps;
            }

            m_NextPreviewCandidates.Clear();
            int visibleCount = 0;
            int retryCount = 0;
            int exhaustedCount = 0;
            int exhaustedFallbackCount = 0;
            bool needsRetry = false;

            for (int i = 0; i < m_PreviewCandidates.Count; i++)
            {
                SplitCandidate candidate = m_PreviewCandidates[i];
                if (TryFindPreviewSplitNode(candidate, out _))
                {
                    visibleCount++;
                    m_NextPreviewCandidates.Add(candidate);
                    continue;
                }

                if (!TryPrepareSplitRetry(
                        candidate,
                        out SplitRetryRequest retryRequest,
                        out SplitDefinitionPlan splitPlan,
                        out SplitCandidate retryCandidate,
                        out SplitRetryPreparationFailure retryFailure))
                {
                    exhaustedCount++;
                    string fallbackReason;
                    switch (retryFailure)
                    {
                        case SplitRetryPreparationFailure.AttemptsExhausted:
                            Mod.LogDiagnostic($"[IntersectionTool] Preview split still has no generated node edge={FormatEntity(candidate.Edge)} prefab={GetPrefabName(candidate.Edge)} attempt={candidate.Attempt} distance={candidate.SplitDistance:0.##}m; no more retry room.");
                            fallbackReason = "max retry attempts reached without a generated temp split node";
                            break;
                        case SplitRetryPreparationFailure.SplitPlanUnavailable:
                            Mod.LogDiagnostic($"[IntersectionTool] Preview retry cannot be prepared edge={FormatEntity(candidate.Edge)} prefab={GetPrefabName(candidate.Edge)} {retryRequest.Detail} requestedPocket={splitPlan.TargetPocketLength:0.##}m requestedBeforeCap={retryRequest.RequestedPocketLength:0.##}m.");
                            fallbackReason = $"retry split could not be prepared; {retryRequest.Detail}";
                            break;
                        default:
                            Mod.LogDiagnostic($"[IntersectionTool] Preview retry cannot move far enough edge={FormatEntity(candidate.Edge)} prefab={GetPrefabName(candidate.Edge)} {retryRequest.Detail} previous={candidate.SplitDistance:0.##}m next={splitPlan.SplitDistance:0.##}m.");
                            fallbackReason = $"retry split could not move far enough; {retryRequest.Detail} previous={candidate.SplitDistance:0.##}m next={splitPlan.SplitDistance:0.##}m";
                            break;
                    }

                    if (TryPromoteExhaustedSplitToShortEdgeFallback(candidate, fallbackReason, out bool queuedSplitFallback))
                    {
                        exhaustedFallbackCount++;
                        needsRetry |= queuedSplitFallback;
                    }

                    continue;
                }

                retryCount++;
                needsRetry = true;
                m_NextPreviewCandidates.Add(retryCandidate);
                Mod.LogDiagnostic($"[IntersectionTool] Preview split missing edge={FormatEntity(candidate.Edge)} prefab={GetPrefabName(candidate.Edge)}; retry attempt={retryRequest.NextAttempt} {retryRequest.Detail} requestedPocket={splitPlan.TargetPocketLength:0.##}m requestedBeforeCap={retryRequest.RequestedPocketLength:0.##}m previousPocket={candidate.TargetPocketLength:0.##}m split={splitPlan.CurvePosition:0.###} target={splitPlan.TargetDistance:0.##}m distance={splitPlan.SplitDistance:0.##}m intersection={splitPlan.IntersectionDistance:0.##}m pocket={splitPlan.PocketDistance:0.##}m.");
            }

            if (needsRetry)
            {
                return RequeueSplitPreview(m_NextPreviewCandidates, inputDeps, visibleCount, retryCount, exhaustedCount);
            }

            if (m_NextPreviewCandidates.Count == 0)
            {
                applyMode = ApplyMode.Clear;
                JobHandle clearResult = DestroyToolDefinitions(inputDeps);
                ResetVisualBatch();
                if (m_PreviewNodeMergeCandidates.Count > 0)
                {
                    m_PreviewCandidates.Clear();
                    MarkShortEdgeCandidatesReady();
                    Mod.LogDiagnostic($"[IntersectionTool] Normal split validation exhausted node={FormatEntity(m_PreviewIntersection)} exhausted={exhaustedCount} promoted={exhaustedFallbackCount} shortEdges={m_PreviewEdgeCount}.");
                    return clearResult;
                }

                MarkNoSplitPreviewReady(m_PreviewIntersection);
                Mod.LogDiagnostic($"[IntersectionTool] Split preview validation complete node={FormatEntity(m_PreviewIntersection)} visible=0, retried=0, exhausted={exhaustedCount}, exhaustedFallbacks={exhaustedFallbackCount}; no visible split definitions remain.");
                return clearResult;
            }

            if (m_NextPreviewCandidates.Count != m_PreviewCandidates.Count)
            {
                return RequeueSplitPreview(m_NextPreviewCandidates, inputDeps, visibleCount, 0, exhaustedCount);
            }

            m_NextPreviewCandidates.Clear();
            m_PreviewEdgeCount = m_PreviewCandidates.Count + m_PreviewNodeMergeCandidates.Count;
            m_PreviewState.FinishValidation(true);
            Mod.LogDiagnostic($"[IntersectionTool] Split validation complete node={FormatEntity(m_PreviewIntersection)} visible={visibleCount} shortEdges={m_PreviewNodeMergeCandidates.Count} clickPending={m_PreviewState.ClickPending}.");
            return inputDeps;
        }

        private void MarkShortEdgeCandidatesReady()
        {
            NodeMergeCandidate last = m_PreviewNodeMergeCandidates[m_PreviewNodeMergeCandidates.Count - 1];
            m_PreviewIntersection = last.Node;
            m_PreviewEdge = last.ShortEdge;
            m_PreviewEdgeCount = m_PreviewNodeMergeCandidates.Count;
            m_PreviewState.FinishValidation(true);
            m_PreviewCreatedFrame = UnityEngine.Time.frameCount;
            m_NodeMergeDefinitionsReadyForApply = false;
            m_OverlaySystem.Clear();
        }

        private bool TryPrepareSplitRetry(
            SplitCandidate candidate,
            out SplitRetryRequest retryRequest,
            out SplitDefinitionPlan splitPlan,
            out SplitCandidate retryCandidate,
            out SplitRetryPreparationFailure failure)
        {
            retryRequest = default;
            splitPlan = default;
            retryCandidate = default;
            failure = SplitRetryPreparationFailure.AttemptsExhausted;
            if (!TryCreateSplitRetryRequest(
                    candidate.Attempt,
                    candidate.TargetPocketLength,
                    out retryRequest))
            {
                return false;
            }

            failure = SplitRetryPreparationFailure.SplitPlanUnavailable;
            if (!TryBuildSplitDefinitionPlan(
                    candidate.Node,
                    candidate.Edge,
                    out splitPlan,
                    retryRequest.RequestedPocketLength))
            {
                return false;
            }

            failure = SplitRetryPreparationFailure.InsufficientProgress;
            if (retryRequest.RequiresMinimumProgress &&
                !HasMinimumRetryProgress(candidate.SplitDistance, splitPlan.SplitDistance))
            {
                return false;
            }

            retryCandidate = UpdateSplitCandidate(candidate, splitPlan, retryRequest.NextAttempt);
            failure = SplitRetryPreparationFailure.None;
            return true;
        }

        private bool TryPromoteExhaustedSplitToShortEdgeFallback(
            SplitCandidate candidate,
            string reason,
            out bool queuedSplitFallback)
        {
            queuedSplitFallback = false;

            if (candidate.Edge == Entity.Null ||
                candidate.Node == Entity.Null ||
                !EntityManager.Exists(candidate.Edge))
            {
                Mod.LogDiagnostic($"[IntersectionTool] Cannot promote exhausted split to road-node merge fallback: missing candidate edge or node edge={FormatEntity(candidate.Edge)} node={FormatEntity(candidate.Node)} reason={reason}.");
                return false;
            }

            for (int i = 0; i < m_PreviewNodeMergeCandidates.Count; i++)
            {
                NodeMergeCandidate existing = m_PreviewNodeMergeCandidates[i];
                if (existing.Node == candidate.Node &&
                    existing.ShortEdge == candidate.Edge)
                {
                    Mod.LogDiagnostic($"[IntersectionTool] Exhausted split already has a road-node merge fallback candidate edge={FormatEntity(candidate.Edge)} node={FormatEntity(candidate.Node)} reason={reason}.");
                    return false;
                }
            }

            if (!m_ReplacementPrefabMatcher.TryFindPocketLaneReplacementPrefab(
                    candidate.Node,
                    candidate.Edge,
                    out ReplacementPrefabMatch prefabMatch))
            {
                Mod.LogDiagnostic($"[IntersectionTool] Cannot promote exhausted split to road-node merge fallback edge={FormatEntity(candidate.Edge)} prefab={GetPrefabName(candidate.Edge)} node={FormatEntity(candidate.Node)}: replacement prefab no longer matches. reason={reason}");
                return false;
            }

            if (!TryBuildNodeMergeCandidate(
                    candidate.Node,
                    candidate.Edge,
                    prefabMatch,
                    out NodeMergeCandidate mergeCandidate))
            {
                if (!candidate.LateHalfFallbackAttempted &&
                    TryBuildLateHalfPocketSplitDefinitionPlan(
                        candidate.Node,
                        candidate.Edge,
                        out SplitDefinitionPlan lateHalfSplitPlan))
                {
                    SplitCandidate lateHalfCandidate = CreateSplitCandidate(
                        candidate.Node,
                        candidate.Edge,
                        lateHalfSplitPlan,
                        prefabMatch);
                    m_NextPreviewCandidates.Add(lateHalfCandidate);
                    queuedSplitFallback = true;
                    Mod.LogDiagnostic($"[IntersectionTool] Promoted exhausted split preview to late half-pocket fallback edge={FormatEntity(candidate.Edge)} node={FormatEntity(candidate.Node)} farNode={FormatEntity(lateHalfSplitPlan.FarNode)} reason={reason} splitDistance={candidate.SplitDistance:0.##}m targetPocket={candidate.TargetPocketLength:0.##}m lateHalfSplit={lateHalfSplitPlan.CurvePosition:0.###} lateHalfDistance={lateHalfSplitPlan.SplitDistance:0.##}m lateHalfPocket={lateHalfSplitPlan.TargetPocketLength:0.##}m.");
                    return true;
                }

                Mod.LogDiagnostic($"[IntersectionTool] Exhausted split is not eligible for short-edge fallback edge={FormatEntity(candidate.Edge)} prefab={GetPrefabName(candidate.Edge)} node={FormatEntity(candidate.Node)} reason={reason} lateHalfAlreadyAttempted={candidate.LateHalfFallbackAttempted}.");
                return false;
            }

            m_PreviewNodeMergeCandidates.Add(mergeCandidate);
            Mod.LogDiagnostic($"[IntersectionTool] Promoted exhausted split preview to road-node merge fallback edge={FormatEntity(candidate.Edge)} node={FormatEntity(candidate.Node)} removableNode={FormatEntity(mergeCandidate.RemovableNode)} continuation={FormatEntity(mergeCandidate.ContinuationEdge)} farNode={FormatEntity(mergeCandidate.FarNode)} mode={mergeCandidate.Mode} laneRepair={mergeCandidate.LaneRepairMode} reason={reason} splitDistance={candidate.SplitDistance:0.##}m targetPocket={candidate.TargetPocketLength:0.##}m expectedMergedSplit={mergeCandidate.ExpectedSplitDistance:0.##}m expectedPocket={mergeCandidate.ExpectedPocketDistance:0.##}m.");
            return true;
        }

        private JobHandle RequeueSplitPreview(List<SplitCandidate> candidates, JobHandle inputDeps, int visibleCount, int retryCount, int exhaustedCount)
        {
            applyMode = ApplyMode.Clear;
            JobHandle result = DestroyToolDefinitions(inputDeps);
            ResetVisualBatch();

            m_PreviewCandidates.Clear();
            int queuedCount = 0;
            Entity previewNode = Entity.Null;
            Entity lastQueuedEdge = Entity.Null;

            for (int i = 0; i < candidates.Count; i++)
            {
                SplitCandidate candidate = candidates[i];
                if (!TryRebuildSplitDefinitionPlan(candidate, out SplitDefinitionPlan splitPlan))
                {
                    Mod.LogDiagnostic($"[IntersectionTool] Cannot rebuild preview split edge={FormatEntity(candidate.Edge)} prefab={GetPrefabName(candidate.Edge)} attempt={candidate.Attempt}.");
                    continue;
                }

                JobHandle createDefinitionJobHandle = ScheduleSplitDefinition(splitPlan.Request, result);

                m_PreviewCandidates.Add(UpdateSplitCandidate(candidate, splitPlan, candidate.Attempt));

                queuedCount++;
                previewNode = candidate.Node;
                lastQueuedEdge = candidate.Edge;
                result = createDefinitionJobHandle;
            }

            if (queuedCount == 0)
            {
                if (m_PreviewNodeMergeCandidates.Count > 0)
                {
                    MarkShortEdgeCandidatesReady();
                    return result;
                }

                applyMode = ApplyMode.None;
                m_OverlaySystem.Clear();
                ResetPreviewState();
                Mod.LogDiagnostic("[IntersectionTool] Preview retry had no split definitions left to queue.");
                return result;
            }

            m_PreviewIntersection = previewNode;
            m_PreviewEdge = lastQueuedEdge;
            m_PreviewEdgeCount = queuedCount + m_PreviewNodeMergeCandidates.Count;
            m_PreviewCreatedFrame = UnityEngine.Time.frameCount;
            ShowPreviewOverlay(previewNode);
            m_NodeMergeDefinitionsReadyForApply = false;
            Mod.LogDiagnostic($"[IntersectionTool] Rebuilt preview definitions for retry pass node={FormatEntity(previewNode)} splitDefinitions={queuedCount}, shortEdgeCandidates={m_PreviewNodeMergeCandidates.Count}, visible={visibleCount}, retrying={retryCount}, exhausted={exhaustedCount}.");
            return result;
        }

        private bool TryRebuildSplitDefinitionPlan(SplitCandidate candidate, out SplitDefinitionPlan splitPlan)
        {
            if (candidate.GeometryMode == SplitGeometryMode.LateHalfPocket &&
                candidate.Attempt == 0)
            {
                return TryBuildLateHalfPocketSplitDefinitionPlan(
                    candidate.Node,
                    candidate.Edge,
                    out splitPlan);
            }

            return TryBuildSplitDefinitionPlan(
                candidate.Node,
                candidate.Edge,
                out splitPlan,
                candidate.TargetPocketLength);
        }

        private SplitDefinitionRequest CapturedSplitRequest(SplitCandidate candidate)
        {
            return new SplitDefinitionRequest
            {
                Edge = candidate.Edge,
                Prefab = candidate.SourcePrefab,
                HitPosition = candidate.HitPosition,
                CurvePosition = candidate.CurvePosition,
                RandomSeed = GetDefinitionRandomSeed(candidate.Edge)
            };
        }

        private JobHandle RebuildSplitDefinitionsForApply(JobHandle inputDeps)
        {
            JobHandle result = inputDeps;

            int queuedCount = 0;
            int mergeQueuedCount = 0;
            int directReplacementQueuedCount = 0;
            Entity previewNode = Entity.Null;
            Entity lastQueuedEdge = Entity.Null;
            m_NextPreviewCandidates.Clear();

            for (int i = 0; i < m_PreviewCandidates.Count; i++)
            {
                SplitCandidate candidate = m_PreviewCandidates[i];
                if (candidate.Edge == Entity.Null ||
                    candidate.SourcePrefab == Entity.Null ||
                    !EntityManager.Exists(candidate.Edge))
                {
                    Mod.LogDiagnostic($"[IntersectionTool] Cannot rebuild clean apply split definition edge={FormatEntity(candidate.Edge)} sourcePrefab={GetPrefabNameFromPrefab(candidate.SourcePrefab)}: edge or prefab is missing.");
                    continue;
                }

                result = ScheduleSplitDefinition(CapturedSplitRequest(candidate), result);
                queuedCount++;
                m_NextPreviewCandidates.Add(candidate);
                previewNode = candidate.Node;
                lastQueuedEdge = candidate.Edge;
            }

            for (int i = 0; i < m_PreviewNodeMergeCandidates.Count; i++)
            {
                NodeMergeCandidate mergeCandidate = m_PreviewNodeMergeCandidates[i];
                if (mergeCandidate.Mode == NodeMergeMode.ShortEdgeReplacementOnly)
                {
                    if (!TryQueueShortEdgeReplacementApplyDefinition(mergeCandidate, ref result))
                    {
                        continue;
                    }

                    directReplacementQueuedCount++;
                    previewNode = mergeCandidate.Node;
                    lastQueuedEdge = mergeCandidate.ShortEdge;
                    continue;
                }

                if (!QueueNodeMergeDefinition(mergeCandidate, ref result))
                {
                    continue;
                }

                mergeQueuedCount++;
                previewNode = mergeCandidate.Node;
                lastQueuedEdge = mergeCandidate.ShortEdge;
            }

            m_PreviewCandidates.Clear();
            m_PreviewCandidates.AddRange(m_NextPreviewCandidates);
            m_NextPreviewCandidates.Clear();
            m_PreviewIntersection = previewNode;
            m_PreviewEdge = lastQueuedEdge;
            m_PreviewEdgeCount = queuedCount + mergeQueuedCount + directReplacementQueuedCount;
            m_NodeMergeDefinitionsReadyForApply = m_PreviewNodeMergeCandidates.Count == 0 || (mergeQueuedCount + directReplacementQueuedCount) > 0;
            Mod.LogDiagnostic($"[IntersectionTool] Rebuilt clean definitions for apply node={FormatEntity(previewNode)} splitDefinitions={queuedCount} roadNodeMergeDefinitions={mergeQueuedCount} directShortEdgeReplacementDefinitions={directReplacementQueuedCount}; hover preview definitions were discarded before apply.");
            return result;
        }

        private bool TryQueueShortEdgeReplacementApplyDefinition(NodeMergeCandidate candidate, ref JobHandle result)
        {
            if (candidate.ShortEdge == Entity.Null ||
                candidate.TargetPrefab == Entity.Null ||
                !EntityManager.Exists(candidate.ShortEdge))
            {
                Mod.LogDiagnostic($"[IntersectionTool] Cannot queue short-edge direct replacement apply definition shortEdge={FormatEntity(candidate.ShortEdge)} targetPrefab={GetPrefabNameFromPrefab(candidate.TargetPrefab)}: missing edge or target prefab.");
                return false;
            }

            ReplacementCandidate replacementCandidate = CreateShortEdgeReplacementCandidate(
                candidate,
                candidate.RemovableNode,
                candidate.ShortEdge,
                true);

            if (!TryBuildReplacementDefinitionRequest(replacementCandidate, out ReplacementDefinitionRequest request))
            {
                Mod.LogDiagnostic($"[IntersectionTool] Cannot queue short-edge direct replacement apply definition shortEdge={FormatEntity(candidate.ShortEdge)} targetPrefab={GetPrefabNameFromPrefab(candidate.TargetPrefab)} transitionNode={FormatEntity(candidate.RemovableNode)} continuation={FormatEntity(candidate.ContinuationEdge)}: replacement request could not be built.");
                return false;
            }

            JobHandle createDefinitionJobHandle = ScheduleReplacementDefinition(request, result);
            result = createDefinitionJobHandle;
            m_QueuedReplacementCandidates.Add(replacementCandidate);

            string snapshotDetail = candidate.TransitionReverseSnapshot != null
                ? candidate.TransitionReverseSnapshot.Detail
                : "snapshot=unavailable";
            Mod.LogDiagnostic($"[IntersectionTool] Queued short-edge direct replacement apply definition shortEdge={FormatEntity(candidate.ShortEdge)} transitionNode={FormatEntity(candidate.RemovableNode)} continuation={FormatEntity(candidate.ContinuationEdge)} farNode={FormatEntity(candidate.FarNode)} sourcePrefab={GetPrefabNameFromPrefab(candidate.SourcePrefab)} targetPrefab={GetPrefabNameFromPrefab(candidate.TargetPrefab)} orientation={(candidate.InvertTarget ? "reversed" : "direct")} flags={request.Flags} fixedIndex={request.FixedIndex} randomSeed={request.RandomSeed} laneRepair=short-edge-transition {snapshotDetail}.");
            return true;
        }

        private bool QueueNodeMergeDefinition(NodeMergeCandidate candidate, ref JobHandle result)
        {
            if (candidate.MergeRequest.Prefab == Entity.Null ||
                candidate.MergeRequest.FirstDeletion.Edge == Entity.Null ||
                candidate.MergeRequest.SecondDeletion.Edge == Entity.Null ||
                candidate.MergeRequest.StartNode == Entity.Null ||
                candidate.MergeRequest.EndNode == Entity.Null)
            {
                Mod.LogDiagnostic($"[IntersectionTool] Cannot queue road-node merge definition shortEdge={FormatEntity(candidate.ShortEdge)} removableNode={FormatEntity(candidate.RemovableNode)} continuation={FormatEntity(candidate.ContinuationEdge)}: incomplete merge request.");
                return false;
            }

            JobHandle createDefinitionJobHandle = new CreateNodeMergeDefinitionJob
            {
                Request = candidate.MergeRequest,
                ECB = m_ToolOutputBarrier.CreateCommandBuffer()
            }.Schedule(result);

            m_ToolOutputBarrier.AddJobHandleForProducer(createDefinitionJobHandle);
            result = TrackToolUpdateJobHandle(createDefinitionJobHandle);
            return true;
        }

        private void MarkNoSplitPreviewReady(Entity nodeEntity)
        {
            m_OverlaySystem.Clear();
            m_PreviewIntersection = nodeEntity;
            m_PreviewEdge = Entity.Null;
            m_PreviewEdgeCount = 0;
            m_PreviewState.FinishValidation(false);
            m_NodeMergeDefinitionsReadyForApply = false;
            ResetVisualBatch();
            m_PreviewCreatedFrame = UnityEngine.Time.frameCount;
            m_PreviewCandidates.Clear();
            m_NextPreviewCandidates.Clear();
            m_PreviewNodeMergeCandidates.Clear();
            m_QueuedReplacementCandidates.Clear();
        }

        private JobHandle AdvanceVisualPreview(JobHandle result)
        {
            try
            {
                if (!TryAdvanceReplacementPreviewBatch(ref result, out int replacementPreviewCount) ||
                    !VerifyShortEdgePreviewGeometry(ref result))
                {
                    return result;
                }

                if (ModLogger.DiagnosticLoggingEnabled)
                {
                    int expected = replacementPreviewCount * 2 + m_ShortEdgeReplacementPreviewQueuedCount;
                    Mod.LogDiagnostic($"[IntersectionTool] Hover preview settled node={FormatEntity(m_PreviewIntersection)} queuedFrame={m_NormalReplacementPreviewCompletedFrame} frame={UnityEngine.Time.frameCount} normalPlans={replacementPreviewCount} shortEdgeDefinitions={m_ShortEdgeReplacementPreviewQueuedCount} expectedDefinitions={expected} actualDefinitions={m_ReplacementPreviewDefinitionQuery.CalculateEntityCount()} tempEdges={m_TempPreviewEdgeQuery.CalculateEntityCount()}.");
                }
            }
            catch (System.Exception ex)
            {
                // Never apply a partially scheduled visual batch.
                m_HasReplacementPreviewDefinitions = true;
                Mod.LogException(ex, $"[IntersectionTool] Visual preview stopped node={FormatEntity(m_PreviewIntersection)} candidates={m_PreviewEdgeCount}. Click will rebuild clean definitions.");
                result = m_LastToolUpdateJobHandle;
            }

            m_PreviewState.FinishVisuals();
            return result;
        }

        private int PreviewBatchSettleFrames =>
            ReplacementPreviewSettleFrames + (m_ShortEdgeReplacementPreviewQueuedCount > 0 ? 1 : 0);

        private bool TryAdvanceReplacementPreviewBatch(ref JobHandle result, out int replacementPreviewCount)
        {
            replacementPreviewCount = m_NormalReplacementPreviewQueuedCount;
            int frame = UnityEngine.Time.frameCount;
            if (m_NormalReplacementPreviewCompletedFrame >= 0)
            {
                return frame - m_NormalReplacementPreviewCompletedFrame >= PreviewBatchSettleFrames;
            }

            int degraded = 0;
            if (m_PreviewCandidates.Count > 0)
            {
                if (m_NormalReplacementPreviewStartedFrame < 0)
                {
                    m_NormalReplacementPreviewStartedFrame = frame;
                    Mod.LogDiagnostic($"[IntersectionTool] Waiting for stable split preview batch={m_PreviewBatch} node={FormatEntity(m_PreviewIntersection)} candidates={m_PreviewCandidates.Count} stabilizeFrames={ReplacementPreviewStabilizeFrames} maxWaitFrames={MaxReplacementPreviewWaitFrames}.");
                }

                int elapsed = frame - m_NormalReplacementPreviewStartedFrame;
                if (elapsed < ReplacementPreviewStabilizeFrames)
                {
                    return false;
                }

                degraded = CaptureReplacementPreviewPlans();
                if (degraded > 0 && elapsed < MaxReplacementPreviewWaitFrames)
                {
                    Mod.LogDiagnostic($"[IntersectionTool] Waiting for complete preview batch={m_PreviewBatch} captured={m_NormalReplacementPreviewPlanBuffer.Count}/{m_PreviewCandidates.Count} elapsed={elapsed}.");
                    return false;
                }

                replacementPreviewCount = QueueReplacementPreviewPlans(ref result);
            }

            // Capture both kinds of replacements against one graph, before barrier playback.
            if (m_PreviewNodeMergeCandidates.Count > 0)
            {
                QueueShortEdgeReplacementPreviews(ref result);
            }

            m_NormalReplacementPreviewQueuedCount = replacementPreviewCount;
            m_NormalReplacementPreviewCompletedFrame = frame;
            Mod.LogDiagnostic($"[IntersectionTool] Submitted hover batch={m_PreviewBatch} node={FormatEntity(m_PreviewIntersection)} normal={replacementPreviewCount}/{m_PreviewCandidates.Count} degraded={degraded} shortEdges={m_PreviewNodeMergeCandidates.Count} shortDefinitions={m_ShortEdgeReplacementPreviewQueuedCount} frame={frame} settleFrames={PreviewBatchSettleFrames}.");
            return !m_HasReplacementPreviewDefinitions;
        }

        private int CaptureReplacementPreviewPlans()
        {
            m_NormalReplacementPreviewPlanBuffer.Clear();
            int degradedPlanCount = 0;
            for (int i = 0; i < m_PreviewCandidates.Count; i++)
            {
                if (TryBuildReplacementPreviewPlan(m_PreviewCandidates[i], out ReplacementPreviewPlan plan))
                {
                    m_NormalReplacementPreviewPlanBuffer.Add(plan);
                }
                else
                {
                    degradedPlanCount++;
                }
            }

            return degradedPlanCount;
        }

        private int QueueReplacementPreviewPlans(ref JobHandle result)
        {
            int queuedPlanCount = m_NormalReplacementPreviewPlanBuffer.Count;
            for (int i = 0; i < m_NormalReplacementPreviewPlanBuffer.Count; i++)
            {
                QueueReplacementPreviewPlan(m_NormalReplacementPreviewPlanBuffer[i], ref result);
            }

            m_NormalReplacementPreviewPlanBuffer.Clear();
            return queuedPlanCount;
        }

        private bool TryBuildReplacementPreviewPlan(SplitCandidate candidate, out ReplacementPreviewPlan plan)
        {
            plan = default;

            if (candidate.TargetPrefab == Entity.Null)
            {
                return false;
            }

            if (!TryFindPreviewSplitNode(candidate, out Entity splitNode) ||
                !TryFindPreviewPocketEdge(candidate, splitNode, out Entity pocketEdge, out float lengthError))
            {
                Mod.LogDiagnostic($"[IntersectionTool] Cannot preview pocket lane replacement original={FormatEntity(candidate.Edge)} target={GetPrefabNameFromPrefab(candidate.TargetPrefab)}: preview pocket edge was not found.");
                return false;
            }

            if (!TryFindPreviewOuterEdge(
                candidate,
                splitNode,
                pocketEdge,
                out Entity outerEdge,
                out float outerLengthError))
            {
                Mod.LogDiagnostic($"[IntersectionTool] Cannot preview pocket lane replacement original={FormatEntity(candidate.Edge)} target={GetPrefabNameFromPrefab(candidate.TargetPrefab)}: preview outer edge was not found.");
                return false;
            }

            ReplacementCandidate replacementCandidate = CreateReplacementCandidate(candidate, splitNode, pocketEdge);

            if (!TryBuildReplacementDefinitionRequest(replacementCandidate, out ReplacementDefinitionRequest definitionRequest))
            {
                return false;
            }

            if (!TryBuildPreviewSourceDefinitionRequest(outerEdge, candidate.SourcePrefab, out ReplacementDefinitionRequest outerDefinitionRequest))
            {
                return false;
            }

            definitionRequest.PreviewOnly = true;
            outerDefinitionRequest.PreviewOnly = true;

            plan = new ReplacementPreviewPlan
            {
                Candidate = candidate,
                SplitNode = splitNode,
                PocketEdge = pocketEdge,
                OuterEdge = outerEdge,
                PocketLengthError = lengthError,
                OuterLengthError = outerLengthError,
                PocketRequest = definitionRequest,
                OuterRequest = outerDefinitionRequest
            };

            Mod.LogDiagnostic($"[IntersectionTool] Captured pocket lane replacement preview plan original={FormatEntity(candidate.Edge)} pocket={FormatEntity(pocketEdge)} outer={FormatEntity(outerEdge)} splitNode={FormatEntity(splitNode)} splitNodePrefab=definition-driven sourcePrefab={GetPrefabNameFromPrefab(candidate.SourcePrefab)} targetPrefab={GetPrefabNameFromPrefab(candidate.TargetPrefab)} orientation={(candidate.InvertTarget ? "reversed" : "direct")} targetUpgrade={(candidate.HasTargetUpgrade ? candidate.TargetUpgrade.m_Flags.ToString() : "none")} pocketFlags={definitionRequest.Flags} outerFlags={outerDefinitionRequest.Flags} collisionValidation=vanilla-disabled pocketComposition=definition-driven outerComposition=source-definition lanes={candidate.OriginalForwardLanes}/{candidate.OriginalBackwardLanes}->{candidate.TargetForwardLanes}/{candidate.TargetBackwardLanes} pocketLengthError={lengthError:0.##}m outerLengthError={outerLengthError:0.##}m.");
            return true;
        }

        private void QueueReplacementPreviewPlan(ReplacementPreviewPlan plan, ref JobHandle result)
        {
            JobHandle definitionJobHandle = ScheduleReplacementDefinition(plan.PocketRequest, result);
            result = definitionJobHandle;

            JobHandle outerDefinitionJobHandle = ScheduleReplacementDefinition(plan.OuterRequest, definitionJobHandle);
            result = outerDefinitionJobHandle;

            m_HasReplacementPreviewDefinitions = true;

            SplitCandidate candidate = plan.Candidate;
            Mod.LogDiagnostic($"[IntersectionTool] Queued pocket lane replacement definition preview from captured plan original={FormatEntity(candidate.Edge)} pocket={FormatEntity(plan.PocketEdge)} outer={FormatEntity(plan.OuterEdge)} splitNode={FormatEntity(plan.SplitNode)} splitNodePrefab=definition-driven sourcePrefab={GetPrefabNameFromPrefab(candidate.SourcePrefab)} targetPrefab={GetPrefabNameFromPrefab(candidate.TargetPrefab)} orientation={(candidate.InvertTarget ? "reversed" : "direct")} targetUpgrade={(candidate.HasTargetUpgrade ? candidate.TargetUpgrade.m_Flags.ToString() : "none")} pocketFlags={plan.PocketRequest.Flags} outerFlags={plan.OuterRequest.Flags} collisionValidation=vanilla-disabled pocketComposition=definition-driven outerComposition=source-definition lanes={candidate.OriginalForwardLanes}/{candidate.OriginalBackwardLanes}->{candidate.TargetForwardLanes}/{candidate.TargetBackwardLanes} pocketLengthError={plan.PocketLengthError:0.##}m outerLengthError={plan.OuterLengthError:0.##}m.");
        }

    }
}
