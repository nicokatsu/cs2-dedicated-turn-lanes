using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Colossal.Json;
using Game.SceneFlow;
using PocketTurnLanes.Diagnostics;

namespace PocketTurnLanes.L10N
{
    internal static class OptionsLocalizationLoader
    {
        private const string ResourceMarker = ".L10N.lang.";
        private const string ResourceSuffix = ".json";
        private const string English = "en-US";

        public static int LoadFromAssembly(Assembly assembly)
        {
            var loaded = new HashSet<string>(StringComparer.Ordinal);
            Dictionary<string, string> fallback = null;
            var manager = GameManager.instance.localizationManager;
            foreach (string resourceName in assembly.GetManifestResourceNames()
                         .OrderByDescending(name => GetLocalizationLocaleId(name) == English))
            {
                string localeId = GetLocalizationLocaleId(resourceName);
                if (localeId == null)
                {
                    continue;
                }

                try
                {
                    using Stream stream = assembly.GetManifestResourceStream(resourceName)
                        ?? throw new InvalidDataException("Missing localization resource stream.");
                    using var reader = new StreamReader(stream);
                    var entries = JSON.Load(reader.ReadToEnd()).Make<Dictionary<string, string>>();
                    var translations = Expand(entries, Mod.ModId, Mod.ModChannel, fallback);
                    if (localeId == English)
                    {
                        fallback = translations;
                    }

                    manager.AddSource(localeId, new JsonLocalizationSource(translations));
                    loaded.Add(localeId);
#if DEBUG
                    ModLogger.LogEssential($"[L10N] Registered locale={localeId} resource={resourceName} entries={translations.Count}.");
#endif
                }
                catch (Exception ex)
                {
                    ModLogger.LogException(ex, $"[L10N] Failed to load locale={localeId} resource={resourceName}.");
                }
            }

            var missing = manager.GetSupportedLocales().Except(loaded);
            ModLogger.LogEssential($"[L10N] Registered {loaded.Count} locales channel={Mod.ModChannel} englishFallback={fallback != null} missing=[{string.Join(", ", missing)}].");
            return loaded.Count;
        }

        internal static Dictionary<string, string> Expand(
            Dictionary<string, string> entries, string modId, string channel, Dictionary<string, string> fallback)
        {
            if (entries == null || !entries.TryGetValue("ModName", out string name) || string.IsNullOrWhiteSpace(name))
            {
                throw new InvalidDataException("Missing localized ModName.");
            }

            string displayName = channel == "Stable" ? name : $"{name} {channel}";
            var translations = fallback == null
                ? new Dictionary<string, string>(StringComparer.Ordinal)
                : new Dictionary<string, string>(fallback, StringComparer.Ordinal);
            foreach (var entry in entries)
            {
                if (entry.Key != "ModName" && !string.IsNullOrWhiteSpace(entry.Value))
                {
                    translations[entry.Key.Replace("{ModId}", modId)] = entry.Value.Replace("{ModName}", displayName);
                }
            }
            return translations;
        }

        private static string GetLocalizationLocaleId(string resourceName)
        {
            int markerIndex = resourceName.IndexOf(ResourceMarker, StringComparison.Ordinal);
            if (markerIndex < 0 || !resourceName.EndsWith(ResourceSuffix, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            int start = markerIndex + ResourceMarker.Length;
            int length = resourceName.Length - start - ResourceSuffix.Length;
            return length > 0 ? resourceName.Substring(start, length) : null;
        }
    }
}
