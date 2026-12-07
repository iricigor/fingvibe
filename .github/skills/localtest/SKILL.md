---
name: localtest
description: >-
  Rebuild and launch FingVibe from the current local Windows checkout, then
  summarize what the user should manually test, how, and the expected results.
---

# Rebuild, launch, and guide local testing

Use this skill when the user invokes `/localtest` or asks to rebuild and run
the current source checkout for manual testing. This is not a release download,
installer, deployment, or automated UI regression run.

## Identify the changes and environment

- Work only in the current repository checkout/worktree. Never switch branches,
  use the main checkout instead, commit, push, or open a pull request.
- Inspect the session's task context, working-tree changes (including untracked
  files), and branch changes against the intended base. Use the workspace
  changes overview when available; otherwise inspect Git status and diffs
  against the session's known base. Do not fetch or guess a different base.
  Read the changed code and relevant existing test/manual documentation before
  writing the test checklist. Do not assume a clean worktree means no changes
  on the branch.
- Execute only on the user's local Windows desktop. A Windows host alone does
  not establish locality. On cloud, CI, Codespaces, SSH, or other remote hosts,
  provide commands for the user's local checkout instead of launching there.
  If locality is unclear, ask before executing.
- Follow `global.json` and the prerequisites in `docs\manual\contributing.md`.
  Report missing tools or SDKs; do not install them or change machine settings.

## Rebuild and launch this checkout

Invoking `/localtest` authorizes building and launching the local application.
It does not authorize stopping unrelated processes, resetting application data,
installing a release, or interacting with the user's desktop.

1. Resolve the repository root and
   `src\FingVibe.App\FingVibe.App.csproj` to absolute paths. Inspect the current
   project configuration rather than hardcoding a versioned output directory.
2. Resolve the expected executable using the same build properties below:

   ```powershell
   $targetPath = dotnet msbuild $project -nologo -getProperty:TargetPath -p:Configuration=Debug -p:Platform=x64 -p:RuntimeIdentifier=win-x64
   if ($LASTEXITCODE -ne 0) { throw 'Could not resolve the local build output.' }
   $exe = [System.IO.Path]::ChangeExtension(([string]$targetPath).Trim(), '.exe')
   ```

   Here `$project` is the absolute project path. Stop if the result is empty,
   ambiguous, or outside this checkout. Do not search other checkouts for an EXE.
3. Check whether a running process uses this exact executable path. If it does,
   ask the user to close that instance before rebuilding. Do not kill processes
   by name, stop another checkout or installed copy, or force-close an instance
   without explicit approval. If a file-lock failure occurs, report it and ask
   the user to close the locking instance.
4. From the repository root, perform a real rebuild:

   ```powershell
   dotnet build $project -t:Rebuild -c Debug -p:Platform=x64 -p:RuntimeIdentifier=win-x64
   if ($LASTEXITCODE -ne 0) { throw 'Local rebuild failed; application was not launched.' }
   ```

   Allow the build's normal dependency restore. Do not launch an old executable
   after a failed build, suppress errors, or substitute a downloaded artifact.
5. Confirm the resolved EXE exists, then launch it independently of the build
   shell so the user can keep testing after the agent finishes:

   ```powershell
   $app = Start-Process -FilePath $exe -WorkingDirectory (Split-Path -Parent $exe) -PassThru
   ```

   Use the host's supported persistent process-launch mechanism if necessary.
   Do not leave a foreground `dotnet run` command attached to the agent.
6. With a bounded wait (up to 30 seconds), refresh the returned process and
   verify it has not exited and has a nonzero main-window handle. Report early
   exit or a missing window explicitly; process creation alone is not proof
   that the UI opened. Do not click, type, scan, or change settings to verify
   startup. Leave the successfully launched application running for the user.

## Summarize what to test and how

After launch, give the user a concise, change-specific manual test guide:

- State whether the rebuild and window launch succeeded, and identify the
  exact executable path and PID. Distinguish launch verification from behavior
  that still needs manual testing.
- Prefer 3-6 concrete checks, fewer for a small change. For each, include the
  page/navigation, setup and actions, and the visible expected result.
- Prioritize the changed behavior and the nearest likely regression. Include
  relevant empty/error/cancellation/persistence cases only when the changes
  warrant them. Use the task's acceptance criteria when available.
- Do not invent app controls or claim behavior was verified merely because
  the build succeeded. Clearly mark uncertainty or missing test prerequisites.
  For changes without a manual UI surface, say so and identify the relevant
  automated check instead of inventing UI tests.
- Explain any required test data or environment. Normal local runs use the
  user's existing `%LOCALAPPDATA%\FingVibe` data; do not promise isolation.
  Warn before suggesting edits/deletions or network-heavy actions and prefer
  reversible checks. Never reset data or automatically start network tests.
- If there is no identifiable feature diff or task context, provide only a
  basic startup/navigation smoke check and say that no change-specific test
  scope was found.

If build or launch is blocked, report the exact blocker and any useful test
guide, but never describe the app as ready for testing.
