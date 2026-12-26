# Speed test

The speed test measures **this PC's internet connection**, not transfer speed
between your LAN devices. It uses Cloudflare.

!!! warning "Internet data use"
    A test can transfer more than 1 GB on a fast connection. FingVibe does not
    impose a data cap. Review the data-use information before testing, especially on a
    metered or mobile connection. Results are reported to Cloudflare.

## Run a test

1. Open **Tools > Speed test**.
2. Finish or cancel any other active network measurement.
3. Choose **Start test**.
4. Read the data-use and Cloudflare reporting disclosure.
5. Confirm only if you want to use that data and send the results.
6. Wait for the completed result, or choose **Cancel**.

**Start test · Don't show again** starts the confirmed test and saves your choice
to skip future startup dialogs. The choice survives restart in
`%LOCALAPPDATA%\FingVibe\speed-test-preferences.json`. Tests remain manual.
Restore the dialog with **About this test & privacy > Show startup disclosure again**.

[![Speed test ready state with Cloudflare disclosure and download/upload gauges awaiting measurements](../screenshots/manual/speed-test.png)](../screenshots/manual/speed-test.png)

*Native test-build ready state. No live test was run for this screenshot,
and no measured result is implied. [Screenshot sources](screenshots.md).*

## Read the measurements

The page shows the provider (**Cloudflare**, official speed-test engine) with
**Start test** beside it; **Cancel** appears there while a test runs. Below,
the larger **Download** gauge shows its value, rating and the test status
beside the dial. The smaller **Upload** gauge shows its value below it, followed
by **HTTP latency**. On narrow windows, Upload moves below Download.
**About this test & privacy** is collapsed by default and holds the route,
data-use, provisional-estimate and scale notes.

**Download** measures receiving data from the internet.
**Upload** measures sending data.
Both are shown rounded to integer **Mbps**: megabits per second, not megabytes per second.

**HTTP latency** is the measured delay for the engine's web requests.
It is different from a LAN device's ping response.

Gauge values during the run are **provisional** estimates.
When the test completes, the final results replace them in the same place and
the needles stay at the final values until you start another test or leave the
page. A cancelled or failed run clears the gauges.
The gauge scale is logarithmic from **1 Mbps** to **10 Gbps**: each labeled
mark (1 Mbps, 10, 100, 1 Gbps, 10 Gbps) is 10 times the previous one, with
smaller marks at 2 and 5. Readings outside that range rest at the end of the
scale; displayed values are rounded, while saved download history retains the original precision.

Download and Upload values show a word rating, and each gauge arc shades from
red (slow) through yellow to green (good):

| Direction | Slow | Fair | Good |
| --- | --- | --- | --- |
| Download | below 25 Mbps | 25 to under 100 Mbps | 100 Mbps or more |
| Upload | below 5 Mbps | 5 to under 20 Mbps | 20 Mbps or more |

The bands follow the US FCC 100/20 Mbps broadband benchmark and its earlier
25 Mbps download floor. They are fixed, not a connection-quality score, and
HTTP latency is not rated. The word always carries the rating; in Windows high
contrast the gauge uses system colors instead of the gradient.

The provider location is shown as unavailable when the engine does not supply it.
The app does not guess a serving location.

## Cancellation and failures

Cancel, leaving the page, and closing the app use the same stop path.
A cancelled run is not a completed result.
If an error occurs, read the message before retrying.

Overview keeps the last five **completed download** measurements after navigation
and restart. Each saves its completion time, this PC's name and the Windows
internet-profile context captured at the start of the run. The profile is
context, not proof of a fixed adapter path throughout the measurement. Windows
still chooses the route independently of the LAN selector. Failed, cancelled
and provisional runs do not enter this history. Opening Overview does not run
a test. Its dots are evenly spaced oldest to newest; the connecting curve is
decorative rather than a continuously measured timeline, and remains gently
curved even when all measurements are equal. It extends before and
after the dots, even for one result, with shading underneath; these extensions
are not extra measurements. Load/save failures are
shown on Overview; unreadable history is not overwritten.
**Tools > Speed test > Historical results** starts collapsed and shows the same
saved results in a table, newest first, with date, download speed, computer and
internet route. No saved results produces an explicit empty message.

Windows chooses the internet route. The LAN scanner's selected adapter does
not bind this test. Wi-Fi signal, VPNs, other downloads, and provider conditions
can change measurements.

The test needs Microsoft Edge WebView2 and access to
`https://speed.cloudflare.com`. LAN scanning can work even when this optional
tool cannot. See [Speed test problems](problems.md#the-speed-test-does-not-start).

Only Cloudflare testing is available here.
Azure testing remains deferred; it is not an alternative button or configuration.
See [Privacy](privacy.md) for the requests involved.
