# About FingVibe

Open **Settings > About FingVibe & updates**, or the **About FingVibe** card on
Overview, to identify the application you are running and
find its source. The page shows the version, build kind and attribution.
Expand **Build details** for the timestamp, commit and available pull-request
and build-run links, or choose **Copy build information** for a support report.
Repository and creator links open in your browser. Settings stays
selected; **Back to Settings** returns focus to the About row without resetting
your preference sections. Official stable builds check for newer stable releases
automatically while open, and offer **Check for updates**. On an unmetered
connection, verified installed copies may silently download and stage the
confirmed Setup in the background; metered or unknown-cost connections do not.
Choose **Download update** if a verified Setup is not ready. Downloading keeps
FingVibe open and can be cancelled. Once ready, **Restart & update** revalidates
Setup, closes FingVibe, installs and reopens after success. This explicit action
does not open a second confirmation popup; Windows may still ask for permission.
The split button's arrow offers **Install when I close**, which installs on the
next completed normal close without reopening. Its menu then offers
**Cancel scheduled update** while the primary action remains **Restart & update**.
The postponed version and its verified installer record
survive restarts; cancelling restores the ordinary available-update state.
About keeps a compact
status summary and labels the dated previous-attempt result separately from the
current check. Successful installation without an automatic reopen is not an
installation failure. An available update's notes
appear in a collapsed **What's new** expander as plain text, with a link to the full
notes on GitHub. Portable copies use manual ZIP
replacement. PR, Test and
Development builds do not check for updates or compare their versions with
stable releases. See [update checks and downloads](manual/navigation.md#check-for-updates)
and [installation and updates](manual/install.md).

<a href="screenshots/manual/about.png"><img src="screenshots/manual/about.png" alt="Current FingVibe About page with Connected home icon, test identity and non-release update explanation" width="960"></a>

Current native UI-review capture with the actual Test build's Updates state.
Not an official released executable or private LAN.
Build identifiers belong to the captured application and will differ in your
installation. [Capture provenance and reproduction](manual/screenshots.md).

## When reporting a problem

Include the version and build identity from this page so the report can be
matched to the right source revision. A PR/test build is not an official
release; its diagonal test-build ribbon is intentional. Missing timestamp or
commit metadata is shown as unavailable rather than guessed.

See [Download builds](reference.md#download-builds) for release versus PR
artifacts, build timestamps, and where to obtain the Windows executable.
