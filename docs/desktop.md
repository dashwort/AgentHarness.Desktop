# AgentHarness Studio

The Windows desktop client uses WinUI 3 and the existing AgentHarness runtime. The portable release targets Windows x64.

## Use

Run `AgentHarness.Desktop.exe` after extracting the complete ZIP. Studio opens an empty chat and checks Ollama at `http://localhost:11434`. With no saved choice it selects the only available model or asks you to choose.

- Choose a workspace from the left pane. Each conversation keeps its own workspace and model settings.
- Open **Settings → Connections → Add connection**. Pick a provider or OpenAI compatible, check the address and enter an API key or environment variable if needed. Use HTTPS for remote APIs. Select **Test connection**, choose an available model, then **Save connection**. Saved names identify profiles. Use **Edit connection** to change the server or credentials.
- Open the model menu beside the message box. **Reasoning effort** applies to the next message. The menu shows supported levels for known models and Automatic for others. **Choose model** opens connection settings. **Make default for new chats** sets the choice for future chats. Confirm before sharing prior messages with another connection.
- For an unreachable server, click **Open Settings**. Check the address and authentication, then test again. Studio lists models served by the API. Install or manage models separately on your server.
- Change **Progress detail** during a reply. Compact shows the action and timer. Standard lets you expand earlier steps. Detailed opens the steps and any provider summaries as they arrive. Select the folded line above a finished reply to review it. The activity count includes model and tool events. The task plan counts successful operations separately.
- Open **Run settings** for context and token budget. Older conversations keep their transcript and may need a new connection before sending.
- Choose **Permissions → Project** to allow project edits and review each host command. The same menu can disable host commands or enable file review. **Full access** requires confirmation and allows host commands without per-command review. On Windows, install PowerShell 7 on PATH to enable `run_command`. Review the folder, shell and command, then choose **Run once** or **Deny**. Approved scripts and their child processes can change files outside the folder and access the network with your Windows permissions. Stop and timeouts attempt to end the attached process tree. Detached programs can keep running.
- Open **Model and reasoning settings → Choose model → Run settings** to set the command timeout (20 minutes by default) and total run timeout (60 minutes by default). Both take whole minutes from 1 to 1,440. The run clock includes model calls and approval time. The command clock starts after approval. Whichever expires first ends the wait, even during a quiet build.
- Each command runs in a fresh shell. Standard and Detailed progress show a short live output tail when available. Only the bounded command result enters model context. Stop can leave partial changes, so inspect the workspace before retrying.
- For scripted tests, pipe known input to the program and propagate its exit code. For an interactive program, ask the agent to open a separate terminal with PowerShell (for example, `Start-Process python -ArgumentList calc.py`). You control that terminal. A successful launcher exit alone cannot confirm the app is ready. Check the actual output for failures, including errors printed by child programs.
- Attach UTF-8 text files using the paperclip. The combined limit is 64 KiB. Selected text is saved with the conversation so later turns and retries use the original content. Selected contents are included in the model request. Remote providers receive the prompt and attachment contents.
- Press Enter to send and Shift+Enter for a new line. Ctrl+N opens a new chat and Ctrl+K focuses search. Stop cancels the active run.
- Use message actions to copy, edit, retry or branch. Editing and retrying create independent conversations. The conversation menu supports rename, Markdown export and confirmed deletion. Export removes common credential patterns and omits attachment snapshots. Review exports before sharing.
- Settings also controls the cumulative run token budget, which must cover the context window. The inspector shows the latest context estimate, provider-supplied reasoning summaries when available, runtime events and usage. Provider counts may be unavailable, and runtime estimates are labelled accordingly. When reasoning is on, Ollama models that send a separate thinking stream show it inline in Standard and Detailed. The app keeps the latest 32,000 characters in memory for this session. It excludes them from saved chats, logs and later prompts.
- Toggle the side panes from the header on smaller windows. The title bar switches between light and dark themes.

## Task checklist

Studio can answer questions and use enabled tools directly. The agent can start a checklist for several dependent operations. Creating a checklist never approves an action. To review a proposal before work begins, ask for a draft and tell the agent to wait.

To require evidence for specific commands, start a message with one or more check lines.

```text
/check dotnet build
/check dotnet test
Make the requested changes and verify the result.
```

Each check still needs the usual permissions. Studio lists outstanding checks when a run stops. A pass requires matching project inputs before and after each command and at completion. Rerun all checks after editing, including when the check itself changes files. Unreadable or unstable project inputs can leave the result **Partial**. Verification excludes repository metadata, `.vs`, `bin`, `obj` and `node_modules` directories. Read-only answers with successful inspections and no checks show **Completed**. Changes or commands without declared checks show **Unverified**.

The **Plan** checkbox shows or hides the checklist. Hiding the checklist keeps the same execution rules. A check mark means the matching tool reported success. Commands also need exit code zero. A stopped run keeps its actual step count. If the model reaches its reply limit, review progress and ask for a smaller next step. Use the command output and final answer to judge what it verified.

A checklist covers the work still to do. Creating it activates the first item. The runner advances one item at a time and keeps completed items when the agent revises the remaining work. During the final answer, the agent compares the request with the recorded results. It can read results directly during review, add one round of missing work or report what remains blocked. Final review can still run exact outstanding checks after the checklist reaches 20 steps or uses its amendment. Each Project command still needs fresh approval, including after resume.

### Interrupted work

Select the progress line on a stopped reply to review recorded actions. Studio identifies each action by its runtime operation ID. A file saved before a cancellation still appears once in the timeline if a later resume fails before another tool runs. Closing and reopening the chat keeps the save notice and the review requirement.

The reply shows a selectable session ID, checkpoint revision and any pending operation ID. If an action has an unknown result, inspect the workspace and any running processes. Studio hides **Resume** for known pending operations. It never marks them successful or sends a recovery decision automatically. For explicit recovery, inspect the same session in the runtime CLI first. Use the current revision, the matching operation ID when required and a new decision ID. Reuse a decision ID only when resending the exact same decision.

**Resume** appears only when the last message is an eligible assistant reply to a user turn. After confirmation it continues an interrupted or cancelled run or a run with missing or failed checks. It preserves the checklist, earlier evidence and cumulative budgets. All declared commands need fresh results. An unresolved refusal needs an explicit operator decision first. **Retry** starts a separate conversation and may repeat changes. When review is required, inspect the workspace before choosing **I reviewed it**. Cancelling leaves the chat and draft untouched. A failed turn requiring review never puts its original request back into the composer.

Conversation files and separate runtime session traces live under `%LOCALAPPDATA%\AgentHarness\Studio`. The portable application can be moved without moving that data. Deleting a conversation leaves its runtime traces in place. Each submitted turn has a private `runs\<id>` folder. Resume reopens it. Keep `checkpoint.json` and `history.jsonl` together in that folder. The checkpoint holds the plan and selects which history entries are committed. A trace or extra log line alone cannot establish that a pending tool completed. Private task notes are kept until closure. Project files still live in the selected workspace.

If another cooperating run is writing the same folder, a parent or a child folder, the run can stop with `WorkspaceBusy` before executing the conflicting action. Resume after the other run ends. Use separate worktrees for simultaneous edits. The lease is shared with the CLI under the same local user account. It cannot prevent changes by external programs.

## Provider settings

Studio reads `%LOCALAPPDATA%\AgentHarness\Studio\appsettings.json` on startup. Use **Open settings file** to edit it and **Reload** to apply edits. A validation error keeps the previous settings in memory. A save conflict prompts you to reload. Give each connection a unique name. Leave the model empty for discovery.

```json
{
  "defaultProvider": "Ollama",
  "providers": [
    {
      "name": "Ollama",
      "provider": "ollama",
      "endpoint": "http://localhost:11434",
      "model": ""
    },
    {
      "name": "Work",
      "provider": "openai",
      "endpoint": "https://api.openai.com/v1",
      "environmentKey": "OPENAI_API_KEY",
      "keyEndpoint": "https://api.openai.com/v1"
    }
  ]
}
```

Studio stores pasted keys in Windows Credential Manager. JSON holds an opaque credential ID or the name of an environment variable. Bind the reference to the full approved API base address using `keyEndpoint`. Enter a new key for a changed endpoint. Restart Studio after changing process environment variables. Use HTTPS or loopback HTTP.

Provider IDs include openai, anthropic, gemini, openrouter, groq, mistral, deepseek, xai, ollama, compatible. The compatible preset requires OpenAI model listing and chat completions. Streaming, tool support and reasoning depend on the selected model and service.

CLI flags override `--config` values, which override saved defaults. To list models on a server, run the following command.

```powershell
# From a sibling checkout of the AgentHarness framework
dotnet run --project ../AgentHarness/src/AgentHarness.Cli -- models list --provider ollama --endpoint http://localhost:11434
```

## Build and package

On Windows with the .NET 10 SDK, run

```powershell
dotnet build src/AgentHarness.Desktop -p:Platform=x64
dotnet run --project src/AgentHarness.Desktop -p:Platform=x64
.\scripts\publish-desktop.ps1
```

The script produces a self-contained, unpackaged ZIP and SHA-256 file under `artifacts/desktop`. Keep all extracted files together. No .NET or Windows App SDK installation is required on the target machine. The solution includes the desktop project on Windows. Non-Windows builds skip its native UI.

## Live UI smoke test

Run the following command with a loopback Ollama instance that has one installed chat model. The test creates an isolated Studio profile and workspace, sends a short prompt, cancels a longer answer and verifies a draft survives a visit to Settings. Add -CheckApprovals for a model that can issue tool calls. The optional checks request a write in the temporary workspace and verify both denial and approval.

~~~powershell
pwsh -File scripts/native-ui-smoke.ps1 -Exe <path-to-AgentHarness.Desktop.exe> -OllamaEndpoint http://127.0.0.1:11434
~~~

## Installation and updates

Download **AgentHarness-Setup.exe** from [GitHub Releases](https://github.com/dashwort/AgentHarness.Desktop/releases). This is a per-user Windows x64 install. The installer does not have a Windows publisher certificate. The portable ZIP remains available for manual deployment.

Under **Settings → Updates**, Stable is the default. Dev follows successful pushes to main, including prereleases. Switching back waits for a newer approved build. The installed app checks on launch and every four hours. Turn off automatic downloads to review before downloading. **Later** hides the notification. Use the title bar arrow to reopen it. Finish running tasks and clear queued messages before selecting **Update and restart**. Studio saves unsent drafts before starting the installer and reopens the last active chat after an update. An ordinary launch still opens the project library.

CI builds and installs the installer on a disposable Windows runner. The main-only desktop-release environment supplies UPDATE_SIGNING_KEY (base64 PKCS#8 ECDSA P-256). The public key in scripts/update-public-key.txt is embedded in Studio. Signatures cover the channel, build number, version, notes and installer SHA-256. The client verifies the signature, requires a higher build number and checks the file again before launch. Keep release access restricted. Rotating the key requires a trusted transition build or manual reinstall.

To release Stable, run **Promote Studio to Stable** on main with the numeric Dev build ID and user-facing notes. It verifies the Dev signature and hash and republishes the same installer with Stable metadata. No signing credentials are passed to PR builds.

## Release checks

1. Run `dotnet test AgentHarness.Desktop.slnx` and the desktop build above.
2. Run the publish script and compare the ZIP hash with the accompanying SHA-256 file.
3. Extract the ZIP into a fresh folder on a Windows x64 test machine without the .NET or Windows App SDK runtimes installed. Launch the executable from the extracted folder.
4. Check new chat, search, rename, export, restart and saved history. Check the light and dark themes and resize across the pane breakpoints.
5. In a disposable workspace, check a tool request with approval prompts enabled. Deny the first request and verify the file is absent. Approve the second request and inspect the file. Check Stop during a streamed reply.
6. Test the configured provider with a non-sensitive prompt. Check context, usage, events and any provider-supplied reasoning summary. Verify a failed endpoint reports an error.


## MVVM boundaries

WinUI controls render presentation state and forward user actions. Workspace view models own selection, drafts, settings, connection checks, approvals and run progress. The chat model references only Domain. StudioAdapters parses tool arguments for approval previews and handles JSON storage. A command without a preview is denied. The composition root supplies these services through constructors.

Studio 0.6.0 uses runtime packages pinned to 0.6.0. Only `agentharness-run-v4` sessions can be resumed. Use the matching previous build for older runs. The runtime owns outcomes, outstanding checks and the workspace review decision. Studio projects cumulative evidence into the timeline using bounded display labels. Raw request arguments and tool results stay in runtime storage. Live events provide progress only. If no checkpoint is available after an exception, Studio requires review.

Release tests bind each project's compiler inputs and inspect its assembly references. AHS001 rejects direct construction of runners and runtime adapters. AHS002 restricts runtime calls to the hosting adapters. AHS003 rejects local outcome decisions and review flags derived from activity text. Keep these checks and their failing examples in `tests/AgentHarness.Enforcement.Tests`. The Windows build includes the WinUI project and generated XAML types.

Keep the previous portable ZIP, matching runtime packages and a backup of the Studio data directory before changing versions. To roll back, close Studio and restore the matching application and data backup together. Preserve newer run folders separately. Never replay a pending action from a different version.

## Validation

The Windows workflow builds, tests and verifies the ZIP. Its optional interactive UI job requires a self-hosted runner labelled `interactive`. Run `scripts/native-ui-smoke.ps1` with Windows PowerShell in an interactive session. It uses a unique temporary data and workspace directory, then removes that directory after closing the app.

The clean Windows VM check remains necessary for release. Also check non-ASCII paths, a read-only application directory, normal-user launch, high contrast and 100%, 150% and 200% display scaling.

### Release verification on 2026-12-26

- The solution built with no warnings or errors. All 268 tests passed.
- The portable ZIP passed checksum and file checks. A standard user ran it on a clean Windows 11 Enterprise LTSC x64 VM without a separately installed .NET SDK or Windows App SDK. The app loaded both runtimes from its own folder.
- Native smoke tests passed at 100%, 150% and 200% scaling with per-monitor V2 DPI awareness, and with high contrast enabled. A read-only folder with spaces and Unicode also passed.
- A side-by-side 1.0.0 to 1.0.1 test retained the saved conversation and approval state. Reopening 1.0.0 also read the same data.
- A local Ollama model returned a live response with context and usage data. An unavailable endpoint reported a model error. OpenAI transport was tested with simulated responses because no API key was configured.
