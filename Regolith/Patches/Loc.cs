using System;
using Assets.Scripts;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// Player-visible text built in code (tooltips, panel lines, status messages). The text lives in the language files, as &lt;Interface&gt; records
    /// (GameData/Language/english_ui.xml, french_ui.xml, german_ui.xml, spanish_ui.xml), under a key that starts with "Regolith". The English given at the
    /// call site is the fallback, so a missing key or a language with no file still shows the English text, exactly as before.
    /// Placeholders are string.Format ones: {0}, {1:0.#} ...
    /// </summary>
    internal static class Loc
    {
        public static string T(string key, string english, params object[] args)
        {
            string text = english;
            try
            {
                if (Localization.InterfaceExists(key)) text = Localization.GetInterface(key);
            }
            catch { /* the language data is not ready (early load): use the English */ }
            if (args == null || args.Length == 0) return text;
            try { return string.Format(text, args); }
            catch (FormatException) { return string.Format(english, args); }
        }
    }
}
