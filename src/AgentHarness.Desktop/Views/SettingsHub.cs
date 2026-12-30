using AgentHarness.Desktop.Controls;
using AgentHarness.Workspace.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AgentHarness.Desktop.Views;

internal sealed class SettingsHub(SettingsViewModel state, UpdatePanel updates, ContentDialog dialog)
{
    private readonly StackPanel _body = new() { Spacing = 12, Width = 380 };
    private readonly TextBlock _notice = Ui.Text("", 13, true);

    internal int? Index
    {
        get; private set;
    }

    internal int Page
    {
        get; private set;
    }

    internal void Show(int page)
    {
        var nav = new StackPanel { Width = 150, Spacing = 6 };

        nav.Children.Add(Ui.Text("CONNECTION", 12, true));

        Section(nav, "Connections", 0);

        Section(nav, "Models", 1);

        Section(nav, "Run settings", 2);

        nav.Children.Add(Ui.Text("APPLICATION", 12, true));

        Section(nav, "Updates", 3);

        Section(nav, "Settings file", 4);

        var layout = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 18 };

        layout.Children.Add(nav);

        layout.Children.Add(new ScrollViewer { Content = _body, Height = 402 });

        dialog.Resources["ContentDialogMaxWidth"] = 680d;

        dialog.Content = layout;

        dialog.PrimaryButtonText = "";

        dialog.CloseButtonText = "Done";

        dialog.DefaultButton = ContentDialogButton.Close;

        Navigate(page);
    }

    private void Section(StackPanel nav, string label, int page)
    {
        var button = new Button { Content = label, HorizontalAlignment = HorizontalAlignment.Stretch };

        button.Click += (_, _) => Navigate(page);

        nav.Children.Add(button);
    }

    private void Navigate(int page)
    {
        Page = page;

        _body.Children.Clear();

        _notice.Text = "";

        if (page == 3)
        {
            _body.Children.Add(updates.Settings());

            return;
        }

        if (page == 4)
        {
            Files();

            return;
        }

        string[] headings = ["Connections", "Models", "Run settings"];

        _body.Children.Add(Ui.Text(headings[page], 20));

        if (page == 0)
        {
            _body.Children.Add(Ui.Text("Add a local or remote API provider. Test it before saving.", 13, true));

            var add = new Button { Content = "Add connection", Style = (Style)Microsoft.UI.Xaml.Application.Current.Resources["AccentButtonStyle"] };

            add.Click += (_, _) => Edit(-1);

            _body.Children.Add(add);
        }

        for (int i = 0; i < state.Profiles.Length; i++)
        {
            Connection(i);
        }
    }

    private void Connection(int index)
    {
        var profile = state.Profiles[index];

        string suffix = profile.Name == state.Default.Name ? "  ·  Default" : "";

        var stack = new StackPanel { Spacing = 6 };

        stack.Children.Add(Ui.Text(profile.Name + suffix, 16));

        string provider = state.Presets.First(item => item.Provider == profile.Provider).Name;

        string detail = $"{provider}  ·  {profile.Model}\n{profile.Endpoint}";

        if (Page == 2)
        {
            detail = $"{profile.Window:N0} context  ·  {profile.TokenBudget:N0} token budget";
        }

        stack.Children.Add(Ui.Text(detail, 13, true));

        string[] actions = ["Edit connection", "Choose model", "Edit limits"];

        var edit = new Button { Content = actions[Page] };

        edit.Click += (_, _) => Edit(index);

        stack.Children.Add(edit);

        _body.Children.Add(Ui.Box(stack, Ui.Raised));
    }

    private void Edit(int index)
    {
        Index = index;

        dialog.Hide();
    }

    private void Files()
    {
        _body.Children.Add(Ui.Text("Settings file", 20));

        var open = new Button { Content = "Open settings file" };

        var reload = new Button { Content = "Reload" };

        open.Click += async (_, _) => await FileActionAsync(true);

        reload.Click += async (_, _) => await FileActionAsync(false);

        _body.Children.Add(open);

        _body.Children.Add(reload);

        _body.Children.Add(_notice);
    }

    private async Task FileActionAsync(bool open)
    {
        try
        {
            if (open)
            {
                var file = await Windows.Storage.StorageFile.GetFileFromPathAsync(state.EnsureFile());

                await Windows.System.Launcher.LaunchFileAsync(file);

                return;
            }

            state.Reload();

            _notice.Text = "Settings reloaded.";
        }
        catch (Exception error)
        {
            _notice.Text = error.Message;
        }
    }
}
