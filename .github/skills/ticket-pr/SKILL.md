---
name: ticket-pr
description: >-
  Reuse or create a task ticket under the specified or suitable Epic, reuse or
  open its draft pull request, and begin the requested implementation.
---

# Establish the ticket and draft PR, then work

Use this skill when the user invokes `/ticket-pr` for the current task. Optional
arguments may identify the task, an existing ticket, or its Epic. This skill
describes future execution; adding or editing this skill does not itself request
issue creation, PR creation, or implementation of another task.

## Establish scope and authority

- Read the current user request and session context, repository instructions,
  `docs\development-backlog.md`, and any selected agent's workflow.
  If there is no identifiable task, ask what work the ticket and PR should cover.
- Invocation requests intake, draft PR publication, and implementation of that
  task, not arbitrary backlog selection, scope expansion, merging, release,
  auto-merge activation, or promotion of the draft to ready.
- Preserve applicable approval, dependency, ownership, and lifecycle gates.
  Record the user's actual authorization and its bounded scope; never fabricate
  approval, mark `status:ready` yourself, or treat Epic placement as authorization.
  Ask for missing human decisions when the applicable workflow requires them.
- Inspect the current worktree, branch, intended base, dirty files, and linked
  issue/PR before writing. Preserve unrelated work. Do not change branches,
  overwrite another worker's work, or take over an existing claim. If the task
  conflicts with an existing owner or the session's branch/PR scope, stop and
  ask rather than repurposing it.

## Reuse or create the ticket

1. Prefer the ticket explicitly supplied by the user or already linked to this
   task/session. Read it and confirm its scope. Otherwise search GitHub for
   existing matching issues, including closed ones, before creating anything.
   Search failure is not proof of absence. Reuse an unambiguous matching ticket;
   ask if several match or a closed ticket would require reopening/follow-up.
   Do not reopen, duplicate, or modify unrelated issues automatically.
2. Read this repository's current issue templates. If a new ticket is needed,
   use the fitting template, preserving headings, comments, and sections.
   For a task, use the task emoji followed by a descriptive title, without
   `Task:`, and apply `type:task`. Keep bug/feature/Epic title conventions.
   Capture the requested goal, bounded scope, acceptance criteria, dependencies,
   validation, and actual decisions; distinguish proposals from approvals.
3. Verify an existing native parent before selecting an Epic. Preserve valid
   parentage. For a new or unparented ticket, use the user's specified Epic if
   appropriate; otherwise inspect candidate Epics labeled `type:epic` and select
   one only when its scope clearly fits. If the Epic is unclear, or the user's
   choice conflicts with an existing parent, ask before choosing, moving the
   ticket, or creating an Epic.
4. Create a missing ticket using the available issue-creation tool, or the
   user's explicitly requested GitHub CLI workflow. Use GitHub's native
   sub-issue API to attach it as a **direct** child of the verified Epic.
   Add a single unchecked entry linking the ticket to the Epic's child checklist,
   preserving its existing body and other entries. For a reused ticket, repair
   only missing organization needed for this task, without moving valid parentage
   or changing unrelated labels, ownership, state, or scope.
5. Read GitHub back and verify the ticket's native parent, the parent's
   `type:epic` label, and the Epic checklist entry. Body links alone are not
   membership. If any write fails or has an uncertain outcome, inspect live state
   before retrying; report partial intake and stop at the blocker rather than
   creating duplicates or claiming success.

## Reuse or open the draft PR

1. Inspect the session's tracked PR, the current branch's PR, and PRs linked to
   the ticket. Verify repository, head/base branches, ticket scope, state, and
   ownership. Reuse the matching open PR instead of creating a second one.
   If it is already ready for review, preserve that state; do not convert it to
   draft without approval. Closed or merged PRs are not reusable open PRs;
   resolve any follow-up/scope or ownership ambiguity with the user.
2. Before drafting or editing a PR body, read
   `.github\PULL_REQUEST_TEMPLATE.md` and any
   `.github\PULL_REQUEST_TEMPLATE\` templates. Preserve the selected template's
   headings, comments, checklist items, and ordering. Use accurate WIP text for
   unfinished behavior and state what validation has or has not run. Include a
   closing reference such as `Closes #<ticket>` to the actual task ticket,
   not the whole Epic.
3. For an implementation PR, commit the required
   `.github\pr-regression-manifests\<ticket>.json` and use the exact
   `<!-- regression-manifest: .github/pr-regression-manifests/<ticket>.json -->`
   marker in the PR body. Read the current manifest contract and
   `.github\pr-regression\selectors.json`; use only registered IDs, never
   commands in the manifest or PR body. Keep category and required coverage
   consistent with the final changes and preserve existing authoritative checks.
4. Publish the draft as early as GitHub permits. If this branch already has
   relevant commits, use them. If it has no diff from the intended base, make
   the smallest genuine in-scope implementation/test/documentation change
   first, then commit and push it. Do not create an empty commit, placeholder
   source file, fake manifest, or unrelated change solely to open a PR.
   Stage only this task's files and include required commit trailers.
5. Create a missing PR with `draft: true` using the available PR-creation tool
   (or the user's explicitly requested CLI workflow) and the session's intended
   base. Do not guess or retarget the base to work around an error. Read back
   the resulting PR to verify its URL, draft state, head/base, and closing link.
   Re-read after uncertain writes before attempting another creation.
   Respect the current Agent assessment preference; when disabled, do not add
   or update assessments, and preserve an existing block unchanged.

## Begin and continue the implementation

- Once intake and the draft are verified, continue working on the requested
  behavior in the same task branch/PR. Do not stop merely after creating links
  or a plan. Reuse existing in-scope changes rather than starting over.
- Follow the repository's applicable claim/lifecycle workflow, recording actual
  session identity and authorization without taking another worker's claim.
  Keep the Epic checklist unchecked until the workflow's completion criteria
  are met; opening a draft does not complete the task or release ownership.
- Make focused changes, update directly related documentation and regression
  coverage, and run the smallest relevant existing checks. Keep the manifest
  and draft description accurate as scope and evidence evolve.
- Report the ticket and PR as clickable links, what work was done, and any
  actionable blocker. Leave the PR draft unless the user separately authorizes
  a state change. Do not merge or close the ticket manually.
