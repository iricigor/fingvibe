# People and rooms

Use **People & rooms** to label who uses equipment and where it belongs.
FingVibe does not automatically discover a device's owner or room.

The **People** section has the same **Who is online** equipment strip as Overview,
above the management table. A full-width green row means at least one assigned
device responded in the latest applicable scan for the selected network and
subnet. Device icons identify the equipment; dim icons indicate no response or
unavailable evidence. **No response**, **Unknown**, **Evidence unavailable** and
**No assigned devices** remain distinct. Scan age and incomplete-scan context
describe the evidence; none of these states proves a person's presence or absence.
Rooms show device totals without online status.

The compact tables leave more entries visible. Hover a row or move keyboard
focus into it to reveal the pencil **Edit** and trash **Delete** buttons on its
right. Edit is twice the width of Delete, and both buttons have a small top and
bottom margin within the compact row. The name becomes bold to identify the
target; hovering or focusing Delete
also underlines and colors the name and device count a deeper red in either
theme (system colors in high contrast). Dark mode also deepens the target row's
background and subdues its green response tint to keep the red readable.
Delete still asks for confirmation.
Touch interaction keeps the action buttons visible.

## Create a person or room

1. Open **People & rooms**.
2. In the **People** or **Rooms** section, choose **Add person** or **Add room**.
3. Enter the full name.
4. Review the suggested short name.
5. Optionally choose an icon and enter notes.
6. Save the entry.

Short names contain one to three visible characters and must be unique within
People or within Rooms. For example, **Living Room** can use **LR**.
Editing a suggested short name stops its automatic updates.

### Choose a person icon

In the person editor, open **Icon** to browse faces and upper-body emoji
portraits. Search by name or profession, or use **People**, **Hair**,
**Professions** and **Fantasy**. **Existing icons** keeps the original
monochrome choices available.

**Include variants** starts off and shows one primary choice per portrait type.
Turn it on for the two predefined light/medium-light tone variants and, where
applicable, the four man/woman and tone combinations. There is no separate
skin-tone or hair selector. Changing the search, category or variant visibility
does not replace your current choice, even if it is outside the visible results.
Choose an icon to close the picker; save the person to persist it. Cancelling
the editor discards the change.

Both person and room pickers have a top-right **Close** (X) button. Close dismisses
only the picker, retains the selected icon and returns focus to the icon control;
it does not save or cancel the editor. Escape and clicking outside also dismiss
the picker.

The **Devices table** preview shows the selected icon beside the existing short
name at table scale. Surrounding sample cells and their backgrounds fade into
the dialog, including partially faded Last seen text. It is not a
live device or a last-seen observation. Devices keep the complete short name
beside the icon rather than overlapping letters on the face. Emoji artwork
depends on the installed Windows font. Newer emoji sequences are offered only
on compatible Windows versions; a saved newer icon remains retained, with a
generic display and an explanation in the editor on an older Windows version.

### Choose a room icon

Open **Icon** in the room editor for a searchable, categorized grid of 49
monochrome **Font Awesome Free** solid icons. Search by object or suggested room,
such as **Bed**, **master bedroom**, **lounge** or **laundry**. Each new choice
shows its icon name and a suggested room or area underneath. These suggestions
never rename or restrict your room; use any icon with your own Full name and
Short name. The **Devices table** preview uses your actual Short name.

Use **All**, **Living**, **Bedrooms**, **Kitchen**, **Bathroom** or **Other**.
Other combines work, hobbies, utility, equipment and outdoor icons. The original
eight Fluent choices join their matching categories, with their saved appearance
unchanged. Category buttons wrap when space is limited. The search and filters
stay visible while only the icon grid scrolls vertically.
Filtering retains your selection; choose an icon
and save to persist it, or cancel the editor to discard changes. Unavailable
saved IDs display a generic room icon and remain preserved until explicitly
replaced. Saved artwork appears in room lists, details, the Room map and Devices.
Room symbols follow the theme foreground, while people emoji remain colorful.

The bundled, unmodified Font Awesome Free 6.7.2 solid font is by
[Fonticons, Inc.](https://fontawesome.com/) and uses the SIL Open Font License
1.1. Its license and attribution ship beside the font in `Assets\Fonts`.
No Pro icons, double-bed/two-person additions or runtime icon downloads are used.

[![People & rooms page with shared search and short-name badges](../screenshots/manual/people.png)](../screenshots/manual/people.png)

*The person is a synthetic test entry, not a real user.
[Screenshot sources](screenshots.md).*

## Assign devices

From Devices:

1. Select the device.
2. Find **Assignments**.
3. Choose a **Person**.
4. Choose a **Room** if needed.
5. Check any save feedback.

Person and Room save independently when changed. Either can be **Unassigned**.
You can also open a person or room's details and choose **Assign devices**.

[![A sample person's details with Edit, Delete and an empty equipment Activity state](../screenshots/manual/person-details.png)](../screenshots/manual/person-details.png)

*This example has no assigned devices. The response count is not a presence
measurement for a person. [Screenshot sources](screenshots.md).*

[![A selected synthetic device with Person and Room labels in one combined column and its Last seen value](../screenshots/manual/assignments.png)](../screenshots/manual/assignments.png)

*Both UI labels refer to invented review entries. Response counts and Last seen
do not establish a person's presence. Open the wide image at full size.
[Screenshot sources](screenshots.md).*

Assignments normally need a valid six-byte MAC address.
They do not follow an IP address alone. Randomized or changing MACs can lose
the link; supported inferred virtual identities keep their own assignments.

A [linked device](device-details.md#link-two-records-as-one-device) has one
shared **Person** and **Room** for all of its MAC addresses; changing either on
any of its MAC addresses changes it for the linked device. Each MAC's own earlier
assignment is kept for a later Unlink. A linked device counts once in person and
room device counts, the Room map, their online counts and the person's equipment
Activity. A response from any eligible member counts the linked device once; if
no member responds, all eligible members must have a recorded nonresponse
before the equipment is counted as not responding. Missing member evidence stays
unknown rather than proving absence.

In a person's **Equipment activity** card, **Period** and **Hours per cell**
appear together before the scope, date and contributor explanations. Choose
Last 7 days, Last 30 days or 30 days by weekday and 1-4 hours per cell; changes
reload automatically. The controls stack when the window or enlarged text
needs more room. These are assigned-device observations, not a person's presence.

## View the Room map

Device names use up to two lines in either filter mode and the same emoji-capable
font as the Devices list, preserving saved Unicode names in the map and PNG export.
Below the device-type
icon, a small cross marks an offline device and a small question mark marks a
device with no local scan evidence. Online devices have no extra status icon.
The existing colors remain, but status does not depend on color alone. Hover
for the full name and status; screen readers also announce both.

Open **People & rooms**, then choose **View room map** just before **Add room**
in the **Rooms** heading, or choose **Room map** under **People & rooms** in the menu. You can
also open the same page from the **Room map** shortcut card in **Tools**. **Back** returns
to the page where you opened the map and names it, even after you visit a room
or device from the map.

[![Room map with three populated rooms, Home router as gateway, a highlighted linked Workstation and two unassigned devices](../screenshots/manual/room-map.png)](../screenshots/manual/room-map.png)

*Invented rooms and scan evidence. Home router is the synthetic gateway.
Workstation's Ethernet and Wi-Fi MACs count once; its highlight identifies
**This PC**. The connectors are conceptual, not discovered physical topology.
[Screenshot sources](screenshots.md).*

The map includes all saved rooms, their assigned devices, and a separate
**No room assigned** area. Empty saved rooms remain visible.
The compact header puts **Only online**, **Export PNG** and an **About the Room map**
information button together. Open the information hint for the conceptual-map
explanation. Network and device summaries share one line when space permits,
and stack when the window or text size needs more room. Horizontal scrolling
is used only when the viewport is narrower than the map's minimum width.
At the bottom of the map, the no-room area has two separate, equal-width
containers side by side, with Personal devices on the left and Non-personal
devices on the right. **Personal devices** have a saved Person
assignment; **Non-personal devices** do not. This grouping does not use the
inferred Personal usage category or imply physical presence. Each group shows
its visible count and explains empty or online-filtered states. **Only online**
hides offline/unknown tiles without moving the remaining tiles between groups
or changing their positions. An identified gateway keeps its separate root
treatment even when it has no saved room.

Room and device
sizes use bounded tiers, so counts do not turn into a proportional floor plan.
Crowded rooms can borrow a modest amount of unused width from neighboring rooms
to fit one more device column and reduce their height. Tiles keep their size,
neighbors retain their existing device-column capacity, and the map does not
become wider. If there is not enough spare width, the existing arrangement stays.
Sizing uses all saved devices, so **Only online** does not rearrange rooms.
Orthogonal lines connect each router or fallback room anchor to the root
gateway entry; the **No room assigned** area uses a dashed line. Additional
routers in the root room connect locally to the gateway. The selected
network's gateway identifies the root room and sits at its bottom-left, with
room connections entering from the left and a separate line going downward
to the Internet symbol. This PC and its saved room have
separate highlights when that evidence is available.
Connector bends are rounded to make the room relationships easier to follow.

**Online**, **Offline**, and **No local scan evidence** describe the latest
saved result for the selected network. They do not prove physical presence.
The Internet symbol and room arrangement describe organization and conceptual
connection, not discovered cable, Wi-Fi, mesh, or Internet topology.

Choose a device tile or room name to open its existing details page. The Back
action reads **Back to Room map** and returns to the same scroll and keyboard
focus position. If the saved membership changed while details were open,
FingVibe selects a valid nearby device or room instead. Completed scans and
assignment changes refresh the retained map without moving unchanged items.

**Only online** starts on and hides offline devices and devices without local
scan evidence while preserving the room layout. Because every shown device is
then online, tiles omit the repeated **Online** line and give long device names
a second line instead; the tooltip and screen-reader name still state the status.
Turn it off to show every
relevant device again. Use the Back action to return to **Rooms**, **Tools**, or
**Network health**, depending on where you opened the map. Narrow windows keep
normal-size device icons and allow horizontal and vertical
scrolling. With larger Windows text sizes, room headers and device tiles grow
taller so labels stay inside them.

### Export the Room map

Choose **Export PNG** above the **Only online** filter. The compact dialog takes a
snapshot of the selected network and its **Only online** filter. Its preview
includes the entire filtered map, including off-screen content and both no-room
groups, rather than a screenshot of the current viewport.

Choose **Standard (1x)** or **High (2x)** resolution and review the actual pixel
dimensions. Choose **Light** or **Dark** for the exported image independently of
the application theme. **Hide identifying labels** starts checked: room and
device names become neutral labels, and network identifiers and IP/MAC addresses
are omitted. Device types, statuses and assignment grouping remain visible, so
review the preview before sharing. Turning this option off includes the saved
names and network label; neither choice changes your saved data.

The image always includes the latest available observation time for the selected
network, with its time-zone offset, and the conceptual-map disclaimer. Without
local scan evidence, the time is explicitly unavailable; exporting does not
perform a scan or claim that old evidence is current.

Choose **Save PNG...** to select a destination. Cancelling leaves the dialog
available without saving. Rendering and encoding finish before a destination is
opened; a failed write preserves an existing destination file. Output is limited
to 8192 pixels on either side and 16 megapixels. If it is too large, choose
Standard or close the dialog and enable Only online, then export again.

## Find, edit, or delete

Use **Search people and rooms** to filter both sections at once. Open an entry to review its assigned
equipment. Reveal its pencil **Edit** or trash **Delete** button by hovering
the row or moving keyboard focus into it. These actions do not open the details page;
Edit lets you change the name, icon, or notes.
Delete always asks for confirmation first.

Each section keeps its count and Add action visible when empty or when nothing
matches the search. If saved inventory cannot be loaded, the error remains
visible and both Add actions are disabled until the data is available.

Deleting a person clears that person's device assignments.
Deleting a room clears only that room's assignments.
Neither action deletes devices or scan history.

The Devices table can show short Person and Room labels.
Their tooltips give the full names. Filters and search also match full names.

## Interpret counts

**Responding devices** counts assigned devices that responded in the displayed
local scan. It does not show whether a person is home, a room is occupied, or a
device is continuously connected.

Your entries and assignments are saved locally.
If a load or save fails, read the error before making further changes.
See [Saved data](data.md).
