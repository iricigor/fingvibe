# Understand device results

Devices is a **persistent inventory**: a saved list of known devices.
It includes local observations and devices imported from Fing.
Unused IP addresses do not become device records.

## Device status

| Status | Meaning |
| --- | --- |
| Online | The device responded to ping, fresh ARP, or a validated mDNS/SSDP reply from its own address in its latest applicable scan evidence, including saved results. |
| Offline | A previously observed device did not respond in a later successful scan of the same identified network and subnet. |
| Unknown | No suitable local scan status is available. Restart alone does not make a known status Unknown. |
| Fing Only | The imported MAC address has never been observed in a local FingVibe scan. |
| Checking… | Shown during a scan's background phase for a saved device on the scanned network that has not answered yet. Its saved Online or Offline status is unchanged and still used by the status filters. |

**Offline is not proof of power-off.** A device may be sleeping, blocking probes,
or outside the scan's reachable network. After restart, saved Online/Offline
statuses remain available, with their evidence age. Starting a scan retains
unresolved statuses; fresh responders become Online, but only full successful
completion can make nonresponders Offline on that same network. Cancellation
or failure retains prior statuses and committed positive results.
Online is scan-relative, not proof of continuous live presence.

At startup, Online badges from a complete saved scan keep their normal color
until the scan is twice the configured scheduled-scan interval old (two hours
with the default one-hour interval). This uses the configured interval even
when scheduling is off. Older Online evidence stays muted; recent saved
evidence does not enable live device probes or restore response-time bars.
This freshness decision is made at startup, not continuously while the app runs.

For an old saved scan, the Scan LAN tooltip asks for a fresh scan and shows the
age rounded to one largest unit, such as "9 hours ago", during the first minute.
The button pulses in the primary color for three seconds at 15, 30 and 45 seconds
after startup. Starting a scan stops the reminder; after one minute it ends
automatically. Reduced-motion and high-contrast settings suppress the pulse,
but retain the tooltip.

Color supports the status text. Green, gray, or amber alone is not the meaning.
The totals describe the whole inventory, even when filters hide some rows.

## Search and filter

1. Enter a name, address, vendor, or other displayed information in **Search devices**.
2. Open **Status** to choose one or more statuses.
3. Choose the funnel icon to show more filters.
4. Select values in **Type**, **OS**, **Vendor**, **Person**,
   **Room**, **Ports**, or **Usage**.
5. Choose **Clear filters** beside the funnel to remove all restrictions.

Selecting several values within one category means "any of these."
Different categories combine: a device must match each selected category and
the search text. An empty selection means no restriction.

Unrestricted filter labels are quieter; a restricted filter uses normal-contrast
text and shows its selected values. The background and border stay the same,
and quieter filters remain interactive. Type, OS and Usage are short button
titles only: accessible names, full-value tooltips and table headings retain the
full category names.

Status dropdown choices supplement their labels and checkboxes with colored
dots: green Online, slate-gray Offline, amber Unknown and blue Fing Only. The status
totals above the table use the same dot colors, and a restricted **Status**
button shows one dot per selected status beside its label. High contrast uses
system colors while retaining labels and checkbox selection cues. Device-row
badges keep their existing colors and text.

Lists with more than eight choices, such as **Type**, and **Vendor**, **Person**
or **Room** once they grow, start with a search box. Searching only hides
choices that do not match; checked values stay selected even while hidden, and
**No ... matches this search** appears when nothing matches. Each opening starts
with the full list. Short lists such as **Status**, **OS** and **Usage** have no
search box.

For example, select **Online**, a room, and **With open ports** to see responding
devices in that room with observed services. **Unassigned** finds devices with
no person or room. **Unknown** type or OS finds devices without that classification.

Broad type filters also include their subtypes: Computer includes laptops,
desktops, servers and single-board computers; Router / access point includes
the new networking types; Media device includes TVs, streaming players and
speakers; Printer includes multifunction printers; Smart / IoT device includes
the appliance, smart-home and sensor types. Choose an individual subtype for
an exact match. Activity's type filter uses the same rules. Icon choices do
not affect classification or filtering.

Hiding the second filter row does **not** clear it. The funnel count shows active
secondary categories. Status is remembered after restart; search and the other
categories are not.

The **Any known ...** choice (for example **Any known type**, **Any identified
vendor**, **Any assigned person** or **Any classified usage**) means any known
value, not every value; a restricted button summarizes it as **Any known**,
**Any identified**, **Any assigned** or **Any classified**.
It appears immediately after
Unknown, Unassigned or Unclassified when that dropdown offers at least two
known choices. Selecting it replaces individual choices; selecting an
individual choice replaces it. Clearing the category still includes everything.
For Person/Room, it means assigned; for Usage category, it excludes
Unclassified. For Vendor, it includes identified manufacturers and excludes
both Unknown and Randomized MAC. The threshold counts dropdown choices, not
devices. An active Any known filter keeps its meaning when new values appear.
**Status** has no Any known choice because it has only four values; check the
statuses you want instead. A Status filter saved with the earlier Any known
status choice reopens as **Online**, **Offline** and **Fing Only**.

[![Nine synthetic devices with varied types, service-discovery indicators and a collapsed two-NIC Workstation](../screenshots/manual/devices.png)](../screenshots/manual/devices.png)

*Eight device types, with no active filters. Workstation explicitly links Ethernet
and Wi-Fi MACs; its chevron is collapsed. The speaker and bridge show service
discovery (SD) indicators and `--`, not invented ping latency.
These are synthetic examples, not real response measurements. The selected
loopback target differs from the saved sample subnet.
[Screenshot sources](screenshots.md).*

## Usage category

The category uses one line. A small pin marks a manual override; an information
indicator marks a limited automatic estimate or unavailable evidence.
Unclassified is visually quieter, not a confirmed category or an error.
Hover for an explanation, or focus the category button and press Enter/Space
to open its details. They include the source, reason, eligible scan counts,
observation period and missing evidence. Loading and Unavailable remain explicit;
no eligible scans never produces a made-up percentage.

The column does not add a second row of repeated source text or change the
classification rules. See [History and usage categories](history.md#usage-categories)
for the rules and manual overrides.

## Sort and resize

Choose a column heading to sort ascending. Choose it again to reverse the order.
The **Name** heading has four states. Choose it repeatedly to cycle through
ascending and descending order ignoring emojis, then ascending and descending
order by the full name, and then start again. A small **Aa** beside the arrow
means emojis are ignored for sorting; the heading tooltip describes the current
order. Device names always keep their emojis on screen.
Combined columns keep separate heading actions for their fields.
Person and Room sort by full name, not by the short label.
When combined, their values share one line: Person on the left and Room on
the right. Missing assignments are omitted; a single dash means both are
unassigned. Hover or keyboard preview retains the full assignment names.

Drag a column boundary to resize it. Use
[Settings](settings.md#choose-device-columns) to show, hide, or combine columns.
**Name** and **IP address** always remain visible.
The final visible column keeps a right-edge separator and resize handle.
Space beyond it is unused table space, not an automatically enlarged column.

## Response times and service icons

Response time is the measured ping delay in milliseconds (**ms**).
A smaller value means that ping returned faster, not that the device's internet
connection is faster. The response bars share one scale for the displayed scan.
Filtering does not change that scale.

Service icons represent observed ports, such as a web or file-sharing service.
Hover over an icon for the port number and name.
An open port is **not a security verdict**. It does not prove a service is safe,
unsafe, or running a particular operating system.

## Service discovery responders

Some devices ignore ping and ARP but announce services through mDNS/DNS-SD or
SSDP/UPnP. A fresh, valid reply sent by the device's own address during the
current scan also makes that device **Online**; there is no separate status.

- **Response** shows `--` because no ping time was measured.
- The name stays your saved name first, then the actual advertised host name,
  then the IP address. Service names and roles never replace names.
- **MAC unavailable** means the device answered without a usable MAC address.
  It stays visible for that scan but is not saved as equipment, matched by IP
  address, or given an invented MAC.
- In **Open ports**, verified ports stay on the left. A right-aligned
  service-discovery icon appears only for advertisements from the latest scan.
  Hover over or focus it for the advertised services and observation time;
  select it to open **Service discovery** in Device Details.

Stale, expired (goodbye), malformed, unrelated, or out-of-network announcements
never make a device Online. An address that is only mentioned in another
device's announcement is not treated as a responder.

## Last seen

**Last seen** shows the latest local presence evidence for the selected network.
**Online** in that column describes the displayed scan.
A relative age, such as `2 h ago`, describes saved evidence.

**Never** means an imported-only device has not been seen by a local scan.
**Unavailable** means suitable evidence is missing or cannot be read.
Hover or focus the value to see its exact time or explanation.
Age text refreshes while Devices is open; it does not run another scan.

## Possible matching MAC addresses

A small pale-yellow link icon at the right of a device's name means another
record on the same network may be the same physical device, for example a
laptop's Ethernet and Wi-Fi adapters. The icon has an accessible name and the
same explanation for keyboard users; its meaning does not depend on color.

Hover over or focus the icon to see up to three counterparts with their reasons,
such as *Possible matching MAC address: Rey (192.168.0.114). Same discovered
name.* Click it, or press Enter or Space while it has focus, to open that row's
Device Details with **Merge MAC addresses** expanded and in view
([review, decline or link](device-details.md#merge-mac-addresses)).

FingVibe suggests a match only for this evidence, strongest first:

1. **This PC's network adapters:** both MACs belong to this computer's Ethernet
   or Wi-Fi adapters, read locally without network traffic.
2. **Same device ID:** both records reported the same UPnP device UUID, or the
   same mDNS device ID of the same kind.
3. **Same name:** a current name matches. Network host names (mDNS, NetBIOS,
   reverse DNS and Fing hostnames) compare by the part before the first dot, so
   `REY`, `rey.local` and `rey.fritz.box` match but `rey-2` does not. Other
   names, such as names typed in FingVibe or Fing and SSDP friendly names,
   compare in full, ignoring case and surrounding spaces. Reported names count
   only from the most recent scan that reported a name.

Names are ignored when empty, when they contain the record's IP address or its
MAC (or its last three MAC bytes), or when they are common defaults: `iPhone`,
`iPad`, `Android`, `Galaxy`, `localhost`, `raspberrypi`, `Chromecast`, `ESP`,
`espressif` and `Unknown`. Names do not match when both records have a clearly
known, different type, unless one is a computer or smart device; a
**(likely)** type never blocks a match.

Only records seen locally on the same identified network are compared. Fing Only
records, virtual devices and the MAC records they group are never suggested.
MAC prefix, adapter vendor, nearby IP addresses, open ports, response times and a
shared Person or Room are never evidence, and no confidence score is shown.
A suggestion is not proof of one physical device.

A [linked device](#linked-devices) is suggested as one device: its row shows the
icon when another record matches any of its MAC addresses through that MAC
address's own evidence, and the other record lists it once. The shared name and
identification chosen when linking are not evidence, and MAC addresses of the
same linked device are never suggested to each other.

## Private and virtual devices

**Randomized MAC** is the display label for a locally administered MAC address.
It is not a known manufacturer and does not prove random generation or rotation:
the address may also have been assigned manually. Its explanation states this
limitation.

**Unknown** means FingVibe has not identified the manufacturer. This also covers
a raw IEEE registry entry of **Private**; the explanation preserves that
distinction without claiming that other information cannot identify the device.
Saved manufacturer corrections and imported brands still take precedence.

A multiple-PC icon can mark a **virtual device**: FingVibe's inferred identity
for certain sparse private-prefix observations across changing MAC addresses.
It does not mean a virtual machine. The association is an estimate, not proof
that several observations belong to one physical device.

When the row represents more than one saved MAC address, its chevron expands up
to three earlier addresses. Each line keeps that MAC's own IP address,
manufacturer, status and Last seen evidence. Additional addresses are
summarized; the complete history remains in Device Details. The chevron alone
changes expansion; choosing the rest of the row still opens Device Details.
The chevron starts 4 DIP inside the row and has a compact 16-DIP leading column
with no extra gap before the type icon. This column is left blank on ordinary rows, so
device-type icons stay aligned whether rows are collapsed or expanded.

Search can reveal an earlier MAC or IP address that is outside the three-line
preview. The matching row expands while the search is active, then returns to
its previous state when the search is cleared. Expansion also remains in
memory while sorting, filtering, scanning or moving between pages, and starts
collapsed when FingVibe restarts. Use Right Arrow or Left Arrow on a focused
row to expand or collapse it.

See [Device details](device-details.md#virtual-device-details).

[![An expanded virtual identity showing earlier MAC addresses with their own status](../screenshots/manual/virtual-device.png)](../screenshots/manual/virtual-device.png)

*Invented identity/history fixture, not a proven physical-device association.
[Screenshot sources](screenshots.md).*

## Linked devices

A [linked device](device-details.md#link-two-records-as-one-device) appears as
one row with its shared name, type, OS, Person, Room and usage category and its
own device-type icon. Its IP address, MAC address, adapter vendor, response time
and ports all come from one **representative** MAC address on the selected
network, never a mix of several MACs:

- The representative stays the same while it responds on that network.
- Otherwise a responding member is shown, or, if none responds, the member most
  recently seen there (an exact tie goes to the lower MAC address).
- Each network remembers its representative across scans and restarts, so
  another network may show a different member. Members never seen on a network
  don't affect the row there.

The chevron lists up to three other members as **Linked MAC address** lines,
responding members first, then the most recently seen; further members are
summarized as *+N more MAC addresses · full list in Device Details*. Search
finds the row by any member's MAC address or any IP address a member was seen
at, expanding it while the search is active.

The row is **Online** when any member responded in the selected network's
latest scan, and **Last seen** is the latest of its members on that network. It
counts once in the Devices totals, *Showing N devices*, Overview, the header's
online count, People & Rooms and the Room map. A member MAC seen locally for the
first time is not announced as a newly discovered device. Activity, Network
Activity, Person equipment and automatic usage evidence also count the linked
device once. They combine each current member's eligible history, including
evidence from before the link.
