using System;
using System.Collections.Generic;
using System.Text;
using Colossal.Json;
using PocketTurnLanes.Diagnostics;
using PocketTurnLanes.Tool.Json;

namespace PocketTurnLanes.Options
{
    internal sealed class CustomRoadAssetMatchRuleStore
    {
        private const string VersionedKeyPrefix = "v2|";

        private readonly Action<string, string> m_Save;
        private readonly Action<string> m_Log;
        private int m_LastUnavailableCount;
        private readonly Dictionary<RuleKey, string> m_Rules =
            new Dictionary<RuleKey, string>();

        internal CustomRoadAssetMatchRuleStore(string json, Action<string, string> save, Action<string> log)
        {
            m_Save = save;
            m_Log = log;
            Reload(json);
        }

        internal int Count => m_Rules.Count;

        internal bool TryGetTargetPrefabName(
            string sourcePrefabName,
            CustomRoadAssetSourceFeatures sourceFeatures,
            out string targetPrefabName)
        {
            targetPrefabName = null;
            sourcePrefabName = NormalizePrefabName(sourcePrefabName);
            if (sourcePrefabName == null)
            {
                return false;
            }

            RuleKey key = new RuleKey(
                sourcePrefabName,
                CustomRoadAssetSourceFeatureUtility.Normalize(sourceFeatures));
            return m_Rules.TryGetValue(key, out targetPrefabName) &&
                   !string.IsNullOrWhiteSpace(targetPrefabName);
        }

        internal List<CustomRoadAssetMatchRule> GetCandidateRules(
            string sourcePrefabName,
            CustomRoadAssetSourceFeatures sourceFeatures)
        {
            List<CustomRoadAssetMatchRule> rules = new List<CustomRoadAssetMatchRule>(8);
            sourcePrefabName = NormalizePrefabName(sourcePrefabName);
            if (sourcePrefabName == null)
            {
                return rules;
            }

            sourceFeatures = CustomRoadAssetSourceFeatureUtility.Normalize(sourceFeatures);
            TryAddCandidateRule(rules, sourcePrefabName, sourceFeatures);
            CustomRoadAssetSourceFeatures orientation =
                sourceFeatures & CustomRoadAssetSourceFeatures.Reverse;
            if ((sourceFeatures & CustomRoadAssetSourceFeatures.Tram) != 0)
            {
                TryAddCandidateRule(
                    rules,
                    sourcePrefabName,
                    orientation | CustomRoadAssetSourceFeatures.Tram);
            }

            if ((sourceFeatures & CustomRoadAssetSourceFeatures.PublicTransport) != 0)
            {
                TryAddCandidateRule(
                    rules,
                    sourcePrefabName,
                    orientation | CustomRoadAssetSourceFeatures.PublicTransport);
            }

            TryAddCandidateRule(rules, sourcePrefabName, orientation);
            return rules;
        }

        internal bool SetRule(
            string sourcePrefabName,
            CustomRoadAssetSourceFeatures sourceFeatures,
            string targetPrefabName,
            out string detail)
        {
            detail = string.Empty;
            sourcePrefabName = NormalizePrefabName(sourcePrefabName);
            targetPrefabName = NormalizePrefabName(targetPrefabName);
            sourceFeatures = CustomRoadAssetSourceFeatureUtility.Normalize(sourceFeatures);
            if (sourcePrefabName == null || targetPrefabName == null)
            {
                detail = "sourcePrefabName or targetPrefabName is empty";
                return false;
            }

            RuleKey key = new RuleKey(sourcePrefabName, sourceFeatures);
            bool replaced = m_Rules.ContainsKey(key);
            m_Rules[key] = targetPrefabName;
            Save($"set sourcePrefab={sourcePrefabName} sourceFeatures={CustomRoadAssetSourceFeatureUtility.Format(sourceFeatures)} targetPrefab={targetPrefabName} replaced={replaced}");
            detail = replaced ? "replaced" : "added";
            return true;
        }

        internal bool DeleteRule(
            string sourcePrefabName,
            CustomRoadAssetSourceFeatures sourceFeatures,
            out string detail)
        {
            detail = string.Empty;
            sourcePrefabName = NormalizePrefabName(sourcePrefabName);
            sourceFeatures = CustomRoadAssetSourceFeatureUtility.Normalize(sourceFeatures);
            if (sourcePrefabName == null)
            {
                detail = "sourcePrefabName is empty";
                return false;
            }

            RuleKey key = new RuleKey(sourcePrefabName, sourceFeatures);
            if (!m_Rules.TryGetValue(key, out string targetPrefabName))
            {
                detail = "not-found";
                return false;
            }

            m_Rules.Remove(key);
            Save($"delete sourcePrefab={sourcePrefabName} sourceFeatures={CustomRoadAssetSourceFeatureUtility.Format(sourceFeatures)} targetPrefab={targetPrefabName}");
            detail = "deleted";
            return true;
        }

        internal List<CustomRoadAssetMatchRule> Refresh(
            Func<CustomRoadAssetMatchRule, StoredMatchValidation> validate, string reason, out int cleaned)
        {
            // Decide availability before changing any keys. A hidden exact rule may share
            // its canonical key with a visible legacy fallback (or vice versa).
            var winners = new Dictionary<RuleKey, CanonicalRulePlan>();
            var deferred = new HashSet<RuleKey>();
            var migrations = new List<(RuleKey Original, RuleKey Canonical)>();
            var incompatible = new List<RuleKey>();
            int unavailable = 0;
            string sample = null;
            foreach (KeyValuePair<RuleKey, string> rule in m_Rules)
            {
                RuleKey key = rule.Key;
                StoredMatchValidation result = validate(
                    new CustomRoadAssetMatchRule(key.SourcePrefabName, key.SourceFeatures, rule.Value));
                RuleKey canonical = new RuleKey(key.SourcePrefabName, key.SourceFeatures | result.MandatoryFeatures);
                if (result.Status == StoredMatchStatus.Unavailable)
                {
                    deferred.Add(canonical);
                    unavailable++;
                    sample ??= $"sourcePrefab={key.SourcePrefabName} sourceFeatures={key.SourceFeatures} targetPrefab={rule.Value} validation={result.Detail}";
#if DEBUG
                    ModLogger.LogDiagnostic($"[CustomRoadAssetMatch] Deferred sourcePrefab={key.SourcePrefabName} sourceFeatures={key.SourceFeatures} targetPrefab={rule.Value} reason={reason} validation={result.Detail}.");
#endif
                    continue;
                }

                if (result.Status == StoredMatchStatus.Incompatible)
                {
                    incompatible.Add(key);
                    m_Log($"[CustomRoadAssetMatch] Removing incompatible rule sourcePrefab={key.SourcePrefabName} sourceFeatures={key.SourceFeatures} targetPrefab={rule.Value} reason={reason} validation={result.Detail}.");
                    continue;
                }

                bool migrate = !key.Equals(canonical);
                if (migrate)
                {
                    migrations.Add((key, canonical));
                }

                int preference = GetCanonicalRulePreferenceScore(key.SourceFeatures, migrate);
                if (!winners.TryGetValue(canonical, out CanonicalRulePlan current) || preference > current.PreferenceScore)
                {
                    winners[canonical] = new CanonicalRulePlan(key, rule.Value, preference);
                }
            }

            if (unavailable != m_LastUnavailableCount)
            {
                m_Log($"[CustomRoadAssetMatch] Availability changed reason={reason} deferred={unavailable} previous={m_LastUnavailableCount} sample=({sample ?? "none"}).");
                m_LastUnavailableCount = unavailable;
            }

            int before = m_Rules.Count;
            foreach (RuleKey key in incompatible)
            {
                m_Rules.Remove(key);
            }

            int migrated = 0;
            foreach (var migration in migrations)
            {
                if (deferred.Contains(migration.Canonical))
                {
                    continue;
                }

                RuleKey key = migration.Original;
                m_Log($"[CustomRoadAssetMatch] Canonicalizing sourcePrefab={key.SourcePrefabName} sourceFeatures={key.SourceFeatures} targetPrefab={m_Rules[key]} canonicalFeatures={migration.Canonical.SourceFeatures} keptTarget={winners[migration.Canonical].TargetPrefabName} reason={reason}.");
                m_Rules.Remove(key);
                migrated++;
            }

            var visible = new List<CustomRoadAssetMatchRule>(winners.Count);
            foreach (KeyValuePair<RuleKey, CanonicalRulePlan> winner in winners)
            {
                CanonicalRulePlan plan = winner.Value;
                RuleKey key = deferred.Contains(winner.Key) ? plan.OriginalKey : winner.Key;
                if (!key.Equals(plan.OriginalKey))
                {
                    m_Rules.Add(key, plan.TargetPrefabName);
                }

                visible.Add(new CustomRoadAssetMatchRule(key.SourcePrefabName, key.SourceFeatures, plan.TargetPrefabName));
            }

            cleaned = before - m_Rules.Count;
            if (migrated != 0 || cleaned != 0)
            {
                Save($"refresh reason={reason} migrated={migrated} removed={cleaned}");
            }

            return visible;
        }

        private void TryAddCandidateRule(
            List<CustomRoadAssetMatchRule> rules,
            string sourcePrefabName,
            CustomRoadAssetSourceFeatures sourceFeatures)
        {
            sourceFeatures = CustomRoadAssetSourceFeatureUtility.Normalize(sourceFeatures);
            for (int i = 0; i < rules.Count; i++)
            {
                if (rules[i].SourceFeatures == sourceFeatures)
                {
                    return;
                }
            }

            if (!TryGetTargetPrefabName(sourcePrefabName, sourceFeatures, out string targetPrefabName))
            {
                return;
            }

            rules.Add(new CustomRoadAssetMatchRule(sourcePrefabName, sourceFeatures, targetPrefabName));
        }

        private void Reload(string raw)
        {
            m_Rules.Clear();
            if (string.IsNullOrWhiteSpace(raw))
            {
                return;
            }

            try
            {
                Dictionary<string, string> loaded = JSON.Load(raw).Make<Dictionary<string, string>>();
                if (loaded == null)
                {
                    return;
                }

                foreach (KeyValuePair<string, string> rule in loaded)
                {
                    if (!TryDecodeRuleKey(rule.Key, out RuleKey key))
                    {
                        continue;
                    }

                    string target = NormalizePrefabName(rule.Value);
                    if (target == null)
                    {
                        continue;
                    }

                    m_Rules[key] = target;
                }
            }
            catch (Exception ex)
            {
                ModLogger.LogException(ex, $"[CustomRoadAssetMatch] Failed to parse stored rule JSON; resetting rules. rawLength={raw.Length}.");
                Save("reset-invalid-json");
            }
        }

        private void Save(string reason) => m_Save(SerializeRules(), $"{reason} count={m_Rules.Count}");

        private string SerializeRules()
        {
            StringBuilder builder = new StringBuilder();
            builder.Append('{');
            bool first = true;
            foreach (KeyValuePair<RuleKey, string> rule in m_Rules)
            {
                if (!first)
                {
                    builder.Append(',');
                }

                first = false;
                JsonStringBuilder.AppendString(builder, EncodeRuleKey(rule.Key));
                builder.Append(':');
                JsonStringBuilder.AppendString(builder, rule.Value);
            }

            builder.Append('}');
            return builder.ToString();
        }

        private static bool TryDecodeRuleKey(string rawKey, out RuleKey key)
        {
            key = default;
            if (string.IsNullOrWhiteSpace(rawKey))
            {
                return false;
            }

            if (!rawKey.StartsWith(VersionedKeyPrefix, StringComparison.Ordinal))
            {
                string legacySource = NormalizePrefabName(rawKey);
                if (legacySource == null)
                {
                    return false;
                }

                key = new RuleKey(legacySource, CustomRoadAssetSourceFeatures.None);
                return true;
            }

            int maskStart = VersionedKeyPrefix.Length;
            int maskEnd = rawKey.IndexOf('|', maskStart);
            if (maskEnd < 0 ||
                !int.TryParse(rawKey.Substring(maskStart, maskEnd - maskStart), out int mask))
            {
                return false;
            }

            string source = NormalizePrefabName(rawKey.Substring(maskEnd + 1));
            if (source == null)
            {
                return false;
            }

            key = new RuleKey(
                source,
                CustomRoadAssetSourceFeatureUtility.Normalize((CustomRoadAssetSourceFeatures)mask));
            return true;
        }

        private static string EncodeRuleKey(RuleKey key)
        {
            return $"{VersionedKeyPrefix}{(int)key.SourceFeatures}|{key.SourcePrefabName}";
        }

        private static string NormalizePrefabName(string prefabName)
        {
            if (string.IsNullOrWhiteSpace(prefabName))
            {
                return null;
            }

            return prefabName.Trim();
        }

        private static int GetCanonicalRulePreferenceScore(
            CustomRoadAssetSourceFeatures sourceFeatures,
            bool isChanged)
        {
            int score = isChanged ? 0 : 1000;
            if ((sourceFeatures & CustomRoadAssetSourceFeatures.Tram) != 0)
            {
                score += 4;
            }

            if ((sourceFeatures & CustomRoadAssetSourceFeatures.PublicTransport) != 0)
            {
                score += 2;
            }

            if ((sourceFeatures & CustomRoadAssetSourceFeatures.Reverse) != 0)
            {
                score += 1;
            }

            return score;
        }

        private readonly struct CanonicalRulePlan
        {
            public CanonicalRulePlan(
                RuleKey originalKey,
                string targetPrefabName,
                int preferenceScore)
            {
                OriginalKey = originalKey;
                TargetPrefabName = targetPrefabName;
                PreferenceScore = preferenceScore;
            }

            public RuleKey OriginalKey { get; }

            public string TargetPrefabName { get; }

            public int PreferenceScore { get; }
        }

        private readonly struct RuleKey : IEquatable<RuleKey>
        {
            public RuleKey(string sourcePrefabName, CustomRoadAssetSourceFeatures sourceFeatures)
            {
                SourcePrefabName = sourcePrefabName;
                SourceFeatures = CustomRoadAssetSourceFeatureUtility.Normalize(sourceFeatures);
            }

            public string SourcePrefabName { get; }

            public CustomRoadAssetSourceFeatures SourceFeatures { get; }

            public bool Equals(RuleKey other)
            {
                return string.Equals(SourcePrefabName, other.SourcePrefabName, StringComparison.Ordinal) &&
                       SourceFeatures == other.SourceFeatures;
            }

            public override bool Equals(object obj)
            {
                return obj is RuleKey other && Equals(other);
            }

            public override int GetHashCode()
            {
                unchecked
                {
                    return ((SourcePrefabName != null ? SourcePrefabName.GetHashCode() : 0) * 397) ^
                           (int)SourceFeatures;
                }
            }
        }
    }
}
