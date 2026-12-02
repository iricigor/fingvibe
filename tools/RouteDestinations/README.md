# Route map destination suggestions

`Update-RouteDestinations.ps1` regenerates
`src/FingVibe.Core/RouteMap/RouteDestinations.json`, the catalog behind the
Route map destination box, and `curation-report.csv`, the record of every check.

## Per-country destinations

`candidates/*.txt` lists candidates in preference order:

```text
= ES Spain
www.rediris.es|RedIRIS research and education network|Research network
```

A country may continue in a later file; `zz-supplement.txt` adds self-hosted
alternatives where first choices answer from CDNs or other countries. Use
distinct organizations likely hosted in the country, such as research networks,
universities, central banks, statistics offices and parliaments. Don't add
country variants of global brands or popularity-ranked sites.

The script resolves each candidate, measures the fastest of three TCP
connections (port 443, then 80) and keeps the first five per country where:

- DB-IP Lite locates every IPv4 address in that country;
- no address is a known CDN (`CdnClassifier`); and
- the connection time is physically possible: the Route map light-speed minimum
  for the distance from this PC, `2 × max(0, distance − 200 km) ÷ 299.79 km/ms`,
  may exceed it by at most 5 ms.

This PC's location is estimated by locating its public address
(`https://www.cloudflare.com/cdn-cgi/trace`) in DB-IP, so a VPN exit counts.
After a run, review the selected sites' page titles for parked domains, router
pages or mislabeled organizations, and remove bad candidates.

## World's largest companies

`companies.json` is the reviewed company list, copied into the catalog
unchanged. It was built on 2 December 2026 from Wikidata (CC0): listed companies
(`P414`) with a market capitalization (`P2226`), using each company's most
recent dated value regardless of age. Non-USD values were converted at ECB
reference rates of 1 December 2026, for ranking only. Each entry records its
Wikidata item, the value and its date.

Manual review removed:

- implausible sole values: Saudi Aramco (24.6 trillion USD, 2020) and
  U.S. Bancorp (1.59 trillion USD, 2021);
- duplicates: Broadcom Corporation (`Q555925`, acquired in 2016) and
  Hewlett-Packard (`Q80978`, now HP Inc.);
- cryptocurrencies (Bitcoin, Ethereum) and exchanges (Bursa Malaysia,
  Australian Securities Exchange);
- delisted or dissolved companies (WarnerMedia, Raytheon, First Republic Bank,
  21st Century Fox, Viacom, Mylan, Groupe PSA); and
- values without a date (SLB, Lloyds Banking Group, Nongfu Spring, Expedia
  Group, Rexel).

Websites use the company's main hostname where Wikidata lists a regional or
investor-relations page, for example `www.netflix.com` instead of
`ir.netflix.net`.

## Run

```powershell
dotnet build tests\FingVibe.Core.Tests -c Release
pwsh -File tools\RouteDestinations\Update-RouteDestinations.ps1
pwsh -File tools\RouteDestinations\Update-RouteDestinations.ps1 -Country ES,PT   # report only
```

It needs PowerShell 7.6 or newer and the DB-IP Lite databases that Route map downloads to
`%LOCALAPPDATA%\FingVibe\RouteMap`. Results depend on the curator's network and
date; commit the report with the catalog. `core-tests` checks the catalog offline
and `tests\RouteDestinations.Dns.Tests.ps1` checks that every hostname resolves.
