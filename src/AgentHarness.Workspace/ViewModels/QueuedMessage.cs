using AgentHarness.Chat.Models;

namespace AgentHarness.Workspace.ViewModels;

internal sealed record QueuedMessage(string Id, ChatMessage Message, WorkspaceProject Project);
