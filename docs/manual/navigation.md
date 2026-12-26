# Find your way around

The **FingVibe** name and **LAN scanner** stay at the top of the window, above
the menu and the page. Each page sits on its own rounded surface beside the menu.
The faint network artwork continues behind the title bar on the right and shows
through the translucent main page surface. A small gap and soft fade keep it
away from the window's top edge. Separated,
downward-fading wedges at the top left follow the selected appearance color,
including custom colors. Both are decoration only and are hidden in Windows high
contrast. The artwork also hides in narrow windows; choosing **None** for the
header image removes the image without removing the color shading.

The left menu switches pages. **Scan LAN** and the network-status circle are in
the title bar on every page. The arrow beside Scan LAN opens the network picker
and scan freshness/scheduling information. Changing pages does not start a scan.
Page icons, titles and Back actions stay fixed while the page body scrolls.

| Page | What it is for |
| --- | --- |
| <span aria-hidden="true">:material-view-dashboard-outline:</span> Overview | See your internet connection, selected-LAN evidence, unlabeled responders and completed download tests. |
| <span aria-hidden="true">:material-lan:</span> Network | See local addressing, network size, and available public-IP/provider details. |
| <span aria-hidden="true">:material-devices:</span> Devices | Browse the persistent device inventory and start a LAN scan. |
| <span aria-hidden="true">:material-account-group:</span> People & rooms | Create rooms and people, manage equipment assignments, and open the Room map. |
| <span aria-hidden="true">:material-tools:</span> Tools | Open import, SQL reports, speed test, database backups and route map, plus shortcuts to Room map, Network health and Service status. |
| <span aria-hidden="true">:material-cog-outline:</span> Settings | Change appearance, device-table options and background activity; open About and updates. |

These manual icons are visual hints, not exact copies of every Windows glyph.
The text labels remain the instructions.

## Tools

**Tools** follows **People & rooms** in the menu; **Settings** stays at the
bottom. While Tools or one of its tools is open, the menu lists the five tools
beneath it, so you can switch tools directly. The list hides again when you open
another page. When the menu is an icon rail, choose the Tools icon to show the
same list as a pop-up menu. Menu sub-items use slightly shorter rows than the
main items, so each group stays compact.

Under **Tools**, tool cards fill two equal-width columns, read left to right:
**SQL editor** and **Import from Fing**, then **Speed test** and
**Database backups**, then **Route map**. A separator follows, then shortcut
cards under **Pages in other sections**: **Room map** and
**Network health**, then **Service status**. The shortcuts open those pages in
their own menu sections. Scroll down in a small window to reach later cards.
Keyboard focus follows that same order.

**Room map** is a menu sub-item of **People & rooms**. You can also open it
from the **View room map** link above Rooms on **People & rooms** or the Tools
shortcut card. Its Back action names the page where you opened it: **Rooms** or
**Tools**. It keeps that
destination after a visit to device or room details.

**Network** lists **Health**, **Activity** and **Service status** as menu
sub-items.

## Overview

Overview remains the default start page. Its equal-width columns stack in narrow
windows and follow your saved appearance and Windows high contrast.

The Internet card shows the available public IP (with **Copy public IP**),
provider logo/name and **approximate IP location**, not your precise location.
**View Network** opens full connection details; Overview sends no new probes.

LAN statistics describe the selected **identified network and subnet**, using
the latest applicable scan, not a live monitor or all-network inventory.
Linked devices and supported private-address groups count once; imported-only
devices are excluded. Scan age, partial/error and different-target notices matter.
Retained Online/Offline/Unknown statuses are last-known evidence, not fresh
responses. No response does not prove equipment is powered off.
If saved scan history cannot be read, Overview reports the error and marks its
LAN evidence unavailable rather than displaying partial counts or an all-done state.

**Unassigned devices** counts last-scan responders with neither a person nor a
room assignment that you haven't marked **Recognized**. A custom name alone
doesn't clear review. Responders without a MAC still need review but cannot
receive saved assignments or recognition.
Unlabeled devices appear in a compact table with **Device**, **First seen**
and **Vendor** columns. **Online in last scan** is shown once above the table.
Device shows a meaningful name followed by its IP from the selected network's
last scan, or only that IP for placeholders, default names and generated private
identities. It never substitutes an address from another network's newer scan.
Rows sort by first-seen timestamp, newest first, with unknown ages last.
Column widths automatically follow the displayed text and available card width;
there are no user-controlled resize handles.
First-seen ages are network-scoped; vendor may be Randomized MAC or Unknown.
Long cells use an ellipsis; hover over a row to read its full details.
The preview is limited to the combined height of the network summary and LAN
statistics cards, including when the cards stack in narrow windows. Only complete
rows that fit are shown. When more devices remain, **Show more...** at the bottom
opens **Devices → Know your devices**, just like **Review N devices**; it does
not expand the card. Select a preview row to open that device in the detail
pane. The count matches **Seen in last scan** in the review queue.
This is last-scan evidence, not continuous live presence.

**Know your devices** reviews the selected network's devices seen in the last
30 days. Expand a queue section to see the **Device**, **First seen**, and
**Vendor** columns. Choose a row to see its address and sightings in the
detail pane. Hover over the name or tab to its actions to copy it or, for a
device with a saved identity, edit it in place. Renaming does not change its
review status. You can also assign a person or room, mark it as recognized
without an assignment, or skip it without changing anything. Collapsing a
section keeps the current device selected.
**Recognized, unassigned** is separate from devices that still need review;
select **Clear recognition** there to put a device back in the queue.
**All accounted for** requires a complete applicable scan with responders no
older than two hours and no unresolved devices in the review window. It does
not verify identity or network safety.

**Who is online** uses saved person icons, short-name badges and names. Counts
describe their assigned equipment responding in this scan, **not human
presence**. Soft green shading marks people with responding equipment; soft red
shading marks known nonresponders after a complete applicable scan. Missing
evidence or no assigned equipment stays neutral. Shading is disabled in high
contrast; checks, crosses, question marks and accessible descriptions retain
the distinction without color alone.
Assigned devices appear as their existing device icons: full color for last-scan
responders, pale for nonresponders or unavailable evidence. Hover for the device
name, type and evidence state. Icons wrap without dropping assigned devices.
Open a person for existing Person details. Entries fit available width and wrap
when needed.

Download shows the latest saved completed test and up to three real results,
oldest to newest, with evenly spaced dots regardless of elapsed time. The wavy
curve is decorative, not continuously measured bandwidth. Fewer tests show only
available values, rounded to integer Mbps, with a shaded curve extending before
and after the actual dots. Missing results and storage errors stay explicit.
**Test speed again** (or **Test internet speed** before the first result) opens
the manual speed test, with startup disclosure unless you explicitly chose
**Don't show again**. Older versions did not save completed test results.

The public-IP copy button appears on hover or keyboard focus.
The footer's equal-width icon buttons open Network, Devices, People & rooms
and Room map; they stack on narrow windows. About/version details remain in
**Settings > About FingVibe & updates**, the title and build ribbon.

## Network

[![Network page with sample local and public addresses and a subnet explanation](../screenshots/manual/network.png)](../screenshots/manual/network.png)

*The public address, provider, location, and loopback network are safe examples,
not measurements of the user's connection. [Screenshot sources](screenshots.md).*

The **Machine IPv4 address** is this PC's address on the selected network.
The **Gateway** is the router address the network reports, or *Unavailable*.
The **LAN address** includes the subnet prefix, such as `/24`.
The **Public IP address** is the address internet services see.
**Connection details** groups these values into **Local network** and
**Internet** columns (stacked in a narrow window); each available value has a
copy button. **Subnet details** and **Data sources and privacy** are collapsed
by default; the subnet header still shows its scope, prefix and address count.

While Network or one of its subpages is open, three subordinate menu entries
appear in this order: **Health**, **Activity**, then **Service status**. In the
icon rail, choose the Network icon to open the same destinations in a pop-up
menu. The Network overview shows a card for each, side by side in the same
order (stacked in a narrow window): monitoring state, an activity link, and the
latest provider-report summary.

**Activity** contains the device-activity history grid, period and room/type/category
filters, hour grouping, refresh and scan-evidence details for the selected network.
**Health** opens the existing **Network health** page with monitoring, incidents and manual diagnostics; it is
no longer listed under Tools. **Service status** opens the provider-report page.
All three return to **Network**.

Public-IP, provider, and approximate location information needs internet access.
It can be unavailable while LAN scanning still works. The reported location is
not a precise physical location. See [Privacy](privacy.md).

The scanner accepts at most **65,534 usable addresses** in a target.
A larger network-size explanation does not remove that safety limit.

## Resize the menu

Drag the menu's right edge to change its width. A narrow menu becomes an icon
rail. Select **«** beside **Navigation** to collapse it, and the menu button to
reopen the labels. Wide-window width and collapse
choices are remembered; automatic changes for a small window are not.

You can focus the divider and use **Left/Right** arrow keys.
Hold **Shift** for larger steps. Small windows may show an overlay menu.

## Return and use the keyboard

Device details normally has a **Devices** return action. Device or room details
opened from the Room map return to **Room map** instead. Individual Tools pages
normally return to **Tools**; Service status returns to **Network**, even when
opened from its Tools shortcut.
These return to the relevant page; they do not save an
unfinished draft unless the page explicitly says so.

About has a **Settings** return action that restores focus to its Settings row.
These single-line arrow-and-destination buttons stay at the left of the page
header, before the page, device, person or room icon and title. They are quiet,
borderless controls until hovered or pressed, with a visible keyboard-focus cue.
The Device details tab group matches their height; narrow windows or enlarged
Windows text can move the tabs below the header. Tooltips and accessible names
say **Back to** the visible destination.

Use **Tab** to move through controls, and **Enter** or **Space** to activate the
focused control. Checkboxes expose their selected state. Tooltips and accessible
names provide full values when table text is shortened.

## Check for updates

Open **Settings > About FingVibe & updates**. Official stable builds check the
latest published stable GitHub release at startup, then ten minutes
after each completed check while FingVibe remains open. **Check for updates** uses
the same check and resets the next deadline to ten minutes after completion,
including on failure. GitHub rate-limit delays take precedence. Checking never
installs, closes FingVibe, or interrupts scanning with a popup. When a verified
installed copy confirms a newer stable release on an unmetered connection,
FingVibe may silently download and stage its Setup. Metered or unknown-cost
connections, portable copies, and non-release builds never background-download.

About distinguishes not checked, checking, current, newer version and failed
detection. A confirmed newer version shows small orange circles on **Settings**
and its **About** row, together with accessible and visible update text. Visiting
About does not clear them. A failed later check keeps the **Last confirmed**
version/time alongside the latest failure; only a successful no-newer result clears
the indicators. Development, PR and Test builds do not check or install updates:
their manual stable-release link warns that their versions are not comparable.

For a verified per-user installation, About and the Settings About card offer
**Download update** until a verified Setup is ready. Downloading shows progress
and **Cancel download**, and does not close FingVibe. Background downloads use
the same verified package rather than starting duplicate work.
Once ready, **Restart & update** explicitly authorizes revalidating the file,
closing FingVibe, installing and reopening. No redundant timing/confirmation
popup appears; Windows security prompts may still require attention.
In About, its split-button arrow offers **Install when I close**. That choice
persists the confirmed version and verified installer, hides the availability
dots, and changes the menu choice to **Cancel scheduled update**. The primary
action stays **Restart & update**. A missing or invalid file leaves the schedule
pending rather than running Setup.
The next completed normal close that has a verified file starts the close-first updater
with relaunch disabled, so FingVibe remains closed after installation. Cancelled
closes, in-progress downloads without a verified file, crashes, forced termination
and Windows shutdown do not install. The schedule survives app restarts and moves
to a newer confirmed version. The next launch reports its install outcome through
the same About result display.

The existing verification requires a matching per-user registration, current
directory, installed version and installer ownership. Otherwise **Download
portable ZIP** uses the manual replacement path; an uncertain
or portable copy is never silently converted into an installation. Missing assets
lead to the release page instead. Downloads reject incomplete/changed files.
Background and foreground Setup files for installed copies use
`%LOCALAPPDATA%\FingVibe\Updates\v<version>` and are re-hashed before reuse after
restart, so a scheduled update is not downloaded again merely because FingVibe
restarted. Portable ZIP downloads retain unique temporary folders; old version and
temporary folders are cleaned up, and all downloaded executables retain Internet
security markings. A download failure
popup links to GitHub Releases.

When an update is available, a collapsed **What's new in X.Y.Z** expander below
the update action shows that release's notes from the same GitHub response the
check already fetched; no extra request is made. The notes are plain text with
headings, bullets and paragraphs. Links and images become plain text; HTML tags
and embedded content are removed. The displayed notes cannot open a browser or
load remote content. Long notes
end with **View full notes on GitHub**. If a release has no readable notes,
**View release notes on GitHub** appears instead; checking and installing are
unaffected. Expanded notes scroll with the page.

**Technical update details** is collapsed by default and contains exact check times,
deployment, staging and helper diagnostics. Background download failures appear
only here and are retried at the next qualifying check. The main Updates card
keeps one version/status
sentence and a relative **Last checked** value; failures and Windows security
warnings stay visible outside the expander.

After FingVibe reopens, About reads the saved update attempt/outcome record and
labels it as a dated, dismissible **Previous update**, separate from the current check:
it reports **Updated to X.Y.Z** only when the running installation matches the
recorded target, including a successful install-on-close without automatic
reopening. A verified installation whose automatic reopening failed is reported
separately from failed installation. Otherwise it reports the failure and recovery path. Launching
Setup alone does not prove installation completed.

Downloading and the explicitly labeled restart action are separate; an already
staged update needs only **Restart & update**. SmartScreen, Defender, UAC,
organization policy or cancellation may still require
attention; no protection is bypassed. The originating process identity, expected
version, installer identity and observed install/relaunch outcome are recorded under
`%LOCALAPPDATA%\FingVibe\Updates` so a later launch can distinguish an accepted
request or process launch from a completed installation. A setup or relaunch
failure is explicit and leaves the record for recovery; saved user data is
preserved. A helper-launch failure keeps FingVibe open and shows a failure
popup with only **OK**.
For ZIP updates, close FingVibe and replace your portable application files
manually, keeping your saved data; FingVibe does not unpack or overwrite them.
