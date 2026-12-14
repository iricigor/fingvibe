# Additional speed-test provider investigation

Research for [#843](https://github.com/iricigor/fingvibe/issues/843), a direct
child of [the 2.0 Epic #587](https://github.com/iricigor/fingvibe/issues/587).
Sources inspected on **2026-12-14**. This is contributor research, not a feature
announcement, permission to use a service, or an approved integration plan.

## Recommendation

**Abandoned / deferred ([DI-012](deferred-ideas.md#di-012-additional-free-speed-test-provider), 2026-12-14).**
After reviewing the CESNET investigation and the 10-provider global survey below,
the user chose to abandon pursuing an additional free speed-test provider and
resolve [#843](https://github.com/iricigor/fingvibe/issues/843).

1. **CESNET: No-go for shipping as an additional provider on the evidence available.**
   CESNET publishes a LibreSpeed-based client with download and upload
   implementations, but that is not a supported third-party service contract.
   The reviewed operator material does not establish permission for FingVibe's
   distributed-app use, guaranteed free access at that scale, numeric usage
   limits, or speedtest-specific result/log retention. These are unresolved
   eligibility questions, not evidence that CESNET forbids integration.
2. **Global alternatives (10 providers evaluated): Measurement Lab (M-Lab) NDT7 is the only Conditional Go; the other 9 are No-go** for free bundled native-gauge integration on currently published terms. M-Lab explicitly permits third-party app integration without an API key, publishes Apache-2.0 clients (`ndt7-js`, `ndt7-client-go`), provides serving-location metadata via Locate API v2, and documents rate limits (40 tests/day interactive; 4/day recommended automated). Its major condition is that **every test result and client public IP address is published indefinitely in a public CC0 dataset with no opt-out**, requiring explicit informed consent and a GDPR-consistent FingVibe privacy policy.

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
an automatically eligible follow-up. Self-hosting LibreSpeed or OpenSpeedTest is
a software option, not evidence of free hosting/bandwidth; the deferred
[Azure proposal DI-001](deferred-ideas.md#di-001-azure-hosted-speed-test-downloads)
remains unchanged.

## Global free-provider survey (10 additional candidates)

To evaluate whether a genuinely free, global alternative exists beyond
Cloudflare and CESNET, 10 additional providers were investigated from official
documentation, Terms of Service, EULAs, privacy policies and repositories on
**2026-12-14** (static research only; no live bandwidth tests).

### Summary matrix

| # | Provider | Official API / SDK / embed | Free 3rd-party desktop app use allowed? | License / pricing | Rate limits | Privacy / telemetry | Verdict |
| --- | --- | --- | --- | --- | --- | --- | --- |
| 1 | **Measurement Lab (M-Lab) NDT7** | Locate API v2 + `ndt7-js` / `ndt7-client-go` (DL, UL, RTT, city/country) | **Yes**, explicitly permitted in writing; no API key required for standard tier | Apache-2.0 clients; free standard tier | 40 tests/day per client (HTTP 204); <=4/day recommended automated | **Public CC0 dataset (no opt-out)** including client public IP, retained indefinitely | **Conditional Go** |
| 2 | **LibreSpeed public network** (`librespeed.org`) | Public `servers.php` list + `librespeed-cli` / JS frontend (DL, UL, ping, jitter) | **Unverified** — no ToS or third-party app grant found; volunteer-hosted servers | LGPL-3.0-or-later / LGPL-3.0 CLI | None documented | Optional telemetry; privacy policy URLs returned 404; per-server logging unknown | **No-go** (weak Conditional Go only with written maintainer confirmation) |
| 3 | **OpenSpeedTest** (`openspeedtest.com`) | Web iframe embed only; no app API/SDK | **No** — embed is documented for websites, not desktop apps; no ToS page found | MIT client code (self-hosting); hosted servers have no API terms | None documented | Stale 2018 template privacy policy (`[OPTIONAL]` placeholders); Option 2 stores results in operator DB | **No-go** |
| 4 | **Ookla Speedtest** (`speedtest.net`) | Official CLI (DL, UL, latency, loss); enterprise Web/Mobile SDK by inquiry | **No** — CLI EULA §1 limits to personal non-commercial use on one PC; §2(e) bars redistribution | Proprietary CLI; commercial SDK (no Windows desktop SDK listed) | None documented | Requires EULA/GDPR acceptance; results sent to Ookla | **No-go** (bundling/API barred; launching user-installed CLI is unverified) |
| 5 | **Netflix Fast.com** (`fast.com`) | None official (web UI only; unofficial community scrapers exist) | **No** — FAQ says individual use only, not 3rd-party/enterprise; Netflix ToS §1.8(iv) bars automated access | Proprietary; private partner program only | None documented | Collects device IDs, IP (location/ISP), speed/latency, logs | **No-go** |
| 6 | **nPerf** (`nperf.com`) | Commercial iOS/Android Engine SDK by inquiry; no public free API or Windows SDK | **No** — EULA §6.1 prohibits any copy, distribution or non-consumer use without prior written permission | Proprietary; commercial SDK | None documented | Test data feed nPerf databases and may be commercially exploited (EULA §3) | **No-go** |
| 7 | **SpeedOf.Me** (`speedof.me`) | Public JS API (`SomApi`) & `@speedofme/mcp` (DL, UL, latency, jitter, server) | **No (not free)** — paid API; confidential account/domain-bound key incompatible with OSS distribution; forbids self-hosting `api.js` | Paid ($49-$599+/mo after 30-day / 100-call trial) | Per-plan call quotas; operator may throttle | Result includes IP/hostname; snippet notes aggregated data sharing | **No-go** |
| 8 | **TestMy.net** (`testmy.net`) | None official (only unofficial community CLI) | **No** — Terms (E.3) prohibit automated scripts without express permission (IP ban risk) | Proprietary | Enforced via IP block/ban | Server logs IP; third-party ad networks (Adnimation); public Connection ID | **No-go** |
| 9 | **SpeedSmart** (`speedsmart.net`) | None official (`api.speedsmart.net` redirects to homepage) | **No** — Terms limit use to SpeedSmart's own website/app and prohibit copying or reverse engineering | Proprietary | None documented | Collects DL/UL/ping/ISP for statistics; third-party ads | **No-go** |
| 10 | **Meter.net** (`meter.net`) | Free HTML web plugin only; no REST API or SDK | **No for native UI** — plugin must be used unmodified in a web page; cross-origin iframe blocks native gauges/history; may show ads | All rights reserved; test results belong to project owner | None documented | IP/logs, Google Analytics & AdSense listed in terms (in tension with plugin's "no cookies" note) | **No-go** (unmodified WebView2 iframe only, with operator confirmation) |

### Detailed findings for the top candidate: Measurement Lab (M-Lab) NDT7

- **Explicit third-party permission:** M-Lab's developer documentation states: *"You are welcome to utilize the M-Lab platform by integrating an M-Lab measurement client into any application you want"* and *"There is no API key needed to use the M-Lab infrastructure"* [G1]. Commercial or closed-source apps are also permitted under the Acceptable Use Policy (AUP) [G2] (commercial apps must contribute to the platform; FingVibe is free and MIT-licensed, though confirming non-commercial status before release is prudent).
- **Protocol, clients and license:** Locate API v2 (`https://locate.measurementlab.net/v2/nearest/ndt/ndt7`) returns up to four candidate servers with `machine`, `location.city`, `location.country`, and signed `wss://.../ndt/v7/download` and `.../upload` URLs containing `access_token` (which must not be stripped) [G3, G4]. Official clients [`ndt7-js`](https://github.com/m-lab/ndt7-js) (WebView2-compatible, npm `@m-lab/ndt7`) and [`ndt7-client-go`](https://github.com/m-lab/ndt7-client-go) are Apache-2.0 licensed, compatible with FingVibe's MIT license. NDT7 measures download, upload and TCP RTT over a single TLS WebSocket connection; jitter is not a first-class headline metric [G5].
- **Rate limits and availability:** Standard limit is **40 tests/day per client** (exceeding returns HTTP `204 No Content`). Automated/scheduled clients are recommended to run **at most 4 tests/day** with randomized (Poisson-style) timing [G1, G2]. Overloaded servers may reject connections or return `503`; clients must fall back to the next Locate candidate. SLO is best-effort business-hours-only (no SLA); 125+ sites, concentrated in North America and Europe.
- **Privacy and consent requirement (critical):** Every measurement—including the user's **client public IP address**, timestamp, serving server, and throughput/RTT results—is **published indefinitely in M-Lab's public CC0 dataset with no opt-out** [G1, G6]. GDPR erasure requests anonymize rather than delete data and require proving historical IP ownership [G6]. Under the AUP, FingVibe must obtain prior informed user consent, maintain a published GDPR-consistent privacy policy linking to M-Lab's privacy policy, refrain from sending extra user data to M-Lab, and never misrepresent results [G2].
- **Conditions before any bounded integration task for M-Lab NDT7:**
  1. Explicit owner decision accepting M-Lab's public CC0 IP-publication model and its required pre-test consent wording.
  2. Maintain a published FingVibe privacy policy linking to M-Lab's privacy policy and AUP.
  3. Use Locate API v2 with `access_token`, set `client_name=fingvibe` and `client_version`, handle HTTP `204`/`503` and candidate fallback, and enforce app-side rate limits (manual start only, or <=4/day randomized if ever scheduled).
  4. Notify `hello@measurementlab.net` prior to release as a courtesy and confirm non-commercial status.
  5. Preserve Cloudflare as default, pin any bundled `ndt7-js` asset with CSP allowlist rules (noting Locate returns dynamic `*.measurement-lab.org` hostnames), verify cancellation aborts WebSockets cleanly, and keep history records provider-tagged and distinct from Cloudflare.

### Why the other 9 global providers are No-go

- **LibreSpeed public network (`librespeed.org`):** Volunteer-hosted servers in `servers.php` [G7] lack any published Terms of Service, third-party desktop-app grant, or rate limits; privacy policy URLs (`/privacy`, `/results/privacy`, `/terms`) returned 404. Bundling LGPL-3.0 code also adds relinking/source obligations unless run as a separate CLI process [G8]. Do not use without written maintainer confirmation.
- **OpenSpeedTest (`openspeedtest.com`):** Client source is MIT for self-hosting [G9], but hosted "premium servers" are offered only via an iframe widget documented for websites, with no developer API, no Terms of Service page (`/terms`, `/terms-of-service` returned 404), and a stale 2018 template privacy policy [G10, G11].
- **Ookla Speedtest (`speedtest.net`):** Free CLI EULA restricts use to *"personal, non-commercial use on a single personal computer"* (§1) and bars distributing or making it available to third parties (§2(e)) [G12]. Terms of Use bar scrapers/retrieval apps [G13]. The Web/Mobile SDK is enterprise-only by inquiry and lists no Windows desktop SDK [G14].
- **Netflix Fast.com (`fast.com`):** No official API, SDK or CLI. Its FAQ states it is for individual users and not supported for third-party or enterprise use [G15]; Netflix Terms of Use §1.8(iv) prohibit automated/scraper access [G16]. Privacy notice notes select private partners only [G17].
- **nPerf (`nperf.com`):** EULA §6.1 prohibits any copying, distribution or non-consumer use without prior written permission [G18]. The Engine SDK is commercial (by inquiry) and targets iOS/Android only [G19].
- **SpeedOf.Me (`speedof.me`):** Provides a documented JS/Node API (`SomApi`), but it is a **paid service** ($49-$599+/month after a 30-day, 100-call trial) [G20]. Terms require keeping API keys confidential (incompatible with an open-source distributed desktop app), tie keys to registered domains, and forbid self-hosting `api.js` (conflicting with FingVibe's bundled-asset CSP) [G21, G22].
- **TestMy.net (`testmy.net`):** No official API, SDK or embed. Terms of Use (E.3, inspected via Wayback snapshot because direct fetches returned HTTP 403) forbid automated scripts without express permission under penalty of IP blocking/banning [G23, G24].
- **SpeedSmart (`speedsmart.net`):** No official API, SDK or embed (`api.speedsmart.net` redirects to homepage). Terms restrict use to SpeedSmart's own website or app and prohibit copying or reverse engineering [G25].
- **Meter.net (`meter.net`):** Independent site (unrelated to enterprise vendor Meter, Inc. / `meter.com`). Offers only a free unmodified HTML web plugin with no REST API/SDK [G26]. All rights and test results belong to the project owner, the plugin may serve ads, terms list Google Analytics/AdSense, and cross-origin iframe isolation prevents feeding FingVibe's native gauges or history [G27].

## Sources and validation boundary

Only static pages, client source and documentation were read. No JavaScript
from CESNET or other providers was executed, no backend bandwidth/IP/ping/telemetry
endpoint was invoked, and no live speed test, embedding/CORS check, load test or
operator outreach was performed. No SLA, unlimited use, accurate location or absence
of server-side logging is inferred. Negative findings mean "not established
by these reviewed sources," not proof that no private agreement or other
documentation exists.

### CESNET and Cloudflare sources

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

### Global survey sources

- **G1 - M-Lab Developer docs:** <https://www.measurementlab.net/develop/>
- **G2 - M-Lab Acceptable Use Policy:** <https://www.measurementlab.net/aup/>
- **G3 - M-Lab Locate API v2:** <https://www.measurementlab.net/develop/locate-v2/>
- **G4 - M-Lab Locate usage:** <https://github.com/m-lab/locate/blob/main/USAGE.md>
- **G5 - M-Lab NDT7 protocol spec:** <https://github.com/m-lab/ndt-server/blob/main/spec/ndt7-protocol.md>
- **G6 - M-Lab Privacy Policy & Data:** <https://www.measurementlab.net/privacy/> and <https://www.measurementlab.net/data/>
- **G7 - LibreSpeed public server list:** <https://librespeed.org/backend-servers/servers.php>
- **G8 - LibreSpeed CLI & license:** <https://github.com/librespeed/speedtest-cli>
- **G9 - OpenSpeedTest MIT license:** <https://github.com/openspeedtest/Speed-Test/blob/main/License.md>
- **G10 - OpenSpeedTest embed/self-hosted docs:** <https://openspeedtest.com/selfhosted-speedtest>
- **G11 - OpenSpeedTest privacy policy:** <https://openspeedtest.com/privacy-policy>
- **G12 - Ookla CLI & EULA:** <https://www.speedtest.net/apps/cli> and <https://www.speedtest.net/about/eula>
- **G13 - Ookla Terms of Use:** <https://www.speedtest.net/about/terms>
- **G14 - Ookla Speedtest SDK:** <https://www.ookla.com/speedtest-sdk>
- **G15 - Netflix Fast.com:** <https://fast.com/>
- **G16 - Netflix Terms of Use:** <https://help.netflix.com/legal/termsofuse>
- **G17 - Fast.com Privacy Statement:** <https://help.netflix.com/legal/fastprivacy>
- **G18 - nPerf EULA:** <https://www.nperf.com/en/terms-conditions>
- **G19 - nPerf Engine SDK:** <https://www.nperf.com/en/product/nperf-engine-sdk>
- **G20 - SpeedOf.Me API & pricing:** <https://speedof.me/api>
- **G21 - SpeedOf.Me API docs:** <https://speedof.me/api/docs/>
- **G22 - SpeedOf.Me Terms:** <https://speedof.me/terms>
- **G23 - TestMy.net Terms of Use (Wayback 2025-03-07; live returned 403):** <https://web.archive.org/web/20250307185033/https://testmy.net/legal/terms_of_use.php>
- **G24 - TestMy.net Privacy Policy (Wayback 2025-08-24; live returned 403):** <https://web.archive.org/web/20250824083259/https://testmy.net/legal/privacy.php>
- **G25 - SpeedSmart Terms & Privacy:** <https://speedsmart.net/terms>
- **G26 - Meter.net web plugin:** <https://www.meter.net/web-plugin/>
- **G27 - Meter.net Terms & Privacy:** <https://www.meter.net/info/terms/>
