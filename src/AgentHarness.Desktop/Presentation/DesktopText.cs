using System.Globalization;
using System.Resources;

namespace AgentHarness.Desktop.Presentation;

internal static class DesktopText
{
    private static readonly ResourceManager Resources = new("AgentHarness.Desktop.Strings.UiStrings", typeof(DesktopText).Assembly);

    internal static string Get(string key)
    {
        string value = Resources.GetString(key, CultureInfo.CurrentUICulture) ?? key;

        return value;
    }
}
