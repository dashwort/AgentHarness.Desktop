using AgentHarness.Workspace.Services;
using AgentHarness.Workspace.ViewModels;
using AgentHarness.Desktop.Views;
using AgentHarness.Chat.Models;
using AgentHarness.Chat.Presentation;
using AgentHarness.Desktop.Controls;
using AgentHarness.Desktop.Presentation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml;
using Windows.Storage.Pickers;

namespace AgentHarness.Desktop.Services;

internal sealed class DesktopDialogs(MainWindow window, IConnectionSettings settings) : IWorkspaceDialogs
{
    public string Text(string key)
    {
        var text = DesktopText.Get(key);

        return text;
    }

    public async Task<string?> ProjectFolderAsync()
    {
        string? folder = await FolderAsync();

        if (string.IsNullOrEmpty(folder))
        {
            return null;
        }

        var name = new TextBox { Header = "New subfolder name", PlaceholderText = "My project", MaxLength = 100 };

        var panel = new StackPanel { Spacing = 12 };

        panel.Children.Add(Ui.Text(folder, 14));

        panel.Children.Add(Ui.Text("Open this folder with its existing files, or create an empty folder inside it.", 14));

        panel.Children.Add(name);

        var dialog = Create("New project", panel, "Create subfolder");

        dialog.IsPrimaryButtonEnabled = false;

        name.TextChanged += (_, _) => dialog.IsPrimaryButtonEnabled = ValidName(name.Text);

        dialog.SecondaryButtonText = "Open selected folder";

        var choice = await dialog.ShowAsync();

        if (choice == ContentDialogResult.Primary)
        {
            string path = Path.Combine(folder, name.Text.Trim());

            if (Path.Exists(path))
            {
                throw new IOException("This folder already exists. Open it instead.");
            }

            Directory.CreateDirectory(path);

            return path;
        }

        string? selected = choice == ContentDialogResult.Secondary ? folder : null;

        return selected;
    }

    private static bool ValidName(string value)
    {
        string name = value.Trim();

        bool valid = name.Length > 0 && !name.EndsWith('.') && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;

        return valid;
    }

    public async Task<string?> FolderAsync()
    {
        var picker = new FolderPicker();

        picker.FileTypeFilter.Add("*");

        Initialize(picker);

        var folder = await picker.PickSingleFolderAsync();

        var path = folder?.Path;

        return path;
    }

    public async Task<string[]> FilesAsync()
    {
        var picker = new FileOpenPicker();

        picker.FileTypeFilter.Add("*");

        Initialize(picker);

        var files = await picker.PickMultipleFilesAsync();

        var paths = files.Select(file => file.Path).Where(path => !string.IsNullOrEmpty(path)).ToArray();

        return paths;
    }

    public async Task ExportAsync(ChatConversation chat)
    {
        var picker = new FileSavePicker { SuggestedFileName = DesktopText.Get("ConversationFileName") };

        picker.FileTypeChoices.Add(DesktopText.Get("Markdown"), [".md"]);

        Initialize(picker);

        var file = await picker.PickSaveFileAsync();

        if (file != null)
        {
            await File.WriteAllTextAsync(file.Path, ChatExport.Render(chat));
        }
    }

    public async Task<string?> RenameAsync(string title)
    {
        var value = await RenameItemAsync(title, DesktopText.Get("RenameConversation"));

        return value;
    }

    internal async Task<string?> RenameItemAsync(string title, string heading)
    {
        var input = new TextBox { Text = title, MaxLength = 100 };

        var dialog = Create(heading, input, DesktopText.Get("Save"));

        var result = await dialog.ShowAsync();

        if (result == ContentDialogResult.Primary && !string.IsNullOrWhiteSpace(input.Text))
        {
            var value = input.Text.Trim();

            return value;
        }

        return null;
    }

    public async Task<bool> ConfirmAsync(string title, string text, string action)
    {
        var body = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true };

        var dialog = Create(title, body, action);

        var result = await dialog.ShowAsync();

        bool confirmed = result == ContentDialogResult.Primary;

        return confirmed;
    }

    public async Task<SettingsSelection?> SettingsAsync(ChatModelOptions options, bool manage)
    {
        var model = new SettingsViewModel(options, settings, manage);

        var form = new SettingsView(model);

        var scroll = new ScrollViewer
        {
            Content = form,
            MaxHeight = 500,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        };

        var title = manage ? "Settings · Providers" : "Choose a model for this chat";

        var dialog = Create(title, scroll, DesktopText.Get("Save"));

        form.BindValidation(dialog);

        var result = await dialog.ShowAsync();

        if (result == ContentDialogResult.Primary)
        {
            var choice = new SettingsSelection(model.Value, model.ChangesAccount, model.Persist);

            return choice;
        }

        return null;
    }

    public async Task ErrorAsync(string message)
    {
        var dialog = new ContentDialog
        {
            XamlRoot = window.Root.XamlRoot,
            Title = DesktopText.Get("StudioTitle"),
            Content = Ui.Text(message),
            CloseButtonText = DesktopText.Get("Close")
        };

        await dialog.ShowAsync();
    }

    private ContentDialog Create(string title, UIElement content, string action)
    {
        var dialog = new ContentDialog
        {
            XamlRoot = window.Root.XamlRoot,
            RequestedTheme = window.Root.ActualTheme,
            Title = title,
            Content = content,
            PrimaryButtonText = action,
            CloseButtonText = DesktopText.Get("Cancel"),
            DefaultButton = ContentDialogButton.Primary
        };

        return dialog;
    }

    private void Initialize(object picker)
    {
        var handle = WinRT.Interop.WindowNative.GetWindowHandle(window);

        WinRT.Interop.InitializeWithWindow.Initialize(picker, handle);
    }
}
