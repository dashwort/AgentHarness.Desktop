using AgentHarness.Chat.Models;

namespace AgentHarness.Workspace.Services;

internal sealed record SettingsSelection(ChatModelOptions Value, bool ChangesAccount, Action Persist);
