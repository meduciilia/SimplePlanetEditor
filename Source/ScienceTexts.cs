using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace SimplePlanetEditor
{
    public class ExperimentInfo
    {
        public string Id;
        public string Title;
    }

    /// <summary>One science result line: key suffix (situation + optional biome) and text.</summary>
    public class ResultLine
    {
        public string Suffix;
        public string Text;
    }

    /// <summary>Reads science experiment texts from the game's loaded configs.</summary>
    public static class ScienceTexts
    {
        private static List<ExperimentInfo> cache;

        public static List<ExperimentInfo> Experiments()
        {
            if (cache != null) return cache;
            cache = new List<ExperimentInfo>();
            foreach (ConfigNode n in GameDatabase.Instance.GetConfigNodes("EXPERIMENT_DEFINITION"))
            {
                string id = n.GetValue("id");
                if (string.IsNullOrEmpty(id)) continue;
                if (id == "asteroidSample" || id == "cometSample_short" || id == "cometSample_intermediate"
                    || id == "cometSample_long" || id == "cometSample_interstellar" || id == "infraredTelescope")
                    continue; // these do not depend on a planet
                string title = n.GetValue("title") ?? id;
                cache.Add(new ExperimentInfo { Id = id, Title = KSP.Localization.Localizer.Format(title) });
            }
            return cache;
        }

        private static bool IsSuffixForBody(string remainder)
        {
            if (remainder.Length == 0) return true;
            foreach (string sit in BodyDefinition.Situations)
                if (remainder.StartsWith(sit)) return true;
            return false;
        }

        /// <summary>
        /// All result lines of the template body for every experiment.
        /// Returns experiment id -> lines. The body name in the texts is replaced by newName.
        /// </summary>
        public static Dictionary<string, List<ResultLine>> CollectFromTemplate(string templateName, string newName, string newDisplayName)
        {
            Dictionary<string, List<ResultLine>> result = new Dictionary<string, List<ResultLine>>();
            if (string.IsNullOrEmpty(templateName)) return result;

            string shownName = string.IsNullOrEmpty(newDisplayName) ? newName : newDisplayName;
            Regex word = new Regex(@"\b" + Regex.Escape(templateName) + @"\b");

            foreach (ConfigNode n in GameDatabase.Instance.GetConfigNodes("EXPERIMENT_DEFINITION"))
            {
                string id = n.GetValue("id");
                ConfigNode results = n.GetNode("RESULTS");
                if (string.IsNullOrEmpty(id) || results == null) continue;

                List<ResultLine> lines = new List<ResultLine>();
                foreach (ConfigNode.Value v in results.values)
                {
                    if (!v.name.StartsWith(templateName)) continue;
                    string remainder = v.name.Substring(templateName.Length);
                    if (!IsSuffixForBody(remainder)) continue;
                    // stock texts are localization keys (#autoLOC_...): turn them into real text first
                    string raw = v.value.StartsWith("#") ? KSP.Localization.Localizer.Format(v.value) : v.value;
                    string text = word.Replace(raw, m => shownName);
                    lines.Add(new ResultLine { Suffix = remainder, Text = Sanitize(text) });
                }
                if (lines.Count > 0) result[id] = lines;
            }
            return result;
        }

        /// <summary>Makes a text safe to put into a .cfg file (one line, no braces, no comments).</summary>
        public static string Sanitize(string text)
        {
            if (text == null) return "";
            string s = text.Replace("\r", " ").Replace("\n", " ").Replace("\t", " ");
            s = s.Replace("{", "(").Replace("}", ")").Replace("//", "/ /");
            return s.Trim();
        }
    }
}
