using AgentHarness.Adapters.Models.Providers;
using AgentHarness.Chat.Models;
using AgentHarness.Chat.Presentation;
using AgentHarness.Desktop.Controls;
using AgentHarness.Desktop.Presentation;
using AgentHarness.Desktop.WorkspaceState;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml;
using Windows.Storage.Pickers;

namespace AgentHarness.Desktop.Services;

internal sealed class DesktopDialogs(MainWindow window)
{
    internal async Task<string?> ProjectFolderAsync()
    {
        string? folder = await FolderAsync();

        if (string.IsNullOrEmpty(folder))
        {
            return null;
        }

        var dialog = Create("Choose project scope", Ui.Text(folder + "\n\nA new folder keeps generated files separate. Using the selected folder gives the agent access to its contents under the project permissions.", 14), "Create separate folder");

        dialog.SecondaryButtonText = "Use selected folder";

        var choice = await dialog.ShowAsync();

        if (choice == ContentDialogResult.Primary)
        {
            string name = "AgentHarness-" + Guid.NewGuid().ToString("N")[..8];

            var project = Directory.CreateDirectory(Path.Combine(folder, name));

            return project.FullName;
        }

        string? selected = choice == ContentDialogResult.Secondary ? folder : null;

        return selected;
    }

    internal async Task<string?> FolderAsync()
    {
        var picker = new FolderPicker();

        picker.FileTypeFilter.Add("*");

        Initialize(picker);

        var folder = await picker.PickSingleFolderAsync();

        var path = folder?.Path;

        return path;
    }

    internal async Task<string[]> FilesAsync()
    {
        var picker = new FileOpenPicker();

        picker.FileTypeFilter.Add("*");

        Initialize(picker);

        var files = await picker.PickMultipleFilesAsync();

        var paths = files.Select(file => file.Path).Where(path => !string.IsNullOrEmpty(path)).ToArray();

        return paths;
    }

    internal async Task ExportAsync(ChatConversation chat)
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

    internal async Task<string?> RenameAsync(string title)
    {
        var input = new TextBox { Text = title, MaxLength = 100 };

        var dialog = Create(DesktopText.Get("RenameConversation"), input, DesktopText.Get("Save"));

        var result = await dialog.ShowAsync();

        if (result == ContentDialogResult.Primary && !string.IsNullOrWhiteSpace(input.Text))
        {
            var value = input.Text.Trim();

            return value;
        }

        return null;
    }

    internal async Task<bool> ConfirmAsync(string title, string text, string action)
    {
        var dialog = Create(title, Ui.Text(text), action);

        var result = await dialog.ShowAsync();

        bool confirmed = result == ContentDialogResult.Primary;

        return confirmed;
    }

    internal async Task<ModelSettings?> SettingsAsync(ChatModelOptions options, ProviderSettings settings, bool manage)
    {
        var form = new ModelSettings(options, settings, manage);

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
            return form;
        }

        return null;
    }

    internal async Task ErrorAsync(string message)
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
