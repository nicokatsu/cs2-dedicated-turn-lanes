using System;
using Colossal.Entities;
using Game;
using Game.Common;
using Game.Net;
using Game.Tools;
using PocketTurnLanes.Tool;
using PocketTurnLanes.Tool.SplitGeometry;
using Unity.Collections;
using Unity.Entities;

namespace PocketTurnLanes.Systems.Tool.IntersectionTool
{
    internal sealed class ShortEdgePreviewPlan
    {
        public int Batch;
        public Entity ShortEdge;
        public Entity Continuation;
        public Entity RemovableNode;
        public Entity Anchor;
        public ShortEdgePreviewPart Pocket;
        public ShortEdgePreviewPart Outer;
        public ShortEdgePreviewGeometry Geometry;
        public Entity AdjustedNode;
        public bool Attempted;

        public bool AcceptsNode(Entity entity, Temp temp)
        {
            return entity != Entity.Null && entity != RemovableNode && entity != Anchor &&
                   Anchor != Entity.Null && temp.m_Original == Anchor &&
                   TempEntityHelpers.IsUsableTemp(temp) && (temp.m_Flags & TempFlags.Regenerate) != 0;
        }
    }

    internal struct ShortEdgePreviewPart
    {
        public Entity Source;
        public Entity Prefab;
        public Entity Start;
        public Entity End;

        public bool Matches(CreationDefinition definition, NetCourse course)
        {
            return definition.m_Original == Source && definition.m_Prefab == Prefab &&
                   (definition.m_Flags & (CreationFlags.Permanent | CreationFlags.Delete)) == 0 &&
                   course.m_StartPosition.m_Entity == Start && course.m_EndPosition.m_Entity == End &&
                   course.m_StartPosition.m_CourseDelta == 0f && course.m_EndPosition.m_CourseDelta == 1f;
        }
    }

    // ModificationBarrier1 has played back the nodes. GenerateEdgesSystem will read
    // these same nodes and courses in Modification2, before alignment and lane generation.
    public partial class ShortEdgePreviewGeometrySystem : GameSystemBase
    {
        private IntersectionToolSystem m_Tool;
        private EntityQuery m_Courses;
        private EntityQuery m_Nodes;

        protected override void OnCreate()
        {
            base.OnCreate();
            m_Tool = World.GetOrCreateSystemManaged<IntersectionToolSystem>();
            m_Courses = GetEntityQuery(ComponentType.ReadOnly<CreationDefinition>(),
                ComponentType.ReadOnly<NetCourse>(), ComponentType.ReadOnly<Updated>());
            m_Nodes = GetEntityQuery(ComponentType.ReadOnly<Temp>(), ComponentType.ReadOnly<Node>(),
                ComponentType.ReadOnly<Updated>(), ComponentType.Exclude<Deleted>());
            RequireForUpdate(GetEntityQuery(ComponentType.ReadOnly<IntersectionToolSystem.ReplacementPreviewDefinition>(),
                ComponentType.ReadOnly<NetCourse>(), ComponentType.ReadOnly<Updated>()));
        }

        protected override void OnUpdate()
        {
            var plans = m_Tool.PendingShortEdgeGeometry;
            if (plans == null)
            {
                return;
            }

            try
            {
                using (NativeArray<Entity> courses = m_Courses.ToEntityArray(Allocator.Temp))
                using (NativeArray<Entity> nodes = m_Nodes.ToEntityArray(Allocator.Temp))
                {
                    for (int i = 0; i < plans.Count; i++)
                    {
                        ShortEdgePreviewPlan plan = plans[i];
                        if (plan.Attempted)
                        {
                            continue;
                        }

                        plan.Attempted = true;
                        string result = Adjust(plan, courses, nodes);
                        Mod.LogDiagnostic($"[IntersectionTool] Short-edge geometry batch={plan.Batch} shortEdge={plan.ShortEdge} anchor={plan.Anchor} tempNode={plan.AdjustedNode} split={plan.Geometry.Split} lengths={plan.Geometry.PocketLength:0.##}/{plan.Geometry.OuterLength:0.##}m result={result}.");
                    }
                }
            }
            catch (Exception ex)
            {
                Mod.LogException(ex, "[IntersectionTool] Short-edge preview adjustment failed. Unverified geometry will fall back to the original lengths.");
            }
        }

        private string Adjust(ShortEdgePreviewPlan plan, NativeArray<Entity> courses, NativeArray<Entity> nodes)
        {
            Entity pocket = Entity.Null;
            Entity outer = Entity.Null;
            for (int i = 0; i < courses.Length; i++)
            {
                Entity entity = courses[i];
                NetCourse course = EntityManager.GetComponentData<NetCourse>(entity);
                if (course.m_StartPosition.m_Entity != plan.Anchor && course.m_EndPosition.m_Entity != plan.Anchor)
                {
                    continue;
                }

                if (!EntityManager.TryGetComponent(entity, out IntersectionToolSystem.ReplacementPreviewDefinition tag) ||
                    tag.Batch != plan.Batch || EntityManager.HasComponent<Deleted>(entity))
                {
                    return "shared or stale course";
                }

                CreationDefinition definition = EntityManager.GetComponentData<CreationDefinition>(entity);
                if (pocket == Entity.Null && plan.Pocket.Matches(definition, course))
                {
                    pocket = entity;
                }
                else if (outer == Entity.Null && plan.Outer.Matches(definition, course))
                {
                    outer = entity;
                }
                else
                {
                    return "unexpected or duplicate course";
                }
            }

            if (pocket == Entity.Null || outer == Entity.Null ||
                !TempEntityHelpers.IsSameOrTempOriginal(EntityManager, plan.Anchor, plan.RemovableNode) ||
                !EntityManager.TryGetBuffer(plan.RemovableNode, true, out DynamicBuffer<ConnectedEdge> edges) ||
                edges.Length != 2 ||
                !((edges[0].m_Edge == plan.ShortEdge && edges[1].m_Edge == plan.Continuation) ||
                  (edges[1].m_Edge == plan.ShortEdge && edges[0].m_Edge == plan.Continuation)))
            {
                return "missing pair or changed topology";
            }

            Entity middle = Entity.Null;
            for (int i = 0; i < nodes.Length; i++)
            {
                Entity entity = nodes[i];
                Temp temp = EntityManager.GetComponentData<Temp>(entity);
                // Match the direct parent used by both CoursePos values. Resolving to the
                // live root here would also match a previous generation of the temp graph.
                if (temp.m_Original != plan.Anchor || !TempEntityHelpers.IsUsableTemp(temp))
                {
                    continue;
                }

                if (middle != Entity.Null || !plan.AcceptsNode(entity, temp) || EntityManager.HasComponent<Owner>(entity))
                {
                    return "ambiguous or ineligible temp node";
                }

                middle = entity;
            }

            if (middle == Entity.Null)
            {
                return "no matching updated temp node";
            }

            NetCourse oldPocket = EntityManager.GetComponentData<NetCourse>(pocket);
            NetCourse oldOuter = EntityManager.GetComponentData<NetCourse>(outer);
            Node oldNode = EntityManager.GetComponentData<Node>(middle);
            Node node = oldNode;
            node.m_Position = plan.Geometry.Split;
            NetCourse newPocket = IntersectionToolSystem.WithReplacementCurve(oldPocket, plan.Geometry.Pocket, plan.Geometry.PocketLength);
            NetCourse newOuter = IntersectionToolSystem.WithReplacementCurve(oldOuter, plan.Geometry.Outer, plan.Geometry.OuterLength);
            try
            {
                EntityManager.SetComponentData(pocket, newPocket);
                EntityManager.SetComponentData(outer, newOuter);
                EntityManager.SetComponentData(middle, node);
                plan.AdjustedNode = middle;
            }
            catch
            {
                EntityManager.SetComponentData(pocket, oldPocket);
                EntityManager.SetComponentData(outer, oldOuter);
                EntityManager.SetComponentData(middle, oldNode);
                throw;
            }

            return "adjusted";
        }
    }
}
