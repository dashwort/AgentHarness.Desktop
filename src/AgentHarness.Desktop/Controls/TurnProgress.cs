using AgentHarness.Chat.Models;
using AgentHarness.Chat.Presentation;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AgentHarness.Desktop.Controls;

internal sealed class TurnProgress : StackPanel
{
    private readonly Button _toggle = new();
    private readonly TextBlock _details = Ui.Text("", 13, true);
    private readonly TextBlock _status = Ui.Text("", 13, true);
    private bool _open;
    private bool _hasOutput;
    private ProgressDetail _detail = ProgressDetail.Standard;

    internal TurnProgress()
    {
        Spacing = 5;

        _toggle.Style = (Style)Microsoft.UI.Xaml.Application.Current.Resources["IconButtonStyle"];

        _toggle.Padding = new Thickness(0, 3, 6, 3);

        _toggle.Click += (_, _) =>
        {
            _open = !_open;

            Show();
        };

        Children.Add(_toggle);

        Children.Add(_status);

        Children.Add(_details);
    }

    internal void Update(ChatMessage message, ProgressDetail detail)
    {
        if (_detail != detail)
        {
            _hasOutput = false;

            _detail = detail;

            _open = detail == ProgressDetail.Detailed;
        }

        bool output = !string.IsNullOrWhiteSpace(message.CommandOutput) ||
            !string.IsNullOrWhiteSpace(message.OllamaThinking) || !string.IsNullOrWhiteSpace(message.Summary);

        if (output && !_hasOutput && detail == ProgressDetail.Standard)
        {
            _open = true;
        }

        _hasOutput = output;

        _status.Text = ChatProgress.Live(message);

        if (_detail != ProgressDetail.Compact)
        {
            _details.Text = ChatProgress.Details(message);
        }

        Show();
    }

    internal void Finish(string label, string details)
    {
        _status.Text = label;

        _details.Text = details;

        Show();
    }

    private void Show()
    {
        bool canExpand = _detail != ProgressDetail.Compact && _details.Text.Length > 0;

        _toggle.Visibility = canExpand ? Visibility.Visible : Visibility.Collapsed;

        _status.Visibility = canExpand ? Visibility.Collapsed : Visibility.Visible;

        bool visible = canExpand && _open;

        _details.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;

        string arrow = _open ? "⌄  " : "›  ";

        _toggle.Content = arrow + _status.Text;
    }
}
