# Contributing

For local builds, core/native regression checks, build identity, and CI review
gates, see the [FingVibe reference](docs/reference.md#test).

## Copilot desktop backlog canvas

The repository extension in `.github/extensions/github-backlog` provides a
read-only version of the [FingVibe backlog Open view](https://github.com/users/iricigor/projects/5/views/2).
Enable repository extensions, then use `/backlog` to open or focus the same
backlog panel, or ask Copilot to "open the FingVibe backlog canvas".
It uses the local GitHub CLI account (`gh`) with access to the private
project and the `read:project` scope; it does not use browser sign-in or store
tokens in the repository.

The compact list groups items into collapsible parent-issue sections, preserves
project order within each group, and shows only issue number, title,
linked PRs with state icons (open, draft, closed or merged), status and label
badges. The title can use the full row width; linked PRs and badges wrap as a
group rather than leaving individual badges stranded below it. Use the Refresh
button at the right of any group header (or ask Copilot) to fetch all project
items without changing the expanded groups. Buttons show loading and prevent
duplicate refreshes; failures retain the previous list and show an error.
Click status or label badges to filter only their group. Further badge clicks
add AND conditions; the funnel clears that group's badges and search together.
Hover or keyboard-focus a group header to reveal its search field (always
available on touch screens). Search matches ticket titles or descriptions,
case-insensitively, combines with badge filters and stays visible while populated.
Filters survive data refreshes; legend frequencies use the unfiltered backlog.
Use the small A-minus and A-plus buttons to the right of the footer legend to
decrease or increase text size (10-24px, starting at 13px). The size stays selected
during data refreshes for the current panel and also applies to badges and summaries.
Below the default size, each A-minus step reduces vertical row padding by 2px
(8px down to 2px per side). Wrapped-line gaps and spacing between groups tighten
with it, making the list visibly more compact; A-plus restores the spacing.
These controls remain available when there are no legend badges or open items.
GitHub remains the source of truth; the canvas does not edit issues.
The Project's Status field drives the symbols before ticket numbers: ▶️ for
In progress or In review, ✅ for Done, and nothing for Todo, Backlog or Not started.
At the default text size, the 14px icons overlap the hierarchy connector by 4px without shifting ticket numbers.
Todo and In progress status badges are omitted from both rows and the legend; other status and
label badges remain available for filtering.
Each Epic header shows `Σ total · ✅ done · ▶️ active` for all direct native
sub-issues, including closed tasks and tasks outside the Project. Done includes
closed issues or Done status; active combines In progress and In review.
Statuses use the Project field for listed items and native issue status otherwise.
Counts are paginated, refresh with the backlog, and do not change with local filters.
Below each summary, a matching-width line shows the proportions done (green),
in progress/review (blue), and other open tasks (gray).
Status and label badges present on at least 50% of visible non-Epic issues are
shown as dots, with their names in the footer legend and accessible hover/focus
labels. The most frequent remaining label below 50% is also abbreviated, using a
larger dot in rows and the legend; ties use first appearance in project order.
Dot-only badges follow text badges at the far right, in a consistent order.
Other less-common badges retain their text. Epic headers are highlighted,
with indented tickets and a connecting hierarchy line.
Parentless items labeled `type:epic` are hidden; other parentless items appear
under "No parent issue" at the top of the list. That group is omitted when empty.
It reads every project-item page, omits archived and non-open items, reports
inaccessible items and truncated nested lists, and shows refresh errors rather
than treating them as an empty backlog. Draft issues have no open state and are
not shown. Changes to the saved filter, layout, grouping or sort require updating
the extension. The compact layout intentionally does not mirror extra columns.

Run its focused checks with
`node --test .github\extensions\github-backlog\github.test.mjs`.

## Parallel feature work

Keep changes within the owning module whenever possible. Coordinate changes to shared models and contracts before editing them, and keep pull requests focused on one feature or structural refactor.

Current ownership boundaries:

- `MainWindow.xaml.cs` owns shell initialization, page routing, navigation, and top-level wiring.
- `MainWindow.NavigationPane.cs` owns navigation-pane resizing, icon-only collapse, and its saved width/collapse preference.
- `MainWindow.Scan.cs` owns scan start, cancellation, progress, and completion status, implementing the UI steps of the shared scan path.
- `ScanExecution` owns the single serialized LAN scan path shared by manual and scheduled requests: the network-activity lease, per-scan network identity, and outcome classification.
- `PeriodicScanScheduler` owns recurring-scan timing, retry backoff, and missed-interval handling.
- `PeriodicScanController` owns the scheduled-scan lifecycle: loading readiness, enable/interval changes, sleep pause/resume, and shutdown on close.
- `PeriodicScanPresentation` owns scheduled-scan status, header-summary, and deferred-discovery text; `MainWindow.PeriodicScans.cs` wires it to Settings, saved preferences, and Windows power events.
- `MainWindow.ScanPresentation.cs` owns responsive title-bar scan-action layout and determinate/animated scan-border presentation.
- `ScanBorderProgressBar` owns the rounded-border rendering and native determinate progress automation peer; the shell supplies scan counters and activity timing.
- `MainWindow.Results.cs` owns result collection, filtering, sorting, comparer state, and result summaries.
- `Views/DeviceLastSeenAgeRefresh.cs` owns the Devices page's presentation-only minute refresh of Last seen ages while that page is shown.
- `MainWindow.NetworkIdentity.cs` owns local network selection and public/local network identity display.
- `Views/OverviewPageView` owns the responsive connection/LAN start page and decorative speed graph. `OverviewLanPresentation` projects selected-network logical responders, retained statuses and the neither-Person-nor-Room review set; the shell supplies existing inventory/snapshot context and routes those exact identities to Devices. `SpeedTestHistoryStore` owns bounded atomic completed-download persistence; the speed-test session emits completed measurements only after accepted final results, while `MainWindow.Overview.cs` serializes storage and surfaces failures.
- `MainWindow.Snapshots.cs` owns snapshot restoration, persistence status, and saved-scan state.
- `MainWindow.DeviceDetails.cs` owns the selected-device details view. `Views/DeviceDetailsPageView.xaml(.cs)` owns its local Overview/History tabs: tab selection and the reset to Overview on open stay in the view; hidden tabs remain loaded so drafts survive switching.
- `MainWindow.DeviceActivity.cs` supplies selected identity/network/revision context; `Views/DeviceDetailsPageView.Activity.cs` owns Activity controls, cancellable query lifecycle and grid presentation. Core `DeviceActivity` owns aligned buckets and weekday counts.
- `MainWindow.NetworkActivity.cs` supplies Network Activity's revision/network context; `Views/NetworkPageView.Activity.cs` owns its filters and asynchronous lifecycle. Core `NetworkActivity` owns filtered distinct counts and exact weekday means; `Views/ActivityGridRenderer` renders the Activity grids without changing their separate semantics.
- `MainWindow.EquipmentActivity.cs` supplies Person equipment's assignment/revision/network context; `Views/PersonDetailsPageView.Activity.cs` owns its asynchronous lifecycle and age refresh. Core `EquipmentActivity` selects current equipment and classifies latest-scan evidence; count/weekday rules and rendering reuse Network Activity.
- `MainWindow.PeopleRooms.cs` owns People/Rooms persistence and assignment orchestration across pages.
- `Views/PeoplePageView` and `Views/RoomsPageView` own local search and list presentation; their detail views own the selected person/room and reconcile it with refreshed display data. `PeopleRoomsPresentation` supplies pure name validation, suggestions, assignment projections and count text.
- `RoomMapLayout` owns network-scoped room/device projection and pure deterministic geometry. `Views/RoomMapPageView` owns native rendering, focusability, scrolling and map-local presentation; `MainWindow.RoomMap.cs` supplies selected-network/inventory context and route orchestration. Keep connection routing and origin-aware details return in the separate follow-on task rather than folding them into the read-only map.
- `Views/PeopleRoomsDialogs` owns People/Rooms add/edit, delete-confirmation and device-choice UI for all entry points. The shell supplies the window's `XamlRoot`, current records and a save callback; dialogs keep failed saves open and return a saved record only after success. Stores, serialized/revision-checked writes, navigation and cross-page refreshes remain outside the views.
- `Views/*PageView.xaml(.cs)` owns each page's visual tree, child controls, local layout, and UI request events. Child controls stay private; the shell supplies display data and handles requests through focused page APIs.
- `MainWindow.xaml` owns navigation, title-bar scan controls, global scan notices and the independent build-ribbon overlay, and composes the page controls. `Tools/ToolsPage.xaml(.cs)` continues to own Tools navigation and lifecycle forwarding.
- `Tools/ServiceStatusPage.xaml(.cs)` renders the Service status page, opened from the Network overview card, the Network sidebar child or the Tools shortcut, and always returning to Network. Core `Networking/ServiceStatus*.cs` owns the approved provider catalog, report states and presentation rules (including the Network card's `ServiceStatusOverview`), and the `IServiceStatusSource` contract; supported-feed retrieval, parsing and caching implement that contract without changing the view. Without a source the page reports nothing and sends no requests; UI review uses the synthetic `ControlledServiceStatusSource`.
- `LanScannerService` owns scan orchestration and probe lifecycle. `IScanResultEnricher` and `ScanResultEnricher` own device name, vendor, MAC, and port enrichment.

Keep page-specific layout and state with the page when adding or substantially changing a page. Limit shell changes to route registration and top-level wiring. Add regression tests alongside the module whose behavior they cover, and avoid unrelated formatting or cleanup in parallel pull requests.

Extracted pages have separate WinUI XAML namescopes and compiled-binding roots. Preserve automation names/IDs and shared `DeviceColumnLayout.Current` bindings when changing page boundaries. Update the page-to-scenario rules in `.github/scripts/UiReviewScenarios.ps1` and their regression tests whenever a view is added or renamed.

### Navigation affordance vocabulary

Use the control vocabulary to communicate the result before a user activates it:

- Whole navigable cards or rows are `Button` controls with one decorative trailing
  chevron. Do not append an arrow character to the card label.
- Secondary navigation within page content is a text-style `HyperlinkButton`
  without a trailing chevron or arrow suffix.
- Page actions remain buttons; native Back, expand/collapse and dialog cues keep
  their distinct controls.
- Browser destinations use an explicit external-link icon beside the text, plus an
  accessible name that says the destination opens in a browser. The icon is
  decorative and does not duplicate the accessible name.

Keep navigation destinations, automation names and keyboard behavior unchanged
unless a separate task changes them.

## Extending native UI regression coverage

Devices and Sidebar keep their existing test entry points; focused behavior
modules live in `tests/UiRegression`. Keep shared lifecycle/readiness/input
helpers separate from feature assertions. Scenario modules within a group are
dot-sourced in their recorded order and share fixture, selection and rendering
state. Never move a module across a group boundary without making its
preconditions explicit, or append unrelated feature matrices to the baseline.

Devices modules run in independent groups declared in
`tests/UiRegression/Devices.Groups.psd1`. Each group runs on its own CI runner
as a `devices-<group>` matrix job, in parallel with the others. Every group
starts its own fixture and app through the `Setup` and `Ready` preconditions.
Modules within a group share state in their original relative order, and no
state carries from one group to the next. Put a new Devices module in the group
whose state it needs, or add a group if it is independent. Do not rely on state
from another group. `DevicesList.Ui.Tests.ps1 -Group <name>` runs one group;
the default `All` runs every group in sequence.

Devices filter high-contrast checks compare captured label ink with the live
Windows `COLOR_WINDOWTEXT` color, not raw UI Automation brush metadata. Keep
foreground-restored captures for both unrestricted and active labels, reject
blank or incorrectly colored text, and retain bounded waits and settings cleanup.
Synthetic bitmap checks run without changing desktop settings; actual
high-contrast transitions remain exclusive to disposable Windows CI runners.
Each Devices group saves its incoming contrast flags, starts its fixture in
normal contrast, and restores the original flags during group cleanup even after
failure. Transition waits reacquire lost foreground, and captures recheck focus
after pointer settling; the strict screenshot and rendered-color guards remain.

Sidebar uses `Sidebar.Groups.psd1`: `presentation` keeps Navigation, Settings,
Appearance and Responsive together; `scan-flows` keeps Refresh and PeopleRooms
together because the flows use the scanned inventory; `scan-presentation` runs
Progress (themes, geometry, keyboard cancellation and text scaling) and FixedHeaders (page titles and Back stay
visible and stationary while short-window page bodies scroll, and share one header geometry within 1 DIP) independently
from its own Setup/Ready, without relying on a completed inventory scan;
`preferences-scheduling` owns SettingsDisclosure, Persistence and Scheduled. Each group starts with
isolated `Setup`/`Ready` preconditions. Sidebar lifecycle helpers retain their
entry-script-scoped handles across restarts; Setup resets those handles before
each group. `SidebarNavigation.Tests.ps1 -Group <name>` selects a group.
Settings consumers must expand the owning section before waiting for its child
controls, then wait for rendered visibility after native expansion.
`Set-UiReviewAppearanceChoice` expands only actual Settings pickers; other
pickers retain their own page context.
Capture helpers retain a 640x480 minimum by default. Intentional 480-pixel
responsive scenarios explicitly pass `-MinimumWidth 480`; full-window containment,
foreground, height and bitmap-content guards still apply.

Tools uses `Tools.Groups.psd1` and `Tools.Ui.Tests.ps1 -Group <name>`:
`utilities` runs BuildIdentity, NetworkHealth and FingImport; `maintenance` runs
ReleaseUpdates and DatabaseBackups; `device-data` runs AdditionalServices; `sql-speed`
runs SqlEditor, SpeedTest and RouteMap. These existing checks already own
isolated fixtures, launches, readiness and shutdown; the group scenarios invoke
them unchanged. Both suites default to `All`, continuing independent groups
after a failure and failing the aggregate. CI and standalone Full validation
dispatch `sidebar-<group>` and `tools-<group>` once each on separate disposable
workers using the single published payload, not the full suites alongside them.
When adding a Tools scenario, register its script stub and expected dispatch in
`tests/PrValidation.Tests.ps1` so the isolated runner fixture covers it without
starting the native application.

Tools landing row positioning includes each card's named descendant text peers.
A card's UI Automation bounds may be clipped to the viewport while its description
or action is still offscreen. Reveal those real text targets with the existing
measured-scroll helper before checking strict card-relative text containment;
do not treat a partially visible parent as proof of readable content.
Positioning discovery must admit real offscreen or empty-bounds card peers so
that bounded scrolling can reveal them, rather than awaiting visibility first.
Keep ordinary lookup and post-position visibility/containment assertions strict.
Grouped scroll discovery reduces its step when one peer is rendered, so it
cannot jump over the shared visible range of separated targets. Preserve
fractional percentages for these fine adjustments; every peer must still pass
the existing rendered-bounds and containment checks together. Network health's
problem-monitor fixture formats incident and evidence times with two-digit
en-US hours to cover narrow-window wrapping independently of CI's clock hour.
Select Tools before resizing only when its viewport is not already visible;
responsive sidebar peers are not a prerequisite for an active landing. Await both
window dimensions and the actual viewport's containment before checking card layout.
Restore the first card and its named text inside the viewport before keyboard
traversal; the preceding bottom-row capture can leave that card offscreen.

Use the shared bounded waits, visible/nonempty page-scoped lookup, isolated
fixture directories, normal shutdown and process-specific cleanup. Reacquire
controls after navigation, filtering, reconstruction or virtualization;
automation enumeration alone does not establish visible reachability. Wait for
the current selection's completed state, not just control existence or a changed
scroll percentage. Preserve intentional hover/dwell, debounce, animation and
appearance-settling checks. Failures must remain failures with partial
diagnostics, not retries-to-green or longer timeouts hiding the cause.
The PR pipeline has one explicit exception: each failed `ui-regression`
matrix suite receives one fresh-process retry, without rerunning successful
suites or individual assertions. Retry-passes are reported as flaky; two
failures remain blocking. Both attempts retain separate diagnostics. This
does not change standalone/local test behavior or loop4 repair accounting.

For data-heavy features, agree measurable budgets before implementation and
reuse existing performance requirements. Test data correctness, query cost,
aggregation/allocation and cancellation in Core/storage where possible. Add an
isolated representative native fixture with small/empty/error and relevant
large/virtualized states; native tests still prove real binding, paging,
reachability, keyboard/accessibility and layout. Exercise loading, selection
changes, stale-completion protection and cancellation through controllable
dependencies or scoped fixtures, not a database lock beyond the production
busy timeout.

Review current-revision disposable Windows evidence for affected behavior and
retain coverage mappings and phase diagnostics. See the [test reference](docs/reference.md#test)
for the desktop-free foundation check. These are contributor/reviewer expectations in addition to the deterministic
PR regression gate. Every implementation PR commits
`.github/pr-regression-manifests/<issue>.json` and references that exact file
from the PR template's machine-readable marker. The manifest declares the
changed behavior, category, expected assertions and allowlisted selector IDs
from `.github/pr-regression/selectors.json`; it cannot contain commands. CI
independently classifies changed paths, adds its component minimums, rejects
unknown/zero-match selectors, executes the selected local tests and leaves native
selectors to the existing authoritative matrix. Reviewers still judge whether
the declared tests meaningfully cover the change.

Device Details checks run in seven independent CI jobs: `details-summary`,
`details-identity`, `details-usage`, `details-observations` and `details-activity` follow the
Overview/History tab boundary, and `details-linking` and `details-link-matches`
cover linking device records (`DeviceLinking.Ui -Group links` and `-Group matches`).
Add observation-table checks to `details-observations`, usage-category
checks to `details-usage`, Activity checks to `details-activity`, possible-match
and add/combine checks to `details-link-matches` and other linking
checks to `details-linking`. Keep each suite independently retryable so one
flaky native group does not rerun every Device Details check.
The Network page's `NetworkActivity.Ui` runs independently in `network-activity`
when Network is selected; do not also dispatch it from `details-identity` or
`details-usage`.
Person details' `EquipmentActivity.Ui` uses `details-summary` when PersonDetails
is selected, retaining its existing Device summary checks. Shared count/grid
changes select Network and PersonDetails as well as affected Device Activity.
The shared contracts `AsyncSurfaceSession`, `ScanResultRow` and
`DeviceInventoryStore.Analytics` explicitly select every current consumer's
scenarios rather than the Devices-only fallback; update their rules in
`.github/scripts/UiReviewScenarios.ps1` when consumers change.
Collapsed tabs expose no UI Automation peers; use the tab helpers in
`tests/UiRegression/Helpers.ps1` and reacquire controls after switching. Keep every job within the 240-second budget using its `call-costs.json` and
`phases.jsonl` evidence. Mark each logical segment with a phase, keep the
original failure when cleanup also fails, and do not dispatch a matrix job that
runs no checks. Ship harness changes like these separately from feature changes.

The Sidebar People/Rooms module covers list/detail editors, search, validation,
cancel/save, selection refresh, assignments and deletion. Its isolated inventory
fixture also checks a retained failed-save draft, retry, restart and unavailable
data restrictions. The capture smoke keeps short-name suggestion coverage and
checks add-and-assign and cancellation from Device Details. Run these native
paths on disposable CI desktops, not the user's working desktop.

Native execution modes reuse the existing smoke and suite implementations.
The independent observational comparison runs a short launch/scan/filter/details
baseline on the exact trusted PR head; it does not replace any authoritative
PR check or reviewer requirement. Full validation forces every currently
enabled suite and catalog capture, with core/script/security and installer
checks, independently of PR scenario selection. Temporarily disabled features
remain omitted until their separately authorized restoration; full execution
does not re-enable them. Standalone full validation runs automatically on
pushes to `main` (including merges) and remains manually dispatchable, without
changing PR or release gates. See [execution modes and evidence](docs/reference.md#independent-native-validation).
Phase 1 enforces manifest validity and selected coverage alongside the existing
authoritative full PR checks. The observational comparison remains independent;
any gate cutover stays behind comparison evidence and explicit approval in
#649.

### Split test entry modules

Four large test entry scripts are thin orchestrators that dot-source
responsibility-owned modules from `tests/`, explicitly and in a fixed order,
without discovery. Run and dispatch them exactly as before (`core-tests`,
`details-summary`, `details-observations`, standalone and Full); each module
runs in its entry's scope at its original position and is not standalone.
Modules are named `<entry>.Tests.<Part>.ps1` (`DeviceScanHistory.Ui.Tests.<Part>.ps1`
for the native history suite, which therefore stays on the native PR path).
Add new checks to the module that owns the responsibility, or add a module at
the matching position; do not grow the entry script or a shared catch-all.

| Entry | Modules, in load order |
| --- | --- |
| `PrValidation.Tests.ps1` | `Planning` (path classification, allow-list, native closure); `CommentPublication`; `WorkflowContracts` (release identity, action versions, job graph); `NativeDispatch` (suite selection, retries, runner fixtures); `FinalGate` (failure diagnostics, required gate, draft readiness); `RegressionCoverage` (manifest, path/category, selectors, zero-match and CI-minimum contracts) |
| `UiReviewScenarios.Tests.ps1` | Page contracts: `DetailsContracts`, `HeaderContracts`, `HistoryContracts`, `AppearanceContracts`; then, inside the fixture repository, `Selection`, `Layout` (shell, Tools and page-view layout), `ViewSelection`, `Publishing` (manifest and screenshots), `Navigation` |
| `UiRegression.Helpers.Tests.ps1` | Shared foundation: `Waits`, `Visibility`, `Lifecycle`, `Groups` (group runner, call costs, cleanup), `SurfaceStatus`. Feature helpers: `Sidebar`, `Tools`, `SourceContracts` (history and backup source checks), `Backups`, `DevicesFilters`. They load interleaved, preserving the original order |
| `DeviceScanHistory.Ui.Tests.ps1` | Helpers: `Shared` (fixture/lifecycle), `Summary`, `Observations` (paging and rows). Phases inside the entry's `try`: `FixturePhase`, `StatePhases`, then `PagingPhase`. The entry keeps parameters, environment and fixture ownership, the summary-only early return, failure capture and cleanup |

Tests that read another test's source (for example a history function) read
the module that owns it.

### Asynchronous surfaces

New or changed UI surfaces that load asynchronously expose one observable state
and keep their lifecycle testable without WinUI:

- **Observable state.** Publish `AsyncSurfaceSession.Status` as UI Automation
  `ItemStatus` on an always-present control of the surface (Activity uses
  `ActivityScroll`). The format is `<State> (request <n>): <selection>` with
  `Loading`, `Ready`, `Empty` or `Error`, or `Idle` while inactive. Request
  numbers only increase, and the selection names what the user chose. An
  outcome is reported only after it is rendered and laid out. Controls with
  automation IDs keep their peers in every state; keep text non-empty instead of
  clearing it.
- **Native waits.** Read the request number before an action, then use
  `Wait-UiRegressionSurfaceState -After <n>` (with `-Selection` or `-State` as
  needed) and assert the rendered content once. Do not poll incidental cells,
  text or scroll positions to infer readiness. An unexpected `Error` fails
  immediately with its status; a surface that is briefly absent (for example
  while its page opens) is awaited rather than failed. `Assert-UiRegressionPeers`
  checks that identified controls survive loading and error states.
- **Positioning.** Bring a control into view the way the app does: focus it if
  it is focusable, then use UI Automation `ScrollItemPattern.ScrollIntoView()`.
  Reserve scroll-percentage arithmetic for targets without either, and treat a
  momentarily missing peer inside a wait as "not yet" rather than a failure.
- **Lifecycle tests.** Prove cancellation, replacement, stale completion and
  Retry deterministically in `FingVibe.Core.Tests` against `AsyncSurfaceSession`
  (or a surface-specific component linked the same way) with a controllable
  loader. Native tests prove wiring, binding, reachability, keyboard access,
  accessibility, layout and appearance; they do not use timing to prove races.
- **Applicability.** This applies to new or changed asynchronous surfaces.
  Convert existing surfaces, such as Discovery, only when a task already
  changes them; there is no bulk retrofit.

## Explicitly invoked Epic Developer

[⏩ Epic Developer](.github/agents/automation-epic-developer.agent.md) is an ordinary
repository custom agent for the first-iteration noninteractive workflow.
The name prefix distinguishes it in the picker; it does not grant permissions.
Its reusable rules are separate from the
[Timeline kickoff](docs/automation-prompts/timeline-worker.md), which identifies
the target Epic and links back to the intended agent.

In the Copilot desktop app, select **⏩ Epic Developer**, choose a new isolated
worktree, and use these instructions for a manual run or a manually triggered
Automation:

```text
Read docs\automation-prompts\timeline-worker.md and execute its instructions.
```

The kickoff's link does not select/switch agents, and this Markdown file is not
automatically discovered Automation configuration. The selected checkout must
contain both files; reopen the picker/start a fresh session after pulling them.
The instructions authorize at most one task and a validated merge when explicitly
invoked by a human under the
[manual-worker exception](docs/development-backlog.md#explicitly-invoked-manual-worker-exception).
They do not change Architect's workflow.

Schedule, selected agent, model, host, and enabled state remain app configuration.
This delivery creates or enables no Automation and verifies no live picker/run.
A local scheduled run requires the app/computer to be available and separate
activation approval. Start manually; do not overlap invocations. Existing
claims/draft PRs block pickup even after an hour, and orphan recovery is excluded.
Every claimed run must publish and verify a task report with collapsed detailed
logs, plus a brief parent Epic outcome linking to that report:
actual UTC start/end times and calculated total elapsed run duration, task and
PR links, work/validation outcome, decisions,
post-work comments, corner cases, later clarification questions, and unimplemented
suggestions. Duration includes capacity checks, implementation, CI waits, repairs,
and delivery verification, not just active coding time. Report `HH:mm:ss` with
total hours that do not wrap at 24 and a human-readable equivalent, for example
`00:42:17 (42m 17s)`, truncating fractional seconds after subtracting timestamps.
An incomplete run measures duration until stopping and must not claim task
completion. Never fabricate an interrupted run's end time or duration; missing
or inconsistent timing evidence must be reported as unavailable with the reason.
Use Windows build prerequisites and existing CI for native UI validation, not
automation of the user's working desktop.

The worker merges by waiting for applicable validation and using its authorized
GitHub identity; it does not enable GitHub's repository auto-merge setting.
Host access must support issue updates, pushes, PRs, checks/log retrieval, comments,
and merge. Missing permissions are blockers. Merges to `main` trigger the existing
release workflow; no protection, review, release, or scheduling settings change.

## Local Dispatcher and Developer

[⏩ Dispatcher](.github/agents/automation-dispatcher.agent.md) routes bounded
implement, repair, and finalize assignments to the existing **⏩ Epic Developer**.
Only Dispatcher is scheduled; Developer starts inert without an assignment.
Use the [short kickoff](docs/automation-prompts/dispatcher.md).
Coordination, reporting, and trial instructions live in the agent definitions;
see also the [local exception](docs/development-backlog.md#local-dispatcher-exception).
The short kickoff names the target Epic and Developer Automation. Dispatcher
discovers the actual Automation ID; the agent instructions carry the recorded
authorization and execution policy. The first approved target is #191.
No individual readiness labels are required in that explicitly authorized mode.

The repository supplies instructions and a local serialization helper, not
installed Automations or guaranteed desktop tools. Use an updated repository
checkout with both agents. These two agents intentionally omit a `tools`
allowlist to inherit the host's available tools, including Automation discovery,
launch, and cross-session messaging. A read/search/edit/execute-only allowlist
can exclude those app tools; inheriting tools does not grant host permissions
or relax the agents' authorization safeguards.

After updating, select each custom agent in a fresh run and use a read-only
diagnostic prompt to inspect its callable catalog for `list_workflows`,
`run_workflow`, `send_session_message`, and the session inspection/resumption
tools or their supported equivalents. The diagnostic must not acquire gates,
claim tasks, launch workers, send messages, or modify files/GitHub. Names in a
skill or agent document are not callable-tool evidence. If tools remain absent,
compare with Default agent in the same Automation context and report the host
limitation; do not substitute a subagent. Existing sessions/worktrees may retain
the old configuration.

A proposed fifteen-minute schedule still needs a
successful live trial and separate activation approval. Verify independent launch,
message correlation, worker termination, and exact task worktree/branch reuse for
repair/finalize. Never substitute a synchronous subagent.

These older Dispatchers on the same PC share the helper's default persistent gate;
the independent loop4 flow below does not use delivery-based claims or this gate.
Unknown workers, partial launches, stale gates, or missing host capabilities stop
pickup and retain claims for human reconciliation; there is no age-based recovery.
Open PRs, open active/review work, known running workers, and explicit unresolved
Dispatcher claims are checked repository-wide. Closed historical tasks with
verified merged linked PRs and no genuine unfinished work need label-only or
missing historical manual-release cleanup only within the target Epic's direct
native children. Out-of-Epic historical records alone do not block and remain
unchanged; missing historical session discovery alone is not a live-worker
claim. Verify membership/delivery before excluding them; unknown/unmerged
disposition and real unresolved claims still block. Within-Epic cleanup is not
automatic ownership release. See the local exception's full capacity contract.
Task issues contain short summaries, collapsed detailed diagnostics, and separate
structured handoff state. Epic outcomes remain brief, linked to task reports.
The original Timeline human-invoked kickoff remains available and is not an
unattended Dispatcher description.

Run the deterministic gate regression checks without starting real agents:

```powershell
.\tests\DispatcherGate.Tests.ps1
```

## Independent loop4

The independent [loop4 source setup](docs/agentic-loop-4/README.md) uses separate
4️⃣ profiles and script-built candidate offers; a whole-queue singleton or sole
successful-CI candidate is shared with Developer 1 precedence, retaining at most
two candidates per offer. The Dispatcher asks both Developers
when candidates or open assignments exist, and skips calls only when no unresolved
offer/start remains either. A human starting or scheduling the Dispatcher
authorizes the run (optional `merge`/`repairs` prompt lines; no approval link).
Dispatcher runs the collector, offers successful CI, failed CI, resumed, diagnostic and new
work, processes correlated assessments independently, releases assignments whose
Developer reports it is not executing them, and sends explicit starts. A start
need not wait for both replies: only concrete evidenced incompatibilities block
distinct accepted work, not missing compatibility proof. Unknown is not failure
or conflict. Individual malformed replies and PR-local collection errors remain
explicit without cancelling independent progress. One scripted follow-up offer
round may refill idle slots or reoffer verified crash releases in the same cycle;
unknown Developers and uncertain starts remain held.
Developers add/verify their own `4️⃣dev1`/`4️⃣dev2`
task Discussion participation label with
`.github/scripts/Set-Agent4DiscussionParticipant.ps1`, then claim their task with
`.github/scripts/Set-Agent4TaskClaim.ps1`, except read-only `diagnose` assignments
preserve lifecycle state and authorize no edits, CI request or merge.
No state initialization, gate or delivery-based capacity
protocol is required; PR submission ends implementation execution while CI runs.
Verified Discussion reports/end markers replace finished-work messages to the
previous Dispatcher session. A Developer that rejects a started finalize records
a head-bound `finalize-rejected` marker, so later cycles offer `repair` instead of
the same finalize; non-repairable rejections use `status:blocked`. These changes apply only to future assignments
after loading the updated contract; accepted assignments keep their instructions.
Do not overlap Dispatcher cycles or duplicate uncertain messages/assignments.
Focused checks are `tests/Agent4DispatcherPacket.Tests.ps1` and the preserved
historical `tests/Agent4Coordination.Tests.ps1`; no live activation is implied.

The loop4-only `loop4-epic-chart` skill adds hourly stacked-status PNG summaries
to the configured Epic Discussion during existing cycles, with cumulative trend
lines and a durable rolling-60-minute publication guard. Its history/publication
reads are reporting-only, not a second candidate collection or a schedule.
`tests/EpicChart.Tests.ps1` checks lifecycle counts, throttle/restart behavior,
uncertain writes and actual rendered stack colors without native UI automation.
See the [skill contract](.github/skills/loop4-epic-chart/SKILL.md) for missing
evidence, GitHub image credentials and pending-publication recovery.

## Next-cycle loop5 Developer source

[Loop5 setup](docs/agentic-loop-5/README.md) provides one shared
[`Developer`](.github/agents/automation-5-developer.agent.md) definition with
worker identity supplied by each UI name, without assuming a Developer count. It is developed alongside the still-used
4️⃣ environment, not installed or activated as a replacement. Existing profiles,
live Automations and coordination records remain unchanged. The setup documents
pending host identity/routing verification and missing loop5 runtime integration;
source checks do not authorize execution. Run `tests/Agent5Developer.Tests.ps1`
without starting live Automations.

## Local documentation synchronization

[Documentation sync](.github/agents/documentation-sync.agent.md) is a separate,
local Copilot desktop Automation agent. It audits recent `main` changes with a
minimum 24-hour lookback and creates or updates one agent-owned documentation
pull request; it never merges, changes application code, captures screenshots,
or replaces human-owned documentation work.

Use the [setup and trial guide](docs/documentation-sync.md) and its
[one-line Automation prompt](docs/automation-prompts/documentation-sync.md).
After source publication, the user manually selects the agent, configures the
local 03:00 schedule, completes the trial, and only then enables activation.
The agent file, prompt and guide do not prove that a local Automation exists or
is running.

## Architecture discussions with Architect

For issue intake, Epic/task templates, and the label/ownership contract for
future scheduled work, see [Development backlog](docs/development-backlog.md).
Intake is not execution approval. Publishing a PR ends `active` implementation
but retains claimed work in `status:review` until verified delivery or recovery.

The repository's `.github/agents/architect.agent.md` defines **Architect**, a discussion-first partner for architecture decisions and implementation tradeoffs. It is manually selected rather than automatically delegated based on task similarity.

### Selecting Architect

In the GitHub Copilot app, select **Architect** from the agent picker in the prompt box before or during a session, or type `/agent` and choose it. Continue the discussion in the same session to preserve its conversation context.

In Copilot CLI, start an interactive session from this checkout with `copilot --agent architect`, or use `/agent` in an existing interactive session to select it. Use the filename stem, `architect`, for the command-line flag.

The definition must be present in the checkout used by the session. After adding it or pulling the change, reopen the agent picker; if it is not discovered, start a new session from the updated checkout. An existing worktree does not automatically receive files merged into another checkout. Agent availability and GitHub write operations also depend on the host's supported features, permissions, and authentication.

Typing "Architect, what do you think about...?" alone does not select or switch agents. After selecting Architect, that phrasing is simply a conversational cue. Asking a different active agent to delegate a question to Architect instead creates a separate subagent interaction; it does not switch the main chat's active agent. Do not assume separate invocations share context: provide the prior decisions, issue, and any authorization explicitly, or use the active Architect session for ongoing discussion.

The profile grants repository read/search, edit, and command-execution tools for its full workflow. Its discussion-first and confirmation gates are behavioral instructions, not a read-only security sandbox. Normal host permissions still apply. A host without issue, push, PR, or comment permissions cannot complete delivery; Architect must disclose the limitation rather than claim success.

### Deferred ideas and the recording exception

Keep confirmed abandoned ideas in [the deferred-ideas backlog](docs/deferred-ideas.md). Confirmation to record a specific decision authorizes a simple task and documentation PR without another implementation approval, not feature implementation. See [Architect's instructions](.github/agents/architect.agent.md#deferred-and-rejected-ideas) for the workflow and safeguards.

### Example conversation and delivery

After selecting Architect:

> **User:** Architect, what do you think about separating snapshot persistence from the window?
>
> **Architect:** Inspects the relevant code, explains alternatives and tradeoffs, and asks about requirements that materially affect the design. No files are changed and no issue is created yet.
>
> **User:** I agree with that scope. Capture it in an issue.
>
> **Architect:** Creates the agreed GitHub issue and shares its link. Implementation has not started.
>
> **User:** Implement this issue.
>
> **Architect:** Checks all current open PRs, including drafts, and all other open issues labeled `active` against the planned changes, with complete pagination. Reads active issues' scope and relevant discussion to assess concurrent work even when no PR exists. With no potential conflicts, proceeds without redundant confirmation. If there is a potential conflict, explains the affected issues, PRs, and components and waits for an additional explicit confirmation. An incomplete or failed assessment, including insufficient information in an active issue, also requires confirmation.
>
> **User, only if another confirmation is needed:** Proceed despite the conflicts you identified.
>
> **Architect:** Adds the repository's existing `active` label (Active) to the issue and verifies it. Immediately pushes the session branch and opens a draft PR with `WIP` in the title and `Closes #<issue-number>` in the description, then verifies the draft and closing issue reference before implementation edits. Implements the agreed scope, validates it, commits and pushes the final changes, updates the same PR, removes `WIP`, and marks it ready for review. Once the final remote branch, ready PR, title, and closing issue reference are verified, adds `status:review`, removes `active`, and verifies both changes without waiting for merge or issue closure. Review retains the work-in-progress slot for future scheduled pickup. It does not merge the PR.
>
> **Architect:** Shares the PR link and discusses **Unclear or underspecified requirements** and **Suggested additions** here in the interactive session. Asks one focused question at a time and waits for the user's answers rather than ending with a PR comment.
>
> **User:** Discusses an ambiguity or a suggested addition, or indicates that no further discussion is needed.
>
> **Architect:** Continues the discussion, then records its outcome in a supplementary retrospective PR comment. Optional additions remain proposals unless separately requested.

Interactive discussion is the primary intent: Architect preserves the interactive nature of the session through the retrospective. A PR comment is a record of that conversation, not its replacement. In a non-interactive run, Architect instead posts the retrospective directly on the PR and summarizes it in the final output without waiting for unavailable input.

The Active label tracks authorized implementation, not discussion or review. It is not applied during issue creation or while awaiting implementation authorization or conflict confirmation. Label changes preserve unrelated labels and reuse the existing lowercase `active` label. If PR publication or verification is blocked, the label remains; any label operation or verification failure must be reported explicitly.

The WIP draft PR makes authorized work visible before implementation edits, not before authorization or conflict checks. If the branch has no commits ahead of its target, Architect uses an empty bootstrap commit to open the draft without including unrelated changes. An existing PR for the same implementation is reused as a WIP draft rather than duplicated. A blocked draft creation or verification stops implementation; incomplete delivery keeps or restores the PR as a WIP draft where possible. The closing reference remains in the description so merging the ready PR closes the agreed issue. Keep `WIP` in the title while work is incomplete: PR validation automatically marks a draft without a `WIP` title token ready for review after its current head passes ([details](docs/reference.md#pull-request-review-gates)).

The conflict assessment excludes the current implementation issue and distinguishes its own PR from competing work. It considers affected components, shared contracts, dependencies, intended behavior, and structural changes, not just filenames. Having no open PRs does not bypass the active-issue check.

Material uncertainties must be clarified during the work, not left only for the final retrospective. If no ambiguities or useful additions were found, Architect says so explicitly rather than inventing discussion points.

The selection syntax and profile fields follow GitHub's [app customization guide](https://docs.github.com/en/copilot/how-tos/github-copilot-app/customize-github-copilot-app#using-custom-agents) and [custom-agent configuration reference](https://docs.github.com/en/copilot/reference/custom-agents-configuration). CLI invocation can also be checked with `copilot --help` and `copilot help commands`. Local smoke checks do not establish picker discovery or write permissions in every host; verify those in the intended session.
