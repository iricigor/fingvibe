# Route map

Route map traces the network path from **this PC** to any website or IPv4
address and shows estimated hop locations on a zoomable world map.

!!! note "Locations are estimates"
    Hop locations come from city-level IP databases. They show where an address
    is registered or estimated to be, not where a router physically sits. Links
    connect estimated locations, not physical cable paths, and a location is not
    proof of where a website is hosted.

## Trace a destination

1. Open **Tools > Route map**.
2. Enter a hostname, such as `www.example.com`, or an IPv4 address. You can
   also type a country, organization or hostname and choose a
   [suggestion](#destination-suggestions).
3. Choose **Trace**, or press Enter. The same button becomes **Cancel trace**
   while running and **Trace again** when the trace ends.

On narrow windows the action button sits below the destination field.
During a trace, progress shows the destination and current hop; a resolved
IPv4 address appears beside the hostname. **Measured hops** counts how many
hops replied. An em dash in the RTT column means no probe received a reply.

FingVibe resolves a hostname **once**, then traces and locates that exact IPv4
address. Large websites can answer from different addresses depending on your
resolver, location and time, so the traced address is shown in the header.
IPv6 tracing isn't supported.

Select the info button beside **Destination** for a quick explanation. A trace
sends ICMP probes with increasing time-to-live values: up to **30 hops**
with **three probes** each and a 750 ms timeout per probe. A trace that never
reaches its destination takes at most about **68 seconds**.

Route map shares the network-activity lock with LAN scans, Network health and
the speed test, so they never overlap. If another measurement is running, the
trace is refused with an explanation; it isn't queued. Leaving the page, Back
and closing FingVibe stop the probes. A cancelled trace keeps the hops measured
so far.

## Destination suggestions

As you type in the destination box, Route map suggests destinations from a
list bundled with FingVibe. Search matches the country, organization or
hostname, ignoring case and accents. Suggestions are grouped by country, with
one more group, **World's largest companies**.

- Use the arrow keys to move through suggestions, and Enter or a click to
  choose one. Escape closes the list. Screen readers announce each suggestion's
  hostname, organization, place and group.
- Choosing a suggestion only fills the destination box. The trace starts when
  you choose **Trace** or press Enter again.
- You can still enter any hostname or IPv4 address.

### How suggestions are chosen

**Countries:** up to five representative destinations likely hosted in each
country, such as research networks, universities, central banks, statistics
offices and parliaments. They aren't the most popular sites used there, and
there are no country versions of global brands. Each entry was kept only when,
at curation time:

- every IPv4 address it resolved to was located by DB-IP Lite in that country;
- none of those addresses belonged to a known CDN; and
- the connection time from the curator's PC was physically possible for that
  location, using the same light-speed limit as
  [suspicious hops](#exclude-suspicious-hops). The curator's own location is
  estimated from their public address, so a VPN exit counts.

Many large sites answer from CDN copies or are hosted abroad, so some countries
have fewer than five entries and some have none.

**World's largest companies:** the 100 largest publicly traded companies by
market value, according to each company's most recent market value in
Wikidata. The suggestion shows that value and its date; dates range from 2014
to 2026, so this is a dated snapshot, not a live ranking. Values in other
currencies were converted to US dollars at European Central Bank reference
rates on 1 December 2026, for ranking only. The list was reviewed by hand:
exchanges, cryptocurrencies, delisted or dissolved companies, duplicates,
undated values and clearly impossible values were removed. Most of these
websites answer from a nearby CDN copy, which the map labels.

Each entry records its source and verification date. Pull requests that change
the list check that every hostname still resolves in DNS; they don't recheck
hosting location or CDN use. Sources: **IP Geolocation by DB-IP** (CC BY 4.0)
for curation checks, and **Wikidata** (CC0) for the company list.

## Location databases

Locations and network operators come from DB-IP's free **IP to City Lite** and
**IP to ASN Lite** databases. They aren't included in the installer or ZIP:

- Before the first download, FingVibe explains their size, source and license.
  In December 2026 they were about 60 MB and 5 MB compressed, about 130 MB on
  disk.
- You can download them, trace without locations (the hop list still shows
  every measurement) or cancel. A download shows progress and can be cancelled.
- A copy is refreshed when it is **30 days** old. Automatic refreshes run only
  on an unmetered connection; on a metered or unknown-cost connection the page
  shows the age and offers **Update now**.
- A failed, truncated or invalid download never replaces a working copy. The
  page keeps the previous databases, shows their age and reports the failure.

Lookups happen only on this PC. Traced addresses are never sent to an online
lookup service. **IP Geolocation by DB-IP** (CC BY 4.0) appears on the page with
the database month.

## Read the route

The header shows the route (start → destination), the status, for example
**Reached · 18 hops · 40 ms**, and the traced address.

The **Measured hops** list shows each hop's number, responding address,
estimated city, RTT range and timeouts. An asterisk (`*`) after the RTT means at
least one of the three probes timed out. Private, shared (CGNAT) and unanswered
hops stay in the list and are never mapped. Selecting a hop highlights its stop
on the map. The list conveys everything the map shows.

Unanswered hops followed by later replies don't mean the path is broken: many
routers don't answer these probes, or limit how often they do.

### Start and destination

The route starts at the estimated location of the **first responding public
hop**, often a router of your provider. Your own LAN and shared (CGNAT)
addresses can't be located. With a VPN, the start appears near the VPN server,
where the traced route begins. If no public hop can be located, there is no
start and no suspicious-hop check.

- **Start:** a hollow ring labelled with the city, **Start** and its hops.
- **Destination:** a solid disc with an outer ring in the **Reached** colour.
- A stop containing both is labelled **Start and destination**.
- If the destination wasn't reached, the last mapped hop isn't styled as the
  destination.

Hops whose markers would overlap at the current zoom share one stop, labelled
with its hop range, for example **3–5 · Prague** or **3–5, 10 · Prague**.

### Content delivery networks (CDNs)

Hops that belong to Akamai, Amazon CloudFront, Cloudflare, Fastly, Google, Meta
or Microsoft (Azure Front Door) get a violet ring and a **CDN** badge on the map,
and a **CDN** tag in the list. FingVibe detects them locally from the ASN
database plus a bundled copy of the providers' published address lists, which
separate CDN addresses from ordinary hosting. When the destination is a CDN
copy, a note below the map explains that the route ends at the nearest copy,
not at the site's own servers. Addresses outside this known set get no label.

## Map controls

- **Zoom:** **+** and **−**, the mouse wheel, double-click, or the **+** and
  **−** keys while the map has focus.
- **Pan:** drag the map, or use the arrow keys.
- **Fit route:** the button, or Home.

With no mapped hops, the world spans the width of the map panel. If you have
panned or zoomed, resizing the window keeps the same horizontal area in view.

The closest zoom shows about **1,000 km across**, so at least one whole country
stays visible. **Fit route** never zooms closer. At the limit **+** is disabled
and **Closest zoom reached** appears. A scale bar shows distance. Markers and
lines keep their size while you zoom.

Known limitation: in very large countries, a route far from any border may show
no borders at the closest zoom.

### Exclude suspicious hops

This switch appears on the map only when the route has flagged locations.

A location is **suspicious** when it is physically impossible for the measured
RTT. FingVibe computes a lenient light-speed minimum from the start,
`2 × max(0, distance − 200 km) ÷ 299.79 km/ms`, and flags a hop when that
minimum exceeds the hop's fastest reply by more than 5 ms. For example, a hop
that replied in 3 ms but is placed in Newark, about 6,600 km from Prague,
would need at least 43 ms.

- **On** (default): flagged locations are removed from the map. The hop stays in
  the list marked **excluded**, a dashed link spans the gap, and a note lists
  each excluded hop with its RTT and minimum.
- **Off:** flagged hops stay on the map with amber dashed links and a warning in
  the list.

This is a heuristic: locations that aren't flagged are not verified.

### Smooth corners

Open **Map options** to change this setting.

- **On** (default): curves pass through every stop without loops or overshoot
  and bend around unrelated stops.
- **Off:** straight links between consecutive stops.

Both switches only change the drawing; they don't trace again. Links are dashed
across unknown or excluded hops.

See [Privacy](privacy.md) for the requests involved, and the notices in
`Assets\RouteMap\THIRD_PARTY_NOTICES.txt` for DB-IP, Natural Earth, Wikidata and the
MaxMind DB reader.
