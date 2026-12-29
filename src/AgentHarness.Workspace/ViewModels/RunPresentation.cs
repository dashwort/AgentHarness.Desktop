using AgentHarness.Chat.Approval;
using AgentHarness.Chat.Models;

namespace AgentHarness.Workspace.ViewModels;

internal sealed record RunPresentation(ChatMessage? Message, ChatModelOptions Options, PendingApproval? Approval,
    string Status, SendButtonViewModel Button);
