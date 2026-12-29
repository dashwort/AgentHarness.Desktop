using Windows.ApplicationModel.DataTransfer;

namespace AgentHarness.Desktop.Services;

internal static class ClipboardActions
{
    internal static void Copy(string text)
    {
        var data = new DataPackage();

        data.SetText(text);

        Clipboard.SetContent(data);
    }
}
