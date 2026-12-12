using System.Collections.Generic;

namespace PocketTurnLanes.Tool.PrefabMatching
{
    internal struct RoadAssetPrefabOption
    {
        public string PrefabName;
        public string DisplayName;
        public List<string> DisplayNameKeys;
        public string Icon;
        public string Summary;
        public int ForwardRoadLanes;
        public int BackwardRoadLanes;
        public int TotalRoadLanes;
        public bool IsDlc;
        public string ContentDetail;
        public bool HasTram;
        public bool HasPublicTransport;
        public bool CanHaveTram;
        public bool CanHavePublicTransport;
        public bool HasAsymmetricRoadLanes;
        public bool HasReverseSourceSide;
        public bool HasForwardTargetCandidates;
        public bool HasReverseTargetCandidates;
    }
}
