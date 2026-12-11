using Colossal.UI.Binding;
using Game.UI;
using PocketTurnLanes.Systems.Tool.IntersectionTool;

namespace PocketTurnLanes.Systems.UI
{
    public partial class PocketTurnLaneUISystem : UISystemBase
    {
        private const string BindingGroup = Mod.BindingGroup;

        private IntersectionToolSystem m_IntersectionToolSystem;
        private ValueBinding<bool> m_ToolEnabledBinding;
        private ValueBinding<string> m_CustomRoadAssetMatchStateBinding;

        protected override void OnCreate()
        {
            base.OnCreate();

            m_IntersectionToolSystem = World.GetOrCreateSystemManaged<IntersectionToolSystem>();
            m_IntersectionToolSystem.ToolEnabledChanged += UpdateToolEnabledBinding;

            AddBinding(m_ToolEnabledBinding = new ValueBinding<bool>(BindingGroup, "ToolEnabled", false));
            // Road Builder may register city-specific prefabs after UI creation. Refresh on activation.
            AddBinding(m_CustomRoadAssetMatchStateBinding = new ValueBinding<string>(BindingGroup, "CustomRoadAssetMatchState", "{}"));
            AddBinding(new TriggerBinding(BindingGroup, "ToggleTool", ToggleTool));
            AddBinding(new CallBinding<string, string>(BindingGroup, "SearchCustomRoadAssetSources", SearchCustomRoadAssetSources, new StringReader()));
            AddBinding(new CallBinding<string, string, string>(BindingGroup, "SelectCustomRoadAssetSource", SelectCustomRoadAssetSource, new StringReader(), new StringReader()));
            AddBinding(new CallBinding<string, string, string, string>(BindingGroup, "SearchCustomRoadAssetTargets", SearchCustomRoadAssetTargets, new StringReader(), new StringReader(), new StringReader()));
            AddBinding(new CallBinding<string, string, string, string>(BindingGroup, "SetCustomRoadAssetMatch", SetCustomRoadAssetMatch, new StringReader(), new StringReader(), new StringReader()));
            AddBinding(new CallBinding<string, string, string>(BindingGroup, "DeleteCustomRoadAssetMatch", DeleteCustomRoadAssetMatch, new StringReader(), new StringReader()));
        }

        protected override void OnDestroy()
        {
            if (m_IntersectionToolSystem != null)
            {
                m_IntersectionToolSystem.ToolEnabledChanged -= UpdateToolEnabledBinding;
            }

            base.OnDestroy();
        }

        protected override void OnUpdate()
        {
            SyncToolEnabledBinding();
        }

        private void ToggleTool()
        {
            m_IntersectionToolSystem.RequestToggleTool();
        }

        private CustomRoadAssetMatchQueries Matches => m_IntersectionToolSystem.CustomRoadAssetMatches;

        private string SearchCustomRoadAssetSources(string query) =>
            RefreshAfterQuery(Matches.SearchCustomRoadAssetSourcesJson(query));

        private string SelectCustomRoadAssetSource(string sourcePrefabName, string sourceFeatureMask) =>
            RefreshAfterQuery(Matches.SelectCustomRoadAssetSourceJson(sourcePrefabName, sourceFeatureMask));

        private string SearchCustomRoadAssetTargets(string sourcePrefabName, string query, string sourceFeatureMask) =>
            RefreshAfterQuery(Matches.SearchCustomRoadAssetTargetsJson(sourcePrefabName, query, sourceFeatureMask));

        private string RefreshAfterQuery((string Result, string State) query)
        {
            UpdateCustomRoadAssetMatchStateBinding(query.State);
            return query.Result;
        }

        private string SetCustomRoadAssetMatch(string sourcePrefabName, string targetPrefabName, string sourceFeatureMask) =>
            UpdateCustomRoadAssetMatchStateBinding(
                Matches.SetCustomRoadAssetMatchJson(sourcePrefabName, sourceFeatureMask, targetPrefabName));

        private string DeleteCustomRoadAssetMatch(string sourcePrefabName, string sourceFeatureMask) =>
            UpdateCustomRoadAssetMatchStateBinding(Matches.DeleteCustomRoadAssetMatchJson(sourcePrefabName, sourceFeatureMask));

        private void SyncToolEnabledBinding()
        {
            if (m_IntersectionToolSystem == null)
            {
                return;
            }

            UpdateToolEnabledBinding(m_IntersectionToolSystem.IsToolEnabled);
        }

        private void UpdateToolEnabledBinding(bool enabled)
        {
            if (m_ToolEnabledBinding == null ||
                m_ToolEnabledBinding.value == enabled)
            {
                return;
            }

            m_ToolEnabledBinding.Update(enabled);
            if (enabled)
            {
                UpdateCustomRoadAssetMatchStateBinding(Matches.GetCustomRoadAssetMatchStateJson());
            }
        }

        private string UpdateCustomRoadAssetMatchStateBinding(string stateJson)
        {
            if (m_CustomRoadAssetMatchStateBinding != null &&
                m_CustomRoadAssetMatchStateBinding.value != stateJson)
            {
                m_CustomRoadAssetMatchStateBinding.Update(stateJson);
            }

            return stateJson;
        }
    }
}
