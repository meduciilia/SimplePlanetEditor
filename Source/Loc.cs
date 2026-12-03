using KSP.Localization;

namespace SimplePlanetEditor
{
    /// <summary>Short helper for texts from Localization/*.cfg (keys start with #SPE_).</summary>
    public static class Loc
    {
        public static string T(string key)
        {
            return Localizer.Format("#SPE_" + key);
        }

        public static string T(string key, params object[] args)
        {
            for (int i = 0; i < args.Length; i++)
                if (args[i] != null) args[i] = args[i].ToString();
            return Localizer.Format("#SPE_" + key, args);
        }
    }
}
