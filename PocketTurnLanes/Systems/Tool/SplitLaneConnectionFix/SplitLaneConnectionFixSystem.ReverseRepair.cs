using System;
using System.Linq;
using Game.Pathfind;
using PocketTurnLanes.Tool.Traffic;
using Unity.Entities;

namespace PocketTurnLanes.Systems.Tool.SplitLaneConnectionFix
{
    public partial class SplitLaneConnectionFixSystem
    {
        private bool TryWriteReverseTarget(ReverseWatch watch, ReverseLane lane, LaneMapping expected, LaneEndpoint source)
        {
            // The only replaceable buffer is the single, unchanged road target we wrote ourselves.
            if (!lane.UsesDefault)
            {
                TrafficGeneratedSnapshot saved = lane.Written.Connections[0];
                if (saved.SourceEdge != lane.Expected.SourceEdge || saved.SourceLaneIndex != lane.Expected.SourceLaneIndex ||
                    saved.TargetEdge != lane.Expected.TargetEdge || saved.TargetLaneIndex != lane.Expected.TargetLaneIndex ||
                    saved.Method != expected.Method || saved.IsUnsafe)
                {
                    Mod.LogDiagnostic($"[ReverseSplit] preserve node={FormatEntity(watch.Node)} source={source.LaneIndex} reason=unexpectedSavedTarget.");
                    return false;
                }
            }

            if (!TryCreateTrafficLoadValidationContext(watch.Node, "reverse-update", out var context, out string reason) ||
                !TrySanitizeLaneMappingForTrafficLoad(context, expected, out LaneMapping valid, out bool changed, out reason) ||
                changed)
            {
                Mod.LogEssential($"[ReverseSplit] skip invalid target node={FormatEntity(watch.Node)} source={source.LaneIndex} reason={reason}.");
                return false;
            }

            TrafficApi api = m_TrafficApi;
            object target = api.CreateGeneratedConnection(valid.SourceEdge, valid.TargetEdge,
                valid.SourceLaneIndex, valid.TargetLaneIndex, valid.TrafficLanePositionMap,
                valid.TrafficCarriagewayAndGroupIndexMap, valid.Method, valid.IsUnsafe);
            if (lane.UsesDefault)
            {
                Entity owner = CreateTrafficModifiedConnectionEntity(api, watch.Node, out object generated);
                api.AddBufferElement(generated, target);
                object entry = api.CreateModifiedLaneConnection(source.LaneIndex, source.CarriagewayAndGroup,
                    source.LanePosition, source.Edge, owner);
                object modified = api.GetOrAddModifiedLaneConnectionsBuffer(EntityManager, watch.Node);
                api.AddBufferElement(modified, entry);
                api.EnsureModifiedConnectionsTag(EntityManager, watch.Node);
                lane.Written = TrafficSnapshotHelpers.CreateSourceSnapshot(api, entry);
                lane.Written.HasGeneratedBuffer = true;
                lane.UsesDefault = false;
            }
            else
            {
                object generated = api.GetGeneratedConnectionBuffer(EntityManager, lane.Written.ModifiedConnectionEntity, false);
                api.ReplaceBufferItem(generated, 0, target);
            }

            lane.Written.Connections = new[] { TrafficSnapshotHelpers.CreateGeneratedSnapshot(api, target) };
            return true;
        }

        private void LogReverseState(ReverseWatch watch, string stage)
        {
#if DEBUG || DEDICATED_TURN_LANES_DEV
            if (!Diagnostics.ModLogger.DiagnosticLoggingEnabled)
            {
                return;
            }
            try
            {
                if (!TryGetLiveOuter(watch, out Entity outer))
                {
                    Mod.LogDiagnostic($"[ReverseSplit] stage={stage} node={FormatEntity(watch.Node)} topologyUnavailable.");
                    return;
                }

                ReadSplitConnectors(watch, outer);
                var sources = ReadReverseSources(watch);
                foreach (ReverseLane lane in watch.Lanes)
                {
                    int index = lane.Expected.SourceLaneIndex;
                    var source = sources.Find(s => s.SourceLaneIndex == index);
                    string targets = source.SourceEdge == Entity.Null ? "noSource" :
                        !source.HasGeneratedBuffer ? "noBuffer" : source.Connections.Length == 0 ? "empty" :
                        string.Join(",", source.Connections.Take(8).Select(t => $"{FormatEntity(t.TargetEdge)}:{t.TargetLaneIndex}/{t.Method}"));
                    var actual = m_ConnectorLanes.Where(c => c.SourceEdge == watch.Pocket && c.SourceLaneIndex == index &&
                        (c.PathMethods & PathMethod.Road) != 0).ToList();
                    Mod.LogDiagnostic($"[ReverseSplit] stage={stage} frame={UnityEngine.Time.frameCount} node={FormatEntity(watch.Node)} source={FormatEntity(watch.Pocket)}:{index} expected={FormatEntity(lane.Expected.TargetEdge)}:{lane.Expected.TargetLaneIndex} outer={FormatEntity(outer)} default={lane.UsesDefault} saved={targets} through={actual.Count(c => c.TargetEdge == outer)} uturn={actual.Count(c => c.TargetEdge == watch.Pocket)} actual={FormatConnectorLanes(actual)}.");
                }
            }
            catch (Exception ex)
            {
                Mod.LogException(ex, $"[ReverseSplit] diagnostic unavailable node={FormatEntity(watch.Node)} stage={stage}.");
            }
#endif
        }
    }
}
