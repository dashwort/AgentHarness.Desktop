using AgentHarness.Chat.ConversationState;
using AgentHarness.Workspace.Services;
using AgentHarness.Chat.Models;

using AgentHarness.Workspace.Controllers;

namespace AgentHarness.Workspace.ViewModels;

internal sealed class RunViewModel(WorkspaceViewModel state, DraftViewModel drafts, Func<Action, bool> dispatch,
    IProjectStore projects, IChatRuntime runtime)
{
    private readonly HashSet<string> _checkpoints = [];

    private readonly HashSet<string> _finishing = [];

    private DateTimeOffset _lastCheckpoint = DateTimeOffset.UtcNow;

    internal async Task SendAsync(ChatConversation source, ChatMessage user, ChatDraftSnapshot? submitted = null)
    {
        string title = source.Title;

        if (source.Messages.Length == 0)
        {
            title = ConversationLabels.Title(user.Text, user.Files ?? []);
        }

        var reply = new ChatMessage(ChatRole.Assistant, "")
        {
            Status = "Running",
            ModelLabel = ConversationLabels.ModelName(source, state.Providers)
        };

        var updated = source with
        {
            Title = title,
            Messages = [.. source.Messages, user, reply]
        };

        await BeginAsync(source, updated, user, submitted: submitted);
    }

    internal async Task SendNextAsync(string id)
    {
        var next = state.Queue.FirstOrDefault(item => item.Id == id);

        if (next == null || state.Runs.Count > 0)
        {
            return;
        }

        var chat = state.Library.Get(id);

        if (!next.Project.HasSamePermissions(state.FindProject(chat.Workspace)))
        {
            state.Report("Permissions changed. Remove and resend the queued message.");

            return;
        }

        state.PausedQueues.Remove(id);

        state.Queue.Remove(next);

        try
        {
            await SendAsync(chat, next.Message);
        }
        catch (Exception error)
        {
            state.PausedQueues.Add(id);

            state.Queue.Insert(0, next);

            state.Refresh();

            state.Report("Queue paused · " + error.Message);
        }
    }

    internal async Task BeginAsync(ChatConversation prior, ChatConversation updated, ChatMessage objective, string? resumeId = null,
        ChatDraftSnapshot? submitted = null)
    {
        if (state.Runs.Count > 0)
        {
            throw new InvalidOperationException("Another chat is running. Stop it before starting a new run.");
        }

        var project = state.FindProject(updated.Workspace);

        if (!projects.Exists(updated.Workspace) || project == null || prior.Workspace != updated.Workspace)
        {
            throw new InvalidOperationException("Select an existing project folder before sending.");
        }

        string id = updated.Id;

        string sessionId = resumeId ?? Guid.NewGuid().ToString("N");

        updated = WithSession(updated, sessionId);

        var execution = new ChatExecution(runtime, dispatch,
            () => state.NotifyRunChanged(id), state.Providers);

        if (!state.Queue.Any(item => item.Id == id))
        {
            state.PausedQueues.Remove(id);
        }

        state.Runs[id] = execution;

        state.Library.Put(updated);

        try
        {
            await PersistStartAsync(prior, project);
        }
        catch
        {
            state.Runs.Remove(id);

            execution.Dispose();

            state.RefreshList();

            state.Refresh();

            throw;
        }

        if (submitted != null)
        {
            drafts.ClearSubmitted(submitted);
        }

        state.RefreshList();

        state.Refresh();

        var runChat = WithPermissions(prior, project);

        var completion = execution.StartAsync(runChat, objective, sessionId, resumeId != null);

        _ = FinishAsync(id, execution, completion);

        state.ScrollToEnd();
    }

    private async Task PersistStartAsync(ChatConversation prior, WorkspaceProject expected)
    {
        try
        {
            await state.Library.SaveAsync(prior.Id);
        }
        catch
        {
            state.Library.Put(prior);

            throw;
        }

        try
        {
            state.Projects = projects.Load();

            var current = state.FindProject(prior.Workspace);

            if (!expected.HasSamePermissions(current) || !projects.Exists(prior.Workspace))
            {
                throw new InvalidOperationException("Project settings changed. Review permissions before sending.");
            }
        }
        catch
        {
            var saved = state.Library.Get(prior.Id);

            state.Library.Put(saved with
            {
                Messages = prior.Messages,
                Title = prior.Title
            });

            await state.Library.SaveAsync(prior.Id);

            throw;
        }
    }

    private static ChatConversation WithPermissions(ChatConversation prior, WorkspaceProject project)
    {
        var runChat = prior with
        {
            Options = prior.Options with
            {
                Access = project.Access,
                CommandsEnabled = project.CommandsEnabled,
                ReviewFiles = project.ReviewFiles,
                EnabledTools = project.EnabledTools
            }
        };

        return runChat;
    }

    private static ChatConversation WithSession(ChatConversation chat, string sessionId)
    {
        var messages = chat.Messages.ToArray();

        messages[^1] = messages[^1] with
        {
            SessionId = sessionId
        };

        var updated = chat with
        {
            Messages = messages
        };

        return updated;
    }

    private async Task FinishAsync(string id, ChatExecution run, Task<string> completion)
    {
        bool advance = false;

        try
        {
            var status = await completion;

            _finishing.Add(id);

            var chat = state.Library.Get(id);

            var messages = chat.Messages.ToArray();

            messages[^1] = run.Snapshot(status) with
            {
                ModelLabel = ConversationLabels.ModelName(chat, state.Providers)
            };

            if (!messages[^1].RequiresWorkspaceReview)
            {
                drafts.RecoverFailure(chat, status);
            }

            state.Library.Put(chat with
            {
                Messages = messages
            });

            await state.Library.SaveAsync(id);

            bool completed = status is "Completed" or "Verified" or "Unverified";

            advance = completed && !messages[^1].RequiresWorkspaceReview;
        }
        catch (Exception error)
        {
            state.Report("Save failed · " + error.Message);
        }
        finally
        {
            EndRun(id, run, advance);
        }

        if (advance && !state.PausedQueues.Contains(id))
        {
            await SendNextAsync(id);
        }
    }

    private void EndRun(string id, ChatExecution run, bool advance)
    {
        bool pause = !advance || run.IsStopping;

        if (pause && state.Queue.Any(item => item.Id == id))
        {
            state.PausedQueues.Add(id);
        }

        state.Runs.Remove(id);

        bool checkProvider = run.ModelFailed && !run.IsStopping;

        run.Dispose();

        _finishing.Remove(id);

        state.RefreshList();

        if (state.Selected == id)
        {
            if (checkProvider)
            {
                state.RequestProviderCheck();
            }

            state.Refresh();
        }
    }

    internal void Drain()
    {
        foreach (var run in state.Runs.Values.ToArray())
        {
            run.Drain();
        }

        drafts.SaveWhenIdle();

        if (DateTimeOffset.UtcNow - _lastCheckpoint >= TimeSpan.FromSeconds(3))
        {
            _lastCheckpoint = DateTimeOffset.UtcNow;

            foreach (var pair in state.Runs.ToArray())
            {
                if (pair.Value.RunOptions != null && !_finishing.Contains(pair.Key) && _checkpoints.Add(pair.Key))
                {
                    _ = CheckpointAsync(pair.Key, pair.Value);
                }
            }
        }
    }

    private async Task CheckpointAsync(string id, ChatExecution run)
    {
        try
        {
            var chat = state.Library.Get(id);

            var messages = chat.Messages.ToArray();

            messages[^1] = run.Snapshot("Running");

            state.Library.Put(chat with
            {
                Messages = messages
            });

            await state.Library.SaveAsync(id);
        }
        catch (Exception error)
        {
            if (state.Selected == id)
            {
                state.Report("Checkpoint failed · " + error.Message);
            }
        }
        finally
        {
            _checkpoints.Remove(id);
        }
    }
}
