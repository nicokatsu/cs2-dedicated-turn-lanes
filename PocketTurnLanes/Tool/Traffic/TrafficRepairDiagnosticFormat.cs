using System.Collections.Generic;
using System.Linq;

namespace PocketTurnLanes.Tool.Traffic
{
    internal static class TrafficRepairDiagnosticFormat
    {
        public static string FormatMappings(IReadOnlyList<LaneMapping> mappings)
        {
            if (mappings == null || mappings.Count == 0)
            {
                return "<none>";
            }

            return string.Join(",", mappings.Select(FormatMapping));
        }

        public static string FormatSnapshot(TransitionConnectionSnapshot snapshot)
        {
            if (snapshot == null)
            {
                return "<none>";
            }

            int count = snapshot.Mappings?.Length ?? 0;
            return $"{snapshot.Source}/{count} node={DiagnosticFormat.Entity(snapshot.Node)} source={DiagnosticFormat.Entity(snapshot.SourceEdge)} target={DiagnosticFormat.Entity(snapshot.TargetEdge)} detail=({snapshot.Detail})";
        }

        public static string FormatFarSnapshot(FarIntersectionTrafficSnapshot snapshot)
        {
            if (snapshot == null)
            {
                return "<none>";
            }

            int sourceCount = snapshot.Entries?.Length ?? 0;
            int connectionCount = TrafficSnapshotHelpers.CountConnections(snapshot.Entries);

            return $"{snapshot.Source}/{sourceCount} sources/{connectionCount} connections node={DiagnosticFormat.Entity(snapshot.Node)} continuation={DiagnosticFormat.Entity(snapshot.ContinuationEdge)} detail=({snapshot.Detail})";
        }

        public static string FormatSnapshotMappings(IReadOnlyList<TransitionConnectionSnapshotMapping> mappings)
        {
            if (mappings == null || mappings.Count == 0)
            {
                return "<none>";
            }

            return string.Join(",", mappings.Select(mapping => $"{mapping.SourceLaneIndex}->{mapping.TargetLaneIndex}[{mapping.Method}] unsafe={mapping.IsUnsafe} srcLat={mapping.SourceLateral:0.##} tgtLat={mapping.TargetLateral:0.##}"));
        }

        public static string FormatMapping(LaneMapping mapping)
        {
            return $"{DiagnosticFormat.Entity(mapping.SourceEdge)}:{mapping.SourceLaneIndex}->{DiagnosticFormat.Entity(mapping.TargetEdge)}:{mapping.TargetLaneIndex}[{mapping.Method}]{(mapping.IsBranch ? "*" : string.Empty)}{(mapping.HasPreservedPathMethods ? "#preserve" : string.Empty)}{(mapping.IsUnsafe ? "!unsafe" : string.Empty)}";
        }

        public static string FormatConnectorLanes(IReadOnlyList<ConnectorLane> connectors)
        {
            if (connectors == null || connectors.Count == 0)
            {
                return "<none>";
            }

            return string.Join(",", connectors.Select(connector => $"{DiagnosticFormat.Entity(connector.SourceEdge)}:{connector.SourceLaneIndex}->{DiagnosticFormat.Entity(connector.TargetEdge)}:{connector.TargetLaneIndex}[{connector.PathMethods}] flags=[{connector.LaneFlags}] trackTypes=[{connector.TrackTypes}] trackData={connector.HasTrackLaneData} netTrack={connector.HasNetTrackLane}/{DiagnosticFormat.Entity(connector.Entity)}"));
        }

        public static string FormatStringList(IReadOnlyList<string> values)
        {
            if (values == null || values.Count == 0)
            {
                return "<none>";
            }

            return string.Join(" || ", values);
        }

        public static string FormatSourceLaneKeys(IEnumerable<SourceLaneKey> sourceLaneKeys)
        {
            if (sourceLaneKeys == null)
            {
                return "<none>";
            }

            string[] formatted = sourceLaneKeys
                .OrderBy(key => key.Edge.Index)
                .ThenBy(key => key.LaneIndex)
                .Select(key => $"{DiagnosticFormat.Entity(key.Edge)}:{key.LaneIndex}")
                .ToArray();
            return formatted.Length == 0 ? "<none>" : string.Join(",", formatted);
        }

        public static string FormatConnectionSet(IEnumerable<ConnectionKey> set)
        {
            return string.Join(",", set.OrderBy(item => item.SourceLaneIndex).ThenBy(item => item.TargetLaneIndex).Select(item => $"{item.SourceLaneIndex}->{item.TargetLaneIndex}"));
        }

        public static string FormatCenterSourceMovementSummaries(
            IReadOnlyDictionary<int, CenterLaneMovementSummary> summaries)
        {
            if (summaries == null || summaries.Count == 0)
            {
                return "<none>";
            }

            List<CenterLaneMovementSummary> ordered = new List<CenterLaneMovementSummary>(summaries.Values);
            ordered.Sort((a, b) => a.SourceEndpoint.Lateral.CompareTo(b.SourceEndpoint.Lateral));
            List<string> values = new List<string>(ordered.Count);
            for (int i = 0; i < ordered.Count; i++)
            {
                CenterLaneMovementSummary summary = ordered[i];
                values.Add($"{summary.SourceEndpoint.LaneIndex}@{summary.SourceEndpoint.Lateral:0.##}:small={summary.SmallTurn.Count},straight={summary.Straight.Count},big={summary.BigTurn.Count},uturn={summary.Uturn.Count},other={summary.Other.Count}");
            }

            return string.Join("|", values);
        }

        public static string FormatCenterSourceRun(IReadOnlyList<CenterLaneMovementSummary> sourceRun)
        {
            if (sourceRun == null || sourceRun.Count == 0)
            {
                return "<none>";
            }

            string[] lanes = new string[sourceRun.Count];
            for (int i = 0; i < sourceRun.Count; i++)
            {
                CenterLaneMovementSummary summary = sourceRun[i];
                lanes[i] = $"{summary.SourceEndpoint.LaneIndex}@{i}:small={summary.SmallTurn.Count},straight={summary.Straight.Count},big={summary.BigTurn.Count},other={summary.Other.Count}";
            }

            return string.Join("|", lanes);
        }

        public static string FormatCenterStraightRewrites(IReadOnlyList<CenterStraightRewrite> straightRewrites)
        {
            if (straightRewrites == null || straightRewrites.Count == 0)
            {
                return "<none>";
            }

            string[] rewrites = new string[straightRewrites.Count];
            for (int i = 0; i < straightRewrites.Count; i++)
            {
                CenterStraightRewrite rewrite = straightRewrites[i];
                rewrites[i] = $"{rewrite.SourceLane.SourceEndpoint.LaneIndex}->{DiagnosticFormat.Entity(rewrite.TargetEndpoint.Edge)}:{rewrite.TargetEndpoint.LaneIndex}/templateSource={rewrite.StraightTemplate.SourceEndpoint.LaneIndex}";
            }

            return string.Join(",", rewrites);
        }

        public static string FormatCenterTurnDiagnostics(
            IReadOnlyList<LaneEndpoint> targets,
            IReadOnlyList<int> leftCounts,
            IReadOnlyList<int> rightCounts,
            IReadOnlyList<int> straightCounts,
            IReadOnlyList<CenterTurnCandidate> candidates)
        {
            string targetSummary = TrafficCenterTurnTargetSelector.FormatTargetTurnCounts(
                targets,
                leftCounts,
                rightCounts,
                straightCounts);
            string candidateSummary = candidates == null || candidates.Count == 0
                ? "none"
                : string.Join(",", candidates.Select(candidate => $"{candidate.SourceLaneIndex}->{candidate.TargetLaneIndex}/{candidate.Turn}/{DiagnosticFormat.Entity(candidate.TargetEdge)}/{candidate.Flags}/{DiagnosticFormat.Entity(candidate.LaneEntity)}"));
            return $"targets=[{targetSummary}] connectors=[{candidateSummary}]";
        }
    }
}
