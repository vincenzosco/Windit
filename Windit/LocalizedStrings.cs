using Windit.Resources;

namespace Windit
{
    /// <summary>
    /// Provides access to the localized string resources.
    /// </summary>
    public class LocalizedStrings
    {
        private static AppResources _localizedResources = new AppResources();

        public AppResources LocalizedResources { get { return _localizedResources; } }
    }
}