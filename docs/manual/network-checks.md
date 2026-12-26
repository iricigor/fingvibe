# Network health

Use **Network > Health** to run connection checks manually. The
**Open network health** link in the Network page's **Health** card opens the
same page. Opening the page does not send diagnostic probes.

The quiet status beside the page title shows **Background checks on** alongside
the current health verdict (for example **Healthy**). Paused checks are labelled
**Background checks paused**. With monitoring off,
it shows **Monitoring off**: no background checks run, so FingVibe shows no
current health result instead of implying that the network is healthy.
Use the switch in the **Background monitoring** section to turn checks on or off. That section
explains what monitoring does: while FingVibe is open it pings the router,
`1.1.1.1` and `8.8.8.8` and tests DNS every minute, and saves confirmed problems
to **Incident history**. This is the same saved setting as **Monitor network
health** under **Settings > Background activity**
([Scheduled scans and monitoring](scheduled-scans.md)).

The diagram and status summary come first, followed by **Last run
results**, **Traceroute** and **Incident history**. Expand these sections for
details. **Background monitoring** shows the current verdict and last check;
expand **Latest monitoring check** for raw observations or **About background
checks** for an explanation. Adapter and optional WAN controls are under
**Diagnostic setup**. Interpretation and privacy notes are grouped under
**About these diagnostics**.

For the same selected network, the diagram uses the latest current monitoring
results and the same verdict as the header. High latency and pending recovery
stay highlighted even when a ping responds; one successful manual run cannot
clear a confirmed monitoring incident. Failed raw monitoring checks also
shorten its cadence to eight seconds without themselves proving an outage.
Manual-only checkpoints remain from the
last diagnostic run. Unanswered or errored manual checkpoints are retried eight
seconds after a check completes while this page stays open, without repeating
the traceroute or selecting another peer. **Stop retries**, Cancel, navigation,
context changes and closing the window stop those retries. Other network work
delays a retry rather than overlapping it; background monitoring remains
controlled by its own switch.

The mouse wheel scrolls the page over the diagram and page heading too. In
narrow windows, the diagram's horizontal scrollbar reveals the remaining path.

## Monitoring state and health verdicts

A small dot beside **Network:** in the header shows the monitoring state on every
page. Hover over it or focus it to read the state and last-check time, and select
it to open this page. The dot pulses briefly when a check starts; with Windows
animations turned off it stays still. The same state, with an explanation, appears
at the top of this page and in the Network page's **Network health** section.

| State | Dot | Meaning |
| --- | --- | --- |
| **Monitoring off** | Hollow grey outline | No background checks run. |
| **Monitoring paused** | Dashed grey outline | Windows is asleep; checks resume after a full minute. |
| **Monitoring on - no result yet** | Accent outline | Waiting for the first completed check. |
| **Learning - no problems found** | Green outline | No problem found while FingVibe learns normal latency. |
| **Healthy** | Filled green | No problem found against learned normal latency. |
| **Possible problem - verifying** | Amber outline | One suspicious check; FingVibe checks again on an eight-second cadence. |
| **Problem confirmed** | Filled red | The same symptom appeared in two consecutive checks. |
| **Selected LAN health unconfirmed** | Dashed amber outline | Checks may use another adapter or VPN; this is not a confirmed connection problem. |
| **Monitoring on - last result not current** | Filled grey | No check has completed for over three minutes. |

FingVibe judges each completed check with these fixed rules:

- **Latency:** each target learns its normal latency from 20 healthy checks.
  A median above 20 ms (gateway) or 150 ms (`1.1.1.1`, `8.8.8.8`) is suspicious
  while learning; afterwards it must also exceed three times the learned normal
  latency. Learning pauses while that target is suspicious or has a problem.
- **ICMP probes unanswered:** two or more of five unanswered probes are
  suspicious only for a target that has answered before. A target that never
  answers is shown as limited visibility, not as an outage, because many
  networks block ICMP. Unanswered ICMP is not application packet loss.
- **DNS:** a Windows DNS failure is suspicious. A public resolver that does not
  answer while Windows DNS works is noted as possibly blocked, not as a DNS
  failure. Windows results may come from its cache.
- **Confirmation and recovery:** a problem is confirmed after two consecutive
  suspicious checks for the same symptom and target. While verifying or tracking
  a problem, checks run every eight seconds. A problem clears after five consecutive
  healthy checks; an unhealthy check restarts that count. Cancelled, skipped and
  paused checks neither count nor restart it.
- **Context:** changing the selected network starts learning afresh. Two adapters
  with the same subnet, prefix length and gateway are treated as the same LAN,
  so using Ethernet and Wi-Fi together on that LAN does not prevent assessment.
  With competing active gateway routes on different or unconfirmed LANs (for
  example a VPN or an adapter connected to another network),
  FingVibe reports **Selected LAN health unconfirmed** instead of judging the
  selected LAN. Green diagram checkpoints mean the probes received replies,
  not that Windows used the selected connection. Successful replies and this
  amber routing warning can therefore appear together.

These are fixed defaults, not guarantees: a healthy verdict means only that these
checks found no problem. Latency baselines and unconfirmed suspicions are kept in
memory only. Confirmed problems and their recovery progress are saved as
incidents (see [Incident history](#incident-history)), so recovery counting
resumes on the same network after sleep, turning monitoring off or a restart.

Below the verdict, this page and the Network page list the latest raw results:
ping responses and latency range for the gateway, `1.1.1.1` and `8.8.8.8`, and
the Windows, Cloudflare and Google DNS results. Results kept while monitoring is
off or paused are marked as not current.

## Incident history

When monitoring confirms a problem, FingVibe saves it as an incident in the
**Incident history** section below the network path, newest first. Each network keeps at most one
active incident: further symptoms are added to it rather than creating a new
incident on every check. After recovery is confirmed, a new problem becomes a
new incident. Each entry shows its symptoms, when the problem was first observed
and confirmed, the network, and one of these states:

- **Ongoing:** still observed, with recovery progress (for example *2 of 5
  consecutive healthy checks*).
- **Recovered:** five consecutive healthy checks completed. The entry shows when
  recovery was observed and how long after the first observation; that is not an
  exact outage duration.
- **Recovery unknown:** FingVibe has not observed the network since an
  observation gap began, so it cannot say whether or when the problem ended.

Closing FingVibe, sleep, turning monitoring off and selecting another network
are recorded as observation gaps, never as recovery. When monitoring checks the
same network again, recovery counting continues from the saved progress; a
recovery that spans a gap is shown with its exact time as unknown. The Network
page's **Network health** section shows the ongoing or most recent incident.
Viewing history sends no probes and is separate from current health and manual
diagnostics, which remain available while monitoring is off.

Incidents are saved in the local device inventory database. Until that database
exists (it is created by the first saved inventory change, such as a completed
scan), new incidents are kept in memory with a visible note and saved later.
Load and save failures are shown on this page and in the Network summary.

### Saved incident evidence

When an incident is confirmed, FingVibe automatically runs the same checks as
**Run diagnostics** once for that incident, without opening this page: loopback,
this PC's and the gateway's addresses, the `1.1.1.1` and `8.8.8.8` pings, the
three DNS checks and a traceroute toward `1.1.1.1`. It does not ping other LAN
devices. The run is limited to 45 seconds.

User-started work has priority. Starting a LAN scan, speed test, device service
scan or manual diagnostics stops the automatic run, and so do turning monitoring
off, sleep, changing network and closing FingVibe. Completed checks are then
saved as **partial** evidence with the reason. An interrupted or skipped run is
never retried automatically; use **Run diagnostics** for a fresh manual check.

Select an incident to see its saved evidence beside the list (below it in narrow
windows). The evidence names its network and collection time, shows whether it
is complete, partial, not run or failed, and lists each checkpoint and traceroute
hop. It is history, not current status: viewing it sends no probes and does not
change the current health or the manual diagnostics results.

### Retention and backups

Recovered incidents and their evidence are kept for 90 days after recovery was
observed, and at most the newest 1,000 recovered incidents are kept. Ongoing and
recovery-unknown incidents are never removed, and pruning never touches the device
inventory or scan history. If old incidents cannot be removed, they are kept and
a note is shown. [Database backups](data.md) copy the whole inventory database,
so they include incidents, their evidence, observation gaps and recovery
progress.
## Service status

The **Service status** card on **Network** (and **Network > Service status**)
opens a separate page of provider-published reports for six providers.
**Needs attention** comes first, with a compact card for each published incident
or feed without current data. Cards show the service, provider, report title,
scope or recovery guidance, and an **Open official report** link. Feed problems
remain explicitly unknown or outdated; they are not reported as service outages.
The section disappears when nothing needs attention.

The complete **Provider reports** directory follows, with one expandable row per
provider and two contained service chips: its everyday (**Consumer**) service and
its **Business / infrastructure** service. These are Microsoft Outlook.com and
Azure, Google Gmail and Google Cloud, Amazon Ring and AWS, Cloudflare 1.1.1.1
public DNS and CDN/network, Apple iCloud and Developer services, and GitHub
website/repositories and Actions. Each chip puts the status symbol before the
service name, the category and any status message on a compact secondary line,
and the provider's own report age when it has a timestamp: **now** for less than two minutes,
then **2 minutes ago**, **3 minutes ago**, **1 hour ago**, and so on.
Healthy services use a checkmark, explained once below the directory as
**No incidents reported**. The directory's count includes only current
all-clear reports, not incidents, failed feeds or unmonitored services.
Choose a service name to open its official report in your browser. Choose its
status symbol or secondary line to open full details inside its provider row;
an attention card's service name opens the same details. The provider chevron
expands or collapses the inspector. Only one provider is expanded at a time,
and all start collapsed. **Back to Network** returns to the Network page.

Provider names have neutral initial badges, not brand logos. External-link
icons appear on hover or keyboard focus without moving the content. Healthy
checkmarks are larger and green (system text color in high contrast).
Chips sit side by side in wide windows and stack beneath their provider in
narrow windows or with enlarged text. Long card titles and chip status messages
are trimmed with an ellipsis rather than wrapping onto extra lines; tooltips
and expanded details retain the full message.

Provider reports are not measurements of your connection, never change this
network's measured health, and the page sends no local network probes. Each
service keeps its state explicit: a **No incidents reported** checkmark, an incident title
such as **Degraded service**, **Feed unavailable**, **Report outdated** or
**Feed unreadable**. Only **No incidents reported** comes from a current
provider report. Incident titles describe published incidents; feed errors mean
FingVibe does not know the service's status. The details panel keeps the full
**No incidents reported** label and the provider's exact timestamp separately from the
local **Updated** age beside **Refresh reports**. Relative ages update while the page is open,
without requesting new reports or moving keyboard focus. The Network page card
summarizes the latest retrieval; it never requests reports by itself.

Opening Service status retrieves a supported public feed when there is no
usable report younger than five minutes. **Refresh reports** explicitly
requests fresh data; there is no background or local-incident polling. Reports
are kept only in memory while FingVibe runs.

Supported sources are the Azure status RSS, AWS EC2 `us-east-1` health RSS,
Google Workspace and Google Cloud incident feeds, the Microsoft consumer
service status used by the Microsoft status page, Cloudflare, GitHub and Ring
Status components, and the status data Apple's System Status and Developer
System Status pages load. The scope shown with each result is limited to the
provider components or products represented by that feed: for example Gmail,
published Google Cloud products/locations, Amazon EC2 in `us-east-1`, Ring
devices and apps, iCloud services, Cloudflare Recursive DNS or CDN/Network, and
GitHub website/repository components or Actions. A provider-wide health claim is
not inferred from one scoped feed.

The Microsoft consumer and Apple sources are the data their official status
pages load rather than documented interfaces, so they may change without
notice. If a request fails, an earlier usable report may be marked outdated;
otherwise the service reports the feed as unavailable. Unexpected response data
is shown as unreadable rather than healthy.

## Run diagnostics

1. Open **Network > Health**.
2. Review the **LAN adapter context** under **Diagnostic setup**.
3. Use the **Refresh adapters** icon button if your connection changed.
4. Leave the optional router WAN address blank unless you know it.
5. Read **What these checks send**.
6. Choose **Run diagnostics** at the top right of the **Network path and status** card.
7. Expand **Last run results** to read the table, grouped by hop, then expand **Traceroute** for the route result.

[![Current Network health with Monitoring off, Run diagnostics and empty incident history](../screenshots/manual/network-checks.png)](../screenshots/manual/network-checks.png)

*Safe UI-review ready state with no completed checks or incidents.
Review mode disables actual diagnostic probes; that test-only restriction does
not apply to a normal release.
[Screenshot sources](screenshots.md).*

**Cancel**, leaving the page, changing its network context, or closing the app
stops the checks. A LAN scan, speed test, or device-service probe must finish
before another network measurement can start.

## What is checked

| Check | What a response can tell you |
| --- | --- |
| Loopback `127.0.0.1` | This PC's local network stack answered. |
| This PC's LAN IPv4 | The selected local address answered. |
| Gateway | The configured router/local gateway answered, if available. |
| Selected LAN peer | One randomly selected online device on this LAN answered; its IPv4 address and ping latency are shown, never its name. |
| Optional router WAN | The supplied address answered; it may not answer ping. |
| `1.1.1.1` and `8.8.8.8` | The public targets answered the requested IP check. |
| DNS | Name resolution for `example.com` succeeded through the tested resolver. |
| Traceroute | Some routers on the route toward `1.1.1.1` returned hop information. |

**DNS** translates a name into an address.
**Traceroute** asks for responses at successive routing steps.
Some routers do not answer these probes, even when they forward normal traffic.
An unanswered hop does not by itself locate a connection fault.

The checks use short timeouts. Traceroute stops after at most sixteen hops.
A completely unanswered run with a selected peer takes about 39 seconds plus Windows scheduling time.

Each run selects one eligible peer from existing online scan evidence for the
selected Windows network profile and subnet, excluding this PC and the gateway.
No extra discovery scan is started. The target stays fixed during that run;
running again selects afresh and can choose the same address.
If no eligible peer is available, scan the selected LAN first. Other diagnostics
still run. An unanswered peer is inconclusive: it may be asleep, filter ICMP, or
use client isolation. One peer never represents every LAN device and cannot
alone make the overall network unhealthy.

Windows selects the actual routing and DNS context.
Choosing an adapter here does **not** bind all public checks to that adapter.
VPNs and multiple adapters can change the route.

## Router WAN address

**WAN** means the router's internet-facing side.
The WAN IPv4 may differ from the public address seen by a website, for example
with provider-side address sharing.

1. Open your router's administration page in a browser.
2. Sign in there, not in FingVibe.
3. Find **Internet**, **WAN**, or **Status**.
4. Copy the WAN/Internet IPv4 address into the optional field.

**Never enter router credentials into FingVibe.**
Leaving the field blank is valid. A valid edit saves for the current Windows
network profile; clearing it removes that profile's saved value.
The address may change later.

## Read the diagram

The diagram organizes logical checks. It is not a discovered physical network
map and does not prove that devices are directly connected to one another.
Read each label and status rather than interpreting colored lines alone.
The selected peer sits above the router with its checkpoint below the icon.
Muted icons on the separate left branch are decorative, not additional probes.
Saved room assignments live in **People & rooms > Room map**, which is
organizational and does not replace these diagnostics or prove physical network
topology.

[![Complete troubleshooting diagram with private network-specific addresses redacted](../screenshots/network-troubleshooting.png)](../screenshots/network-troubleshooting.png)

*Earlier user-supplied ready-state screenshot, with approved address redactions.
No checks had run. Its exact application revision is unknown.
[Screenshot sources](screenshots.md#earlier-diagram-image).*

Public targets receive your public source address and relevant DNS query.
See [Privacy](privacy.md) and [Common problems](problems.md).
