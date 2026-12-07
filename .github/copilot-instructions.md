# Workflow command reminders

When a plain-language request matches one of these workflows and the user has not
invoked its slash command, briefly mention the matching command:

- `/backlog` to open or focus the read-only FingVibe backlog canvas, grouped by
  parent issue, with linked PR states, status and label badges, refresh, and
  per-group search/filtering. This is a repository extension command, not a
  skill or a way to edit backlog items.
- `/localtest` for rebuilding and launching the current checkout for manual
  testing, with guidance on what to test and the expected results.
- `/ticket-pr` for establishing a task ticket and draft pull request, then
  starting implementation.

When the user asks about repository skills, present these three first, before
other skills, distinguishing the `/backlog` canvas command from the two skills.
Check their current availability and clearly identify any that are unavailable.

Mention only the relevant command(s), once per task, without requiring the user
to repeat their request. A reminder does not itself invoke a command or skill
or authorize additional actions; preserve invocation rules and approval gates.

# Issue titles

For task issues, use the task emoji followed by a space and a descriptive
title, for example `🛠️ Simplify task titles`. Do not include `Task:` in task
titles; the `type:task` label identifies the issue type. Keep the existing
title conventions for Epics, bugs, and feature requests.

# Issue organization

Every repository issue must either be an Epic labeled `type:epic` or be a
direct native GitHub sub-issue of an issue labeled `type:epic`. This applies
to tasks, bugs, and feature requests, including issues created during intake.
A title or body link alone does not establish Epic membership.

When creating or updating a non-Epic issue, identify the appropriate Epic,
attach the issue using GitHub's native sub-issue relationship, and include it
in the Epic's child checklist. Verify the native parent, its `type:epic` label,
and the checklist entry on GitHub before claiming issue intake is complete.
Preserve valid existing parentage and unrelated labels, scope, state, and
ownership; do not move issues between Epics without human approval.

If the appropriate Epic is unclear, ask the user before choosing or creating
one. If attachment or verification fails, report the blocker explicitly rather
than treating a body link as success. Do not bulk-migrate existing issues
without an explicit request.

Epic grouping does not authorize implementation or grant readiness, priority,
assignment, or ownership. Follow the existing approval and lifecycle contract
in `docs/development-backlog.md` and the selected agent's workflow.

# Pull request regression manifests

For implementation PRs, commit `.github/pr-regression-manifests/<issue>.json`
and reference it with the exact marker from the pull request template. Use only
IDs from `.github/pr-regression/selectors.json`; never place commands in a
manifest or PR body. CI derives changed-path category and minimum selectors, so
authors may add focused coverage but cannot remove required coverage. Preserve
the existing full PR/native checks and `ui-ux-review`; deterministic selection
does not authorize the Phase 2 comparison cutover tracked separately.
