namespace PocketTurnLanes.Systems.Tool.IntersectionTool
{
    // A click belongs to one hover. Only split validation may delay it.
    internal sealed class IntersectionPreviewState
    {
        public bool CandidatesReady { get; private set; }
        public bool VisualPending { get; private set; }
        public bool ClickPending { get; private set; }
        public bool ShouldApply => CandidatesReady && ClickPending;

        public void Reset()
        {
            CandidatesReady = false;
            VisualPending = false;
            ClickPending = false;
        }

        public void RequestApply()
        {
            ClickPending = true;
            VisualPending = false;
        }

        public void FinishValidation(bool hasCandidates)
        {
            CandidatesReady = true;
            ClickPending &= hasCandidates;
            VisualPending = hasCandidates && !ClickPending;
        }

        public void FinishVisuals()
        {
            VisualPending = false;
        }
    }
}
