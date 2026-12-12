# Your first scan

A **LAN** is a local area network, such as the devices connected to your home
router. FingVibe scans IPv4 addresses on the network you select.

## Choose the network

1. Connect your PC to the network you want to inspect.
2. Open FingVibe.
3. Open **Devices** from the left menu.
4. Open the arrow beside **Scan LAN** in the title bar, then the **Network** picker.
5. Select the Wi-Fi or Ethernet connection you want to scan.

The picker shows the adapter and its network range, for example
`192.168.1.0/24`. If you are unsure which adapter to use, compare it with your
active connection in Windows network settings.

Do not choose a VPN or virtual adapter just because it appears first.
Only scan a network you own or have permission to inspect.

## Run the scan

1. Choose **Scan LAN** in the title bar.
2. Watch the button-border progress and the stage text on Devices or Overview.
3. Wait a few seconds for the quick phase, or choose **Stop scan** to stop it.
4. Select a device row to inspect the result.

Most devices appear within seconds, after the quick phase. **Scan LAN** then
returns while background checks continue; you can browse and filter the results
meanwhile. Starting another scan stops the background checks.
During the quick phase, **Stop scan** remains available if you visit another page. Its tooltip includes
the stage, elapsed time and protocol counters; its accessible name is **Cancel scan**.
Narrow windows use icons with the full action names in accessible labels/tooltips.
The border fills for the current stage's measured address count, not a time estimate.
A separate travelling highlight indicates activity; Windows reduced motion and
high contrast keep the measured border progress without that moving highlight.

[![Devices after a completed loopback scan, with one responding review device](../screenshots/manual/first-scan.png)](../screenshots/manual/first-scan.png)

*Safe loopback review scan, not a real LAN. The name and MAC are sample data.
[Screenshot sources](screenshots.md).*

## What happens during a scan

A scan has a quick phase and a background phase.

In the **quick phase**, FingVibe sends one ping request to every usable address.
A **ping** asks a device for a small response. Devices that FingVibe has seen
before but that did not answer get a fresh **ARP** check and one more ping.
ARP asks for an address match on the directly connected network. The quick
phase shows devices without their slower details; saved names and types stay
visible meanwhile.

In the **background phase**, FingVibe collects device details such as names and
open ports. It gives each address that has never had a device one ARP check.
Devices seen before that are still missing may be asleep, so FingVibe tries them
again about 15 seconds, 45 seconds and 2 minutes later. Until then they show
**Checking…**. Devices already confirmed are not retried. Devices are marked
Offline only when the background phase finishes.

The status names these steps in plain words. **Finding devices** covers the
quick phase. **Checking in background** counts the background checks. The status
also shows how long the scan has been running, such as `0:42 elapsed`; it does
not predict when the scan will finish. Point at the status to see the exact
ping or ARP counts.

The background phase can take a few minutes when known devices stay silent.
The selected network cannot silently change to a different network mid-scan.

## Read the result safely

Validated mDNS/SSDP service-discovery replies from an address on the selected
subnet can also confirm that device during the quick phase. An address merely
mentioned by another device is not a responder. These replies do not supply a
ping response time.

**Online** means a ping, fresh ARP or validated service-discovery response in the latest applicable scan evidence,
including saved evidence. Unresolved devices keep their previous status during
a new scan and show **Checking…** during its background phase; check the
evidence age rather than assuming continuous presence.
An ARP-only response may have no ping response time; that is not an error.

Some active devices do not answer either check. Firewalls, sleeping devices,
guest-network isolation, and network configuration can affect discovery.
Two scans do not have to find the same number of devices.

FingVibe retains previously known and imported devices. The number of rows in
Devices is therefore not always the number that answered the latest scan.
See [Device status](devices.md#device-status).

## Cancel, fail, or change networks

Before the first saved checkpoint, cancellation or failure leaves the old
displayed results unchanged. After a checkpoint, FingVibe keeps the saved
observations but marks the scan incomplete. This also happens when a new scan,
a scheduled scan or another network measurement stops the background phase.
It does not mark missing devices Offline from an incomplete scan.

Selecting another network does not turn old results into results for the new
network. Check the displayed subnet and freshness message before interpreting
the list. Run a new scan when you need observations for the selected network.

If the app reports a save error, do not assume the results were saved.
See [Common problems](problems.md).
