# Additional speed-test provider investigation

Research for [#843](https://github.com/iricigor/fingvibe/issues/843), a direct
child of [the 2.0 Epic #587](https://github.com/iricigor/fingvibe/issues/587).
Sources inspected on **2026-12-14**. This is contributor research, not a feature
announcement, permission to use a service, or an approved integration plan.

## Recommendation

**No-go for shipping CESNET as an additional provider on the evidence available.**
CESNET publishes a LibreSpeed-based client with download
and upload implementations, but that is not a supported third-party service
contract. The reviewed operator material does not establish permission for
FingVibe's distributed-app use, guaranteed free access at that scale, numeric
usage limits, or speedtest-specific result/log retention. These are unresolved
eligibility questions, not evidence that CESNET forbids integration.

Keep the working Cloudflare provider unchanged. Do not copy CESNET's page into
WebView2, switch endpoints, enable a hidden fallback, or run comparative live
tests. A Czech operator or a lower-latency endpoint does not establish a more
accurate measurement of the internet as a whole.

## Evidence and eligibility

The distinction below is between **observed public client configuration** and
**operator-supported permission/behavior**. Reading source does not verify a
deployed backend, response headers, access rights, or measurement accuracy.

| Question | Authoritative evidence | Eligibility result |
| --- | --- | --- |
| Provider and upstream | CESNET's page identifies LibreSpeed and links its upstream repository [S1]. The served worker identifies GNU LGPLv3 and contains CESNET patches [S3]. | Candidate identified; do not assume the deployed fork equals today's upstream. |
| Download and upload | Client settings name `backend/garbage.php` for downloads and `backend/empty.php` for uploads/ping [S2]. The worker uses GET for download and POST for upload [S3]. | Both are implemented in public client source; no live capability/performance verification. |
| API/endpoints | The client also names `backend/getIP.php`, IPv4 host `https://speedtest4.cesnet.cz` and IPv6 host `https://speedtest6.cesnet.cz`; explicit family selection sets cross-origin/MPOT mode [S2]. | Discovered implementation endpoints, **not** a versioned or supported third-party API. Do not call them as an eligibility probe. |
| Third-party app/embedding permission | The public page links source and general data-protection information, but supplies no distributed-client or embedding grant [S1, S4]. Upstream describes hosting your own server [S5]. | Unestablished. Obtain operator confirmation covering a bundled native-app client, its WebView2 origin, intended audience and expected traffic. Technical CORS support would not grant permission. |
| License and service terms | Upstream declares LGPL-3.0-or-later [S5]; the deployed worker's header says GNU LGPLv3 [S3]. CESNET links general legal/privacy information [S4]. | Software reuse and operator bandwidth permission are separate. Before bundling any fork, identify its exact revision, notices, corresponding-source and modification obligations, and applicable operator terms. This research vendors no code. |
| Free use, quotas and rate limits | No numeric quota, concurrency allowance, per-client interval, free distributed-app entitlement or retry policy is established by the reviewed CESNET page, client assets or linked legal page [S1-S4]. | Unknown, not unlimited. Browser access without a payment prompt is insufficient. Ask about expected aggregate load, fair use, 429/Retry-After behavior and blocking. |
| Privacy/result reporting | The deployed worker defaults to `telemetry_level: 2` and `url_telemetry: "results/telemetry.php"`; the page's parameter object does not override them [S2, S3]. `sendTelemetry` assembles IP/ISP information, download, upload, ping, jitter, log and extra fields. Completion calls it; the abort handler also contains a telemetry call [S3]. | Do not describe this deployment as telemetry-free. Actual receipt, storage, recipients, retention, lawful basis and deletion procedure for speedtest data are unverified. Abort behavior is not validated. |
| General privacy information | The footer's data-protection URL redirects to CESNET's legal-information page, which links a general personal-data processing document and describes security/monitoring practices [S1, S4]. | An operator privacy source exists; it does not establish the speedtest-specific telemetry contract needed for app disclosure. Do not apply unrelated service-specific retention statements to speedtest. |
| Availability and location | The page was retrievable over HTTPS and the client exposes IPv4/IPv6 reachability checks [S1, S2]. | This proves page retrieval only. No reviewed speedtest source establishes SLA, geographic eligibility, endpoint lifetime, serving city/site or per-run server location. A `.cz` hostname and CESNET's office address are not a serving-location API. |

### Measurement semantics

CESNET's client describes bandwidth as HTTP payload throughput excluding HTTP
and lower-layer headers. Its configuration sets overhead compensation to `1.0`,
15 seconds per direction by default, fixed rather than automatic duration, a
1.5-second download grace period and a 3-second upload grace period [S2].
The worker sums transferred bytes across concurrent XHR streams and divides
by elapsed time after the grace period; it reports decimal Mbps unless
`useMebibits` is enabled. Default stream counts are six download and three
upload, with browser-specific overrides [S3]. These client limits are not a
server quota or a hard byte/data-use cap.

The page describes ping as HTTP request response time, jitter as the standard
deviation of ping samples, and its final displayed ping as an average [S2].
The worker's `pingStatus` is an individual sample while the page accumulates
values from polled status updates [S2, S3]. Therefore mapping raw `pingStatus`
directly to FingVibe's final latency would not reproduce even CESNET's page
aggregation. A future adapter must define its statistic rather than relying
on matching field names.

FingVibe's existing [Cloudflare contract](speed-test.md#engine-and-privacy)
uses its pinned official browser engine (1.15.0), Cloudflare endpoints, explicit
manual start/data-use disclosure, result reporting and a validated local
bridge. The pinned engine's documentation [S6] and bundled host establish
these additional differences:

| Metric | Existing Cloudflare engine | CESNET client source |
| --- | --- | --- |
| Bandwidth | Increasing request sizes; browser resource timing and default 90th-percentile reduction; bridge values in bits/s. | Concurrent XHR payload-byte totals over elapsed time after grace periods; decimal Mbps with compensation `1.0`. A later bridge would need explicit multiplication by 1,000,000, not 1,048,576. |
| HTTP latency | Default 50th percentile of unloaded latency samples; positive final summary required by the app. | Individual worker samples, with the page accumulating polled values for its displayed average. Not a drop-in replacement for the median. |
| Jitter | Engine defines mean distance between consecutive latency measurements; not currently a separate native final-result field. | Standard deviation of ping samples. Do not equate the two or silently add a metric to the native result/history contract. |
| Completion | App accepts only current-run positive finite download, upload and latency, then persists a completed download record. | Worker reports string fields, including empty values or `Fail`, plus test states. Parsing a numeric-looking field or reaching a terminal state is insufficient to establish a successful complete result. |

Repository implementation references are the
[bundled host](../src/FingVibe.App/Assets/SpeedTest/speedtest-host.js),
[connection allowlist](../src/FingVibe.App/Assets/SpeedTest/index.html) and
[history store](../src/FingVibe.Core/Storage/SpeedTestHistoryStore.cs).
The history record currently has time, download bits/s, computer and route
context, but no provider/method identifier.

Cloudflare and CESNET would measure paths to different destinations,
with different sampling and aggregation. Neither result is a universal link
capacity or an ISP service guarantee; apparent disagreement alone establishes
no defect or winner. Proximity can change latency and transit/peering
exposure, not prove greater overall accuracy.

Both providers would use the Windows-selected internet route, including any
VPN/proxy effects; FingVibe's LAN scanner adapter selection does not bind that
route. IPv4 versus IPv6 selection would additionally change the path and must
be identified if ever exposed. Do not change scanner routing to accommodate
this proposal.

### Compatibility requirements, not delivered changes

The existing gauges can display provisional/final Mbps, but shared units do
not make the measurements interchangeable. Keep updates provisional until a
validated final success for the current run. Cancellation, navigation, close,
failure and stale callbacks must never produce completed history.

CESNET's page performs IPv4/IPv6 connectivity requests during page setup,
before Start [S2]. Directly embedding it would therefore introduce external
requests before FingVibe's confirmation. Its worker includes retries and
telemetry, including code in the abort path [S3]; source inspection alone is
not proof that all requests terminate on cancel. Any later adapter needs
explicit request ownership, bounded failure/rate-limit handling and verified
stop behavior, not just hiding the page or changing the button.

FingVibe currently retains only the latest three completed download results
with context. A second provider needs distinguishable provider/endpoint and
measurement-method context, backward-compatible loading of existing
Cloudflare records, and explicit handling of unknown serving locations. It
must preserve that three-result bound, failed-save feedback and cancellation
exclusion; do not silently relabel old results or pool unlike measurements
as a comparable speed trend. No history schema or UI is changed here.

## Reconsideration gates and owner decisions

The owner may choose to leave the proposal at this no-go or request operator
clarification. No message to CESNET has been sent. Before reconsidering:

1. Obtain operator permission for third-party native-app use, approved HTTPS
   endpoints/origins, audience/geographic restrictions, cost, rate/concurrency
   limits, retry guidance and change/withdrawal policy.
2. Obtain the speedtest-specific privacy/result-reporting contract, including
   default and optional telemetry, IP/log handling, retention and deletion.
   Decide whether those terms and the necessary disclosure are acceptable.
3. Identify the supported client revision/license obligations and the source of
   truthful serving-location metadata, or explicitly retain "unavailable."
4. Only after eligibility is established, propose a separately human-approved,
   bounded integration task covering provider selection with Cloudflare still
   the working default, fresh provider-specific consent/data-use disclosure,
   pinned assets and allowlists, cancellation/request termination, timeout and
   rate-limit failures without silent fallback, metric aggregation and history
   compatibility. Include deterministic bridge/session/history coverage and
   the applicable existing build/UI/regression gates.

Any subsequent live success/cancellation/failure measurements require separate
data-use consent. This investigation neither approves integration nor creates
an automatically eligible follow-up. No alternate provider is nominated:
finding another public LibreSpeed instance would not resolve these operator
permission and service-contract questions. Self-hosting LibreSpeed is a
software option, not evidence of free hosting/bandwidth; the deferred
[Azure proposal DI-001](deferred-ideas.md#di-001-azure-hosted-speed-test-downloads)
remains unchanged.

## Sources and validation boundary

Only static pages, client source and documentation were read. No JavaScript
from CESNET was executed, no backend bandwidth/IP/ping/telemetry endpoint was
invoked, and no live speed test, embedding/CORS check, load test or operator
outreach was performed. No SLA, unlimited use, accurate location or absence
of server-side logging is inferred. Negative findings mean "not established
by these reviewed sources," not proof that no private agreement or other
documentation exists.

- **S1 - CESNET public page:** <https://speedtest.cesnet.cz/>.
- **S2 - CESNET page configuration and algorithm descriptions:**
  <https://speedtest.cesnet.cz/speedtest_base.js?v=1.6>.
- **S3 - CESNET deployed worker:**
  <https://speedtest.cesnet.cz/speedtest_worker.js>.
  S1-S3 are mutable operator-served resources inspected on the date above;
  the query version is not a verified immutable release identifier.
- **S4 - Privacy link from S1:**
  <https://www.cesnet.cz/sdruzeni/dokumenty/oou/>, redirecting to
  <https://www.cesnet.cz/pravni-informace>.
  The linked
  [general processing PDF](https://www.cesnet.cz/gimg/default/1/7/6/6/1766-Zpracovani-osobnich-udaju-ve-sdruzeni-CESNET.pdf)
  returned an Anubis browser-verification HTML page rather than a PDF during
  direct retrieval. Its contents therefore remain unreviewed; no challenge
  was bypassed and no claims are attributed to that document. This access
  limitation is not evidence that the document lacks speedtest information.
- **S5 - LibreSpeed upstream README/license declaration and documentation:**
  [README](https://github.com/librespeed/speedtest/blob/172e15bf45c3fd00b20825c1f084c44701fd7aa0/README.md)
  and [documentation](https://github.com/librespeed/speedtest/blob/172e15bf45c3fd00b20825c1f084c44701fd7aa0/doc.md).
  Pinned upstream evidence is not a version claim about CESNET's fork.
- **S6 - Cloudflare engine documentation at the 1.15.0 tag's revision:**
  [README](https://github.com/cloudflare/speedtest/blob/11129643c757f97e3948421c7a3cab9da3dd6643/README.md).
  Cross-checked the bundled engine's percentile defaults and the app's host
  bridge rather than treating current upstream `main` as the shipped version.
