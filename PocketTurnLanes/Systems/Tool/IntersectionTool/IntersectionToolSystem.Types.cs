using Colossal.Mathematics;
using Game.Common;
using Game.Net;
using Game.Tools;
using PocketTurnLanes.Tool.PrefabMatching;
using PocketTurnLanes.Tool.Traffic;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;

namespace PocketTurnLanes.Systems.Tool.IntersectionTool
{
    public partial class IntersectionToolSystem
    {
        private struct SplitDefinitionRequest
        {
            public Entity Edge;
            public Entity Prefab;
            public float3 HitPosition;
            public float CurvePosition;
            public int RandomSeed;
        }

        private struct SplitDefinitionPlan
        {
            public SplitDefinitionRequest Request;
            public Entity FarNode;
            public SplitGeometryMode GeometryMode;
            public float CurvePosition;
            public float SplitDistance;
            public float IntersectionDistance;
            public float PocketDistance;
            public float TargetDistance;
            public float TargetPocketLength;
        }

        private struct EdgeDeletionDefinitionRequest
        {
            public Entity Edge;
            public Entity StartNode;
            public Entity EndNode;
            public Bezier4x3 Curve;
            public float Length;
        }

        private struct NodeMergeDefinitionRequest
        {
            public Entity Prefab;
            public Entity RemovedNode;
            public Entity StartNode;
            public Entity EndNode;
            public Bezier4x3 MergedCurve;
            public float MergedLength;
            public int RandomSeed;
            public bool HasUpgraded;
            public Upgraded Upgraded;
            public EdgeDeletionDefinitionRequest FirstDeletion;
            public EdgeDeletionDefinitionRequest SecondDeletion;
        }

        private struct ShortEdgeFallbackContext
        {
            public Entity RemovableNode;
            public Entity ContinuationEdge;
            public Edge ContinuationEdgeData;
            public Curve ContinuationCurve;
            public Entity FarNode;
            public Entity ContinuationPrefab;
            public int ConnectedEdgeCount;
        }

        private struct EdgeLookupSelection
        {
            public Entity Edge;
            public Entity Node;
            public float Score;
            public float LengthError;
            public float NodeDistance;
            public float Length;

            public static EdgeLookupSelection Create()
            {
                return new EdgeLookupSelection
                {
                    Edge = Entity.Null,
                    Node = Entity.Null,
                    Score = float.MaxValue,
                    LengthError = float.MaxValue,
                    NodeDistance = float.MaxValue,
                    Length = 0f
                };
            }

            public void Record(Entity edge, float score, float lengthError)
            {
                Record(edge, Entity.Null, score, lengthError, 0f, 0f);
            }

            public void Record(
                Entity edge,
                Entity node,
                float score,
                float lengthError,
                float nodeDistance,
                float length)
            {
                if (score >= Score)
                {
                    return;
                }

                Edge = edge;
                Node = node;
                Score = score;
                LengthError = lengthError;
                NodeDistance = nodeDistance;
                Length = length;
            }
        }

        private enum SplitLaneConnectionRepairMode
        {
            Standard,
            BalancedOppositeTarget,
            ShortEdgeTransition
        }

        private enum SplitGeometryMode
        {
            Standard,
            LateHalfPocket
        }

        private enum NodeMergeMode
        {
            SourcePrefabContinuation,
            SourcePrefabContinuationHalfPocket,
            BalancedOppositeTarget,
            ShortEdgeReplacementOnly
        }

        private struct SplitCandidate
        {
            public Entity Node;
            public Entity FarNode;
            public Entity Edge;
            public Entity SourcePrefab;
            public Entity TargetPrefab;
            public SplitLaneConnectionRepairMode LaneRepairMode;
            public SplitGeometryMode GeometryMode;
            public bool LateHalfFallbackAttempted;
            public bool SourcePrefabMergeHalfFallbackEligible;
            public bool InvertTarget;
            public bool HasTargetUpgrade;
            public Upgraded TargetUpgrade;
            public float CurvePosition;
            public float3 HitPosition;
            public float TargetDistance;
            public float TargetPocketLength;
            public float SplitDistance;
            public float IntersectionDistance;
            public float PocketDistance;
            public int OriginalForwardLanes;
            public int OriginalBackwardLanes;
            public int TargetForwardLanes;
            public int TargetBackwardLanes;
            public PocketCarLaneRequirement CarRequirement;
            public int Attempt;
            public FarIntersectionTrafficSnapshot FarIntersectionSnapshot;
        }

        private struct NodeMergeCandidate
        {
            public NodeMergeMode Mode;
            public Entity Node;
            public Entity ShortEdge;
            public Entity RemovableNode;
            public Entity ContinuationEdge;
            public Entity FarNode;
            public Entity SourcePrefab;
            public Entity TargetPrefab;
            public SplitLaneConnectionRepairMode LaneRepairMode;
            public bool InvertTarget;
            public bool PostMergeInvertTarget;
            public bool HasTargetUpgrade;
            public Upgraded TargetUpgrade;
            public float ShortEdgeLength;
            public float ContinuationEdgeLength;
            public float MergedLength;
            public float ExpectedSplitPosition;
            public float ExpectedSplitDistance;
            public float ExpectedIntersectionDistance;
            public float ExpectedFarIntersectionDistance;
            public float ExpectedUsableLength;
            public float ExpectedPocketDistance;
            public float ExpectedTargetDistance;
            public float ExpectedTargetPocketLength;
            public float3 ExpectedHitPosition;
            public int OriginalForwardLanes;
            public int OriginalBackwardLanes;
            public int TargetForwardLanes;
            public int TargetBackwardLanes;
            public PocketCarLaneRequirement CarRequirement;
            public NodeMergeDefinitionRequest MergeRequest;
            public TransitionConnectionSnapshot TransitionReverseSnapshot;
            public FarIntersectionTrafficSnapshot FarIntersectionSnapshot;
        }

        private struct ReplacementDefinitionRequest
        {
            public Entity OriginalEdge;
            public Entity Prefab;
            public Entity StartNode;
            public Entity EndNode;
            public Bezier4x3 Curve;
            public float Length;
            public CreationFlags Flags;
            public int FixedIndex;
            public int RandomSeed;
            public bool PreviewOnly;
            public bool HasUpgraded;
            public Upgraded Upgraded;
        }

        private struct ReplacementPreviewPlan
        {
            public SplitCandidate Candidate;
            public Entity SplitNode;
            public Entity PocketEdge;
            public Entity OuterEdge;
            public float PocketLengthError;
            public float OuterLengthError;
            public ReplacementDefinitionRequest PocketRequest;
            public ReplacementDefinitionRequest OuterRequest;
        }

        private struct ReplacementPreviewDefinition : IComponentData
        {
        }

        private struct ReplacementCandidate
        {
            public Entity Node;
            public Entity FarNode;
            public Entity SplitNode;
            public Entity OriginalEdge;
            public Entity PocketEdge;
            public Entity SourcePrefab;
            public Entity TargetPrefab;
            public SplitLaneConnectionRepairMode LaneRepairMode;
            public bool InvertTarget;
            public bool HasTargetUpgrade;
            public Upgraded TargetUpgrade;
            public float3 HitPosition;
            public int OriginalForwardLanes;
            public int OriginalBackwardLanes;
            public int TargetForwardLanes;
            public int TargetBackwardLanes;
            public PocketCarLaneRequirement CarRequirement;
            public Entity TransitionOuterEdge;
            public TransitionConnectionSnapshot TransitionReverseSnapshot;
            public FarIntersectionTrafficSnapshot FarIntersectionSnapshot;
        }

        private struct CreateNodeMergeDefinitionJob : IJob
        {
            [ReadOnly]
            public NodeMergeDefinitionRequest Request;

            public EntityCommandBuffer ECB;

            public void Execute()
            {
                if (Request.Prefab == Entity.Null ||
                    Request.StartNode == Entity.Null ||
                    Request.EndNode == Entity.Null ||
                    Request.FirstDeletion.Edge == Entity.Null ||
                    Request.SecondDeletion.Edge == Entity.Null)
                {
                    return;
                }

                Entity definitionEntity = ECB.CreateEntity();
                ECB.AddComponent(definitionEntity, new CreationDefinition
                {
                    m_Original = Entity.Null,
                    m_Prefab = Request.Prefab,
                    m_Flags = CreationFlags.Construction | CreationFlags.Upgrade,
                    m_RandomSeed = Request.RandomSeed
                });
                if (Request.HasUpgraded)
                {
                    ECB.AddComponent(definitionEntity, Request.Upgraded);
                }

                ECB.AddComponent<Updated>(definitionEntity);
                ECB.AddComponent(definitionEntity, new NetCourse
                {
                    m_Curve = Request.MergedCurve,
                    m_Length = Request.MergedLength,
                    m_FixedIndex = -1,
                    m_Elevation = default,
                    m_StartPosition = new CoursePos
                    {
                        m_Entity = Request.StartNode,
                        m_Position = Request.MergedCurve.a,
                        m_Rotation = NetUtils.GetNodeRotation(MathUtils.StartTangent(Request.MergedCurve)),
                        m_CourseDelta = 0f,
                        m_Elevation = default,
                        m_Flags = CoursePosFlags.IsFirst,
                        m_ParentMesh = -1,
                        m_SplitPosition = 0f
                    },
                    m_EndPosition = new CoursePos
                    {
                        m_Entity = Request.EndNode,
                        m_Position = Request.MergedCurve.d,
                        m_Rotation = NetUtils.GetNodeRotation(MathUtils.EndTangent(Request.MergedCurve)),
                        m_CourseDelta = 1f,
                        m_Elevation = default,
                        m_Flags = CoursePosFlags.IsLast,
                        m_ParentMesh = -1,
                        m_SplitPosition = 0f
                    }
                });

                AddDeleteDefinition(Request.FirstDeletion);
                AddDeleteDefinition(Request.SecondDeletion);
            }

            private void AddDeleteDefinition(EdgeDeletionDefinitionRequest deletion)
            {
                if (deletion.Edge == Entity.Null ||
                    deletion.StartNode == Entity.Null ||
                    deletion.EndNode == Entity.Null)
                {
                    return;
                }

                Entity definitionEntity = ECB.CreateEntity();
                ECB.AddComponent(definitionEntity, new CreationDefinition
                {
                    m_Original = deletion.Edge,
                    m_Flags = CreationFlags.Delete | CreationFlags.Hidden
                });
                ECB.AddComponent<Updated>(definitionEntity);
                ECB.AddComponent(definitionEntity, new NetCourse
                {
                    m_Curve = deletion.Curve,
                    m_Length = deletion.Length,
                    m_FixedIndex = -1,
                    m_Elevation = default,
                    m_StartPosition = new CoursePos
                    {
                        m_Entity = deletion.StartNode,
                        m_Position = deletion.Curve.a,
                        m_Rotation = NetUtils.GetNodeRotation(MathUtils.StartTangent(deletion.Curve)),
                        m_CourseDelta = 0f,
                        m_Elevation = default,
                        m_Flags = default,
                        m_ParentMesh = -1,
                        m_SplitPosition = 0f
                    },
                    m_EndPosition = new CoursePos
                    {
                        m_Entity = deletion.EndNode,
                        m_Position = deletion.Curve.d,
                        m_Rotation = NetUtils.GetNodeRotation(MathUtils.EndTangent(deletion.Curve)),
                        m_CourseDelta = 1f,
                        m_Elevation = default,
                        m_Flags = default,
                        m_ParentMesh = -1,
                        m_SplitPosition = 0f
                    }
                });
            }
        }

        private struct CreateSplitDefinitionJob : IJob
        {
            [ReadOnly]
            public SplitDefinitionRequest Request;

            public EntityCommandBuffer ECB;

            public void Execute()
            {
                if (Request.Prefab == Entity.Null)
                {
                    return;
                }

                Entity definitionEntity = ECB.CreateEntity();
                ECB.AddComponent(definitionEntity, new CreationDefinition
                {
                    m_Original = Entity.Null,
                    m_Prefab = Request.Prefab,
                    m_Flags = CreationFlags.Construction,
                    m_RandomSeed = Request.RandomSeed
                });
                ECB.AddComponent<Updated>(definitionEntity);
                ECB.AddComponent(definitionEntity, new NetCourse
                {
                    m_Curve = new Bezier4x3(Request.HitPosition, Request.HitPosition, Request.HitPosition, Request.HitPosition),
                    m_Length = 0f,
                    m_FixedIndex = -1,
                    m_Elevation = default,
                    m_StartPosition = new CoursePos
                    {
                        m_Entity = Request.Edge,
                        m_Position = Request.HitPosition,
                        m_Rotation = default,
                        m_CourseDelta = 0f,
                        m_Elevation = default,
                        m_Flags = CoursePosFlags.IsFirst | CoursePosFlags.IsLast | CoursePosFlags.IsRight | CoursePosFlags.IsLeft,
                        m_ParentMesh = -1,
                        m_SplitPosition = Request.CurvePosition
                    },
                    m_EndPosition = new CoursePos
                    {
                        m_Entity = Request.Edge,
                        m_Position = Request.HitPosition,
                        m_Rotation = default,
                        m_CourseDelta = 1f,
                        m_Elevation = default,
                        m_Flags = CoursePosFlags.IsFirst | CoursePosFlags.IsLast | CoursePosFlags.IsRight | CoursePosFlags.IsLeft,
                        m_ParentMesh = -1,
                        m_SplitPosition = Request.CurvePosition
                    }
                });
            }
        }

        private struct CreateReplacementDefinitionJob : IJob
        {
            [ReadOnly]
            public ReplacementDefinitionRequest Request;

            public EntityCommandBuffer ECB;

            public void Execute()
            {
                if (Request.Prefab == Entity.Null ||
                    Request.OriginalEdge == Entity.Null ||
                    Request.StartNode == Entity.Null ||
                    Request.EndNode == Entity.Null)
                {
                    return;
                }

                Entity definitionEntity = ECB.CreateEntity();
                ECB.AddComponent(definitionEntity, new CreationDefinition
                {
                    m_Original = Request.OriginalEdge,
                    m_Prefab = Request.Prefab,
                    m_Flags = Request.Flags,
                    m_RandomSeed = Request.RandomSeed
                });
                if (Request.PreviewOnly)
                {
                    ECB.AddComponent<ReplacementPreviewDefinition>(definitionEntity);
                }

                if (Request.HasUpgraded)
                {
                    ECB.AddComponent(definitionEntity, Request.Upgraded);
                }

                ECB.AddComponent<Updated>(definitionEntity);
                ECB.AddComponent(definitionEntity, new NetCourse
                {
                    m_Curve = Request.Curve,
                    m_Length = Request.Length,
                    m_FixedIndex = Request.FixedIndex,
                    m_Elevation = default,
                    m_StartPosition = new CoursePos
                    {
                        m_Entity = Request.StartNode,
                        m_Position = Request.Curve.a,
                        m_Rotation = NetUtils.GetNodeRotation(MathUtils.StartTangent(Request.Curve)),
                        m_CourseDelta = 0f,
                        m_Elevation = default,
                        m_Flags = CoursePosFlags.IsFirst,
                        m_ParentMesh = -1,
                        m_SplitPosition = 0f
                    },
                    m_EndPosition = new CoursePos
                    {
                        m_Entity = Request.EndNode,
                        m_Position = Request.Curve.d,
                        m_Rotation = NetUtils.GetNodeRotation(MathUtils.EndTangent(Request.Curve)),
                        m_CourseDelta = 1f,
                        m_Elevation = default,
                        m_Flags = CoursePosFlags.IsLast,
                        m_ParentMesh = -1,
                        m_SplitPosition = 0f
                    }
                });
            }
        }
    }
}
