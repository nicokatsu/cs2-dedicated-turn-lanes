using System.Collections.Generic;
using PocketTurnLanes.Options;
using PocketTurnLanes.Tool.PrefabMatching;

namespace PocketTurnLanes.Systems.Tool.IntersectionTool
{
    internal sealed class CustomRoadAssetMatchQueries
    {
        private const int MaxCustomRoadAssetDropdownOptions = 0;
        private readonly ReplacementPrefabMatcher m_ReplacementPrefabMatcher;

        internal CustomRoadAssetMatchQueries(ReplacementPrefabMatcher matcher)
        {
            m_ReplacementPrefabMatcher = matcher;
        }

        internal string GetCustomRoadAssetMatchStateJson()
        {
            return BuildCustomRoadAssetMatchStateJson("state", string.Empty, "state-read", out _);
        }

        internal (string Result, string State) SearchCustomRoadAssetSourcesJson(string query)
        {
            List<RoadAssetPrefabOption> options = new List<RoadAssetPrefabOption>();
            m_ReplacementPrefabMatcher?.GetRoadAssetSourceOptions(
                query,
                options,
                MaxCustomRoadAssetDropdownOptions);
            string state = BuildCustomRoadAssetMatchStateJson("state", string.Empty, "source-search", out int cleaned);
            Mod.LogDiagnostic($"[CustomRoadAssetMatch] Source search query=\"{query ?? string.Empty}\" options={options.Count} cleaned={cleaned} sample={CustomRoadAssetMatchJson.FormatRoadAssetOptionSample(options)}.");
            return (CustomRoadAssetMatchJson.BuildOptionList("source-search", query, options, cleaned, string.Empty), state);
        }

        internal (string Result, string State) SelectCustomRoadAssetSourceJson(string sourcePrefabName, string sourceFeatureMask)
        {
            return BuildTargetOptionsJson(sourcePrefabName, sourceFeatureMask, string.Empty, selectingSource: true);
        }

        internal (string Result, string State) SearchCustomRoadAssetTargetsJson(string sourcePrefabName, string query, string sourceFeatureMask)
        {
            return BuildTargetOptionsJson(sourcePrefabName, sourceFeatureMask, query, selectingSource: false);
        }

        private (string Result, string State) BuildTargetOptionsJson(
            string sourcePrefabName, string sourceFeatureMask, string query, bool selectingSource)
        {
            List<RoadAssetPrefabOption> targets = new List<RoadAssetPrefabOption>();
            bool success = TryGetCustomRoadAssetTargetOptions(
                sourcePrefabName, sourceFeatureMask, query, targets,
                out RoadAssetPrefabOption sourceOption, out string detail);
            string state = BuildCustomRoadAssetMatchStateJson(
                "state", string.Empty, selectingSource ? "source-select" : "target-search", out int cleaned);
            if (selectingSource)
            {
                Mod.LogDiagnostic($"[CustomRoadAssetMatch] Source select sourcePrefab={sourcePrefabName} sourceFeatures={sourceFeatureMask} success={success} source={CustomRoadAssetMatchJson.FormatRoadAssetOption(sourceOption)} targets={targets.Count} cleaned={cleaned} detail={detail} targetSample={CustomRoadAssetMatchJson.FormatRoadAssetOptionSample(targets)}.");
            }
            else
            {
                Mod.LogDiagnostic($"[CustomRoadAssetMatch] Target search sourcePrefab={sourcePrefabName} query=\"{query ?? string.Empty}\" sourceFeatures={sourceFeatureMask} success={success} source={CustomRoadAssetMatchJson.FormatRoadAssetOption(sourceOption)} targets={targets.Count} cleaned={cleaned} detail={detail} targetSample={CustomRoadAssetMatchJson.FormatRoadAssetOptionSample(targets)}.");
            }

            return (CustomRoadAssetMatchJson.BuildSourceSelection(
                sourcePrefabName, success, sourceOption, targets, cleaned, detail), state);
        }

        private bool TryGetCustomRoadAssetTargetOptions(
            string sourcePrefabName,
            string sourceFeatureMask,
            string query,
            List<RoadAssetPrefabOption> targets,
            out RoadAssetPrefabOption sourceOption,
            out string detail)
        {
            sourceOption = default;
            detail = "matcher-unavailable";
            if (!CustomRoadAssetSourceFeatureUtility.TryParse(
                    sourceFeatureMask,
                    out CustomRoadAssetSourceFeatures sourceFeatures))
            {
                detail = $"invalid-source-features {sourceFeatureMask}";
                return false;
            }

            bool success = m_ReplacementPrefabMatcher != null &&
                           m_ReplacementPrefabMatcher.TryGetCompatibleTargetOptions(
                               sourcePrefabName,
                               sourceFeatures,
                               query,
                               targets,
                               MaxCustomRoadAssetDropdownOptions,
                               out sourceOption,
                               out detail);
            if (success)
            {
                return true;
            }

            sourceOption = default;
            detail = string.IsNullOrEmpty(detail)
                ? "matcher-unavailable"
                : detail;
            return false;
        }

        internal string SetCustomRoadAssetMatchJson(
            string sourcePrefabName,
            string sourceFeatureMask,
            string targetPrefabName)
        {
            CustomRoadAssetMatchRuleStore store = Mod.CustomRoadAssetMatchRules;
            if (store == null || m_ReplacementPrefabMatcher == null)
            {
                return BuildCustomRoadAssetMatchStateJson("set", "rule-store-or-matcher-unavailable", "set", out _);
            }

            if (!CustomRoadAssetSourceFeatureUtility.TryParse(sourceFeatureMask, out CustomRoadAssetSourceFeatures sourceFeatures))
            {
                return BuildCustomRoadAssetMatchStateJson("set", $"invalid-source-features {sourceFeatureMask}", "set", out _);
            }

            if (!m_ReplacementPrefabMatcher.IsValidCustomRoadAssetMatch(
                    sourcePrefabName,
                    sourceFeatures,
                    targetPrefabName,
                    out string validationDetail))
            {
                Mod.LogEssential($"[CustomRoadAssetMatch] Set rejected sourcePrefab={sourcePrefabName} sourceFeatures={CustomRoadAssetSourceFeatureUtility.Format(sourceFeatures)} targetPrefab={targetPrefabName} validation={validationDetail}.");
                return BuildCustomRoadAssetMatchStateJson("set", $"invalid-rule {validationDetail}", "set", out _);
            }

            store.SetRule(sourcePrefabName, sourceFeatures, targetPrefabName, out string setDetail);
            return BuildCustomRoadAssetMatchStateJson("set", setDetail, "set", out _);
        }

        internal string DeleteCustomRoadAssetMatchJson(string sourcePrefabName, string sourceFeatureMask)
        {
            CustomRoadAssetMatchRuleStore store = Mod.CustomRoadAssetMatchRules;
            string detail = "rule-store-unavailable";
            CustomRoadAssetSourceFeatures sourceFeatures = CustomRoadAssetSourceFeatures.None;
            if (!CustomRoadAssetSourceFeatureUtility.TryParse(sourceFeatureMask, out sourceFeatures))
            {
                detail = $"invalid-source-features {sourceFeatureMask}";
            }
            else if (store != null)
            {
                store.DeleteRule(sourcePrefabName, sourceFeatures, out detail);
            }

            return BuildCustomRoadAssetMatchStateJson("delete", detail, "delete", out _);
        }

        private string BuildCustomRoadAssetMatchStateJson(
            string action, string message, string reason, out int cleaned)
        {
            cleaned = 0;
            CustomRoadAssetMatchRuleStore store = Mod.CustomRoadAssetMatchRules;
            var visible = m_ReplacementPrefabMatcher == null ? null :
                store?.Refresh(m_ReplacementPrefabMatcher.ValidateStoredRoadAssetMatch, reason, out cleaned);
            return CustomRoadAssetMatchJson.BuildState(m_ReplacementPrefabMatcher, visible, action, cleaned, message);
        }

    }
}
