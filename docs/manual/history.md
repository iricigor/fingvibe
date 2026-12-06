# History and usage categories

FingVibe saves scan evidence. Evidence describes what a scan observed, not
uninterrupted device availability or human presence.

## First seen, last seen, and last observed

Open a device's details. The **Overview** tab shows an **Observation summary**;
the **History** tab holds Activity and **Scan observations**.
The summary uses the selected Windows network identity and subnet.

| Value | Meaning |
| --- | --- |
| First seen | Earliest suitable saved local presence observation. |
| Last seen | Latest suitable saved local presence observation. Missing responses do not advance it. |
| Last recorded state: Responded/Scanned, no response | The result in the relevant recorded scan, not live status or proof of absence. |
| Latest recorded run started (in Details) | The first recorded scan in the latest sequence of that state. Gaps between scans are not continuous evidence. |

Times use local-calendar Today/Yesterday/day labels with time. Details preserve
full timestamps, UTC offsets and scope. A restart preserves history but does not make it current.
Imported Fing times do not create local presence or invented scan rows.

Changing networks does not substitute another network's history.
An unavailable value may mean the selected context has no suitable evidence.
The [Devices Last seen column](devices.md#last-seen) uses the same scope.

## Activity and scan observations

Select **History** to load Activity automatically. Choose a period and 1-4
**Hours per square**. Scans on N of 7/30 days counts dates with eligible evidence;
gaps stay unknown even when less than a full window is available.
Green/R indicates a response, amber/minus a scan with no response, a muted `?` no
scan data, and dim dots later today. Select a square for details, or navigate
with arrow keys. Narrow grids scroll horizontally without dropping hours.
Weekday counts keep their applicable-date denominator; a small trailing `?`
marks unknown dates. Skipped DST hours show `N/A`.
There is no normal Refresh button; failed loads offer **Retry**.

[![Device History tab with synthetic response and nonresponse squares among unknown hours](../screenshots/manual/device-history.png)](../screenshots/manual/device-history.png)

*A controlled history fixture, not measured availability. Unknown hours remain
unknown; green and amber squares describe recorded sample evidence.
[Screenshot sources](screenshots.md).*

For a linked device, one Activity column combines the current member MACs:
any eligible response wins; otherwise all eligible members must have a recorded
nonresponse for **no response**. If one member is unknown and none responded,
the result remains unknown. Members never observed on the selected network do
not contribute. The combination includes each current member's history from
before the link.

Network Activity and a person's equipment Activity count that linked column
once. Changing current membership changes later queries without rewriting saved
MAC evidence. If a link is later removed, each MAC returns to independent
analytics; the remaining linked device stops including the detached MAC.

The newest-first **Scan observations** list below retains paging. Each row's
accessible description and tooltip preserve its exact local timestamp and offset.
Saved scans are not continuous live status.

[![Completed Scan Observations table with five synthetic response and nonresponse records](../screenshots/manual/scan-observations.png)](../screenshots/manual/scan-observations.png)

*Five fixed historical test observations. Their timestamps and outcomes are
illustrative, not a live device history. [Screenshot sources](screenshots.md).*

## Usage categories

The **Usage category** column can show:

An explicit manual category takes precedence. Otherwise, a device assigned
to a Person is **Personal**, regardless of its scan response rate or available
history. Removing the Person assignment restores scan-based classification.
A Room assignment alone does not imply Personal.

| Category | Automatic rule |
| --- | --- |
| Permanent | The device responded in at least 80% of eligible scans. |
| Guest | The device responded in at most 10% of eligible scans. |
| Personal | Assigned to a Person; otherwise, overnight/weekend response is at least 60% and at least 20 percentage points above weekday daytime, with evidence in both groups. |
| Unclassified | No eligible evidence, or none of the other rules applies. |

For devices without a Person assignment, scan rules run in the order
Permanent, Guest, Personal, then Unclassified. They use today and the previous six local dates on
the selected network, bounded by the device's first reliable sighting.
Overnight is 18:00-06:00; weekends also belong to that comparison group.
For a linked device, the same rules use the combined member responses above and
one shared category. A saved shared override still takes precedence.

**Limited evidence** means the result is based on too few dates or scans to
meet the app's evidence thresholds. The category may still appear.
For example, 12 responses out of 14 eligible scans can suggest Permanent,
but with limited evidence.

In Devices, the category stays on one line. A small information indicator
provides the provisional estimate's explanation; a pin identifies a manual
override. Hover or use keyboard focus and Enter/Space to read the counts and
observation period. Unclassified is muted, while loading and unavailable
evidence remain distinguishable. See [the Devices column](devices.md#usage-category).

Incomplete scans, imported totals, unknown gaps, and unrelated networks do not
become nonresponses. The time of day you scan affects the recommendation.
**Guest does not prove a visitor, and Personal does not prove ownership.**

## Set a category yourself

1. Open the device's details.
2. Find **Usage category**, beside Observation summary, and choose **Edit**.
3. Choose the category you want.
4. Choose **Save category**.
5. Use **Cancel** to discard an unsaved category change.

Choose **Automatic** and save to remove your override.
The recommendation, counts, scope and **Refresh usage evidence** remain in
**Evidence and limitations** for comparison. Read mode hides the picker and
Save/Cancel controls; failed saves retain the editor and draft.
Assignment-based Personal is identified separately from the scan recommendation.
Limited scan evidence does not make an assignment-based category provisional;
scan loading and errors remain visible in the evidence explanation.

This save is independent of Person and Room, which save when changed.
A save error retains the category draft.
If another app instance changed the data, **Reload saved category** discards
the draft and loads the saved value before you try again.
