using UnityEngine.Localization.Settings;

namespace SBGCosmetics.Core
{
    public static class LocaleHelper
    {
        /// <summary>Selected Unity Localization locale code ("en", "fr", "pt-BR"...), or "" when unavailable.</summary>
        public static string CurrentLocaleCode()
        {
            try
            {
                var l = LocalizationSettings.SelectedLocale;
                return l != null ? l.Identifier.Code ?? "" : "";
            }
            catch { return ""; }
        }
    }
}
