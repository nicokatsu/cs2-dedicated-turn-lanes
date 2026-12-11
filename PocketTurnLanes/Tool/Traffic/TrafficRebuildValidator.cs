using System.Collections.Generic;
using Unity.Entities;

namespace PocketTurnLanes.Tool.Traffic
{
    // Borrows one direction's filtered connector list for this check only.
    internal readonly struct TrafficRebuildValidator
    {
        private readonly string m_Direction;
        private readonly LaneEndpoint[] m_Sources;
        private readonly LaneEndpoint[] m_Targets;
        private readonly IReadOnlyList<ConnectorLane> m_Connectors;

        public TrafficRebuildValidator(
            string direction, LaneEndpoint[] sources, LaneEndpoint[] targets, IReadOnlyList<ConnectorLane> connectors)
        {
            m_Direction = direction;
            m_Sources = sources;
            m_Targets = targets;
            m_Connectors = connectors;
        }

        public bool TryValidate(
            LaneMapping[] mappings, int nextNodeLaneIndex,
            out int existingCount, out int missingCloneCount, out string reason)
        {
            HashSet<ConnectionKey> existingKeys = TrafficConnectionKeySets.FromConnectors(m_Connectors);
            existingCount = existingKeys.Count;
            missingCloneCount = 0;
            for (int i = 0; i < mappings.Length; i++)
            {
                LaneMapping mapping = mappings[i];
                if (existingKeys.Contains(new ConnectionKey(mapping.SourceLaneIndex, mapping.TargetLaneIndex)))
                {
                    continue;
                }

                if (!TryResolveClone(mapping, out _, out _, out _, out reason))
                {
                    return false;
                }

                missingCloneCount++;
            }

            if (nextNodeLaneIndex + missingCloneCount > ushort.MaxValue)
            {
                reason = $"{m_Direction} node lane index exhausted next={nextNodeLaneIndex} missing={missingCloneCount}";
                return false;
            }

            reason = string.Empty;
            return true;
        }

        public bool TryResolveClone(
            in LaneMapping mapping, out LaneEndpoint source, out LaneEndpoint target,
            out ConnectorLane template, out string reason)
        {
            target = default;
            template = default;
            if (!TrafficLaneEndpointHelpers.TryFind(m_Sources, mapping.SourceLaneIndex, out source) ||
                !TrafficLaneEndpointHelpers.TryFind(m_Targets, mapping.TargetLaneIndex, out target))
            {
                reason = $"{m_Direction} missing endpoint source={mapping.SourceLaneIndex} target={mapping.TargetLaneIndex}";
                return false;
            }

            if (m_Connectors.Count == 0 || !TryFindConnectorTemplate(mapping, out template))
            {
                reason = $"{m_Direction} missing clone template source={mapping.SourceLaneIndex} target={mapping.TargetLaneIndex}";
                return false;
            }

            reason = string.Empty;
            return true;
        }

        private bool TryFindConnectorTemplate(in LaneMapping mapping, out ConnectorLane template)
        {
            for (int i = 0; i < m_Connectors.Count; i++)
            {
                ConnectorLane connector = m_Connectors[i];
                if (connector.SourceLaneIndex == mapping.SourceLaneIndex)
                {
                    template = connector;
                    return true;
                }
            }

            for (int i = 0; i < m_Connectors.Count; i++)
            {
                ConnectorLane connector = m_Connectors[i];
                if (connector.TargetLaneIndex == mapping.TargetLaneIndex)
                {
                    template = connector;
                    return true;
                }
            }

            template = m_Connectors[0];
            return template.Entity != Entity.Null;
        }
    }
}
