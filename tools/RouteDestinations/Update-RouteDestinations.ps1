[CmdletBinding()]
param(
    [string] $CandidatesDirectory = (Join-Path $PSScriptRoot 'candidates'),
    [string] $CompaniesPath = (Join-Path $PSScriptRoot 'companies.json'),
    [string] $CatalogPath = (Join-Path $PSScriptRoot '..\..\src\FingVibe.Core\RouteMap\RouteDestinations.json'),
    [string] $ReportPath = (Join-Path $PSScriptRoot 'curation-report.csv'),
    [string] $DatabaseDirectory = (Join-Path $env:LOCALAPPDATA 'FingVibe\RouteMap'),
    [string] $CoreDirectory = (Join-Path $PSScriptRoot '..\..\tests\FingVibe.Core.Tests\bin\Release\net8.0'),
    [string[]] $Country,
    [int] $ThrottleLimit = 32
)

# Curates Route map destination suggestions from this PC. Requires PowerShell 7, the DB-IP Lite databases that
# Route map downloads, and a Release build of tests\FingVibe.Core.Tests. A candidate is kept only when every IPv4
# address it resolves to is located by DB-IP in its country, no address is a known CDN, and the TCP connection time
# is physically possible for that location from this PC's own estimated location (VPN exit included).
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'Run this script with PowerShell 7 or later.' }
foreach ($assembly in @('MaxMind.Db.dll', 'FingVibe.Core.dll')) {
    $path = Join-Path $CoreDirectory $assembly
    if (-not (Test-Path -LiteralPath $path)) { throw "Missing $path. Run: dotnet build tests\FingVibe.Core.Tests -c Release" }
    Add-Type -LiteralPath $path
}

function Read-RouteCandidates([string] $Directory) {
    $countries = [ordered]@{}
    $seen = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($file in Get-ChildItem -LiteralPath $Directory -Filter '*.txt' | Sort-Object Name) {
        $current = $null
        $number = 0
        foreach ($line in Get-Content -LiteralPath $file.FullName -Encoding utf8) {
            $number++
            $text = $line.Trim()
            if ($text.Length -eq 0 -or $text.StartsWith('#')) { continue }
            if ($text -match '^=\s+(?<code>[A-Z]{2})\s+(?<name>.+)$') {
                # A country may continue in a later file; its candidates are appended in file order.
                $current = $countries[$Matches.code]
                if ($current -and $current.Name -cne $Matches.name.Trim()) { throw "$($file.Name):$number renames country $($Matches.code)." }
                if (-not $current) {
                    $current = [pscustomobject]@{ Code = $Matches.code; Name = $Matches.name.Trim(); Candidates = [Collections.Generic.List[object]]::new() }
                    $countries[$Matches.code] = $current
                }
                continue
            }
            $parts = $text.Split('|')
            if (-not $current -or $parts.Count -ne 3 -or ($parts | Where-Object { [string]::IsNullOrWhiteSpace($_) })) {
                throw "$($file.Name):$number must be 'hostname|Organization|Category'."
            }
            $hostname = $parts[0].Trim().ToLowerInvariant()
            if (-not $seen.Add($hostname)) { throw "$($file.Name):$number repeats $hostname." }
            $current.Candidates.Add([pscustomobject]@{
                Country = $current.Code; Hostname = $hostname; Name = $parts[1].Trim(); Category = $parts[2].Trim()
            })
        }
    }
    $countries
}

function Get-OriginLocation($Store) {
    $trace = Invoke-RestMethod -Uri 'https://www.cloudflare.com/cdn-cgi/trace' -TimeoutSec 15
    $address = ($trace -split "`n" | Where-Object { $_ -like 'ip=*' } | Select-Object -First 1).Substring(3)
    $location = $Store.Locate([Net.IPAddress]::Parse($address))
    if (-not $location) { throw "DB-IP cannot locate this PC's public address $address." }
    Write-Host "Curation origin: $($location.Label), $($location.CountryCode) (estimated from this PC's public address)."
    $location
}

$countries = Read-RouteCandidates $CandidatesDirectory
$Country = @($Country | ForEach-Object { $_ -split ',' } | Where-Object { $_ })
$selectedCountries = if ($Country) { @($Country | ForEach-Object { $countries[$_] } | Where-Object { $_ }) } else { @($countries.Values) }
$candidates = @($selectedCountries | ForEach-Object { $_.Candidates })
Write-Host "Probing $($candidates.Count) candidates in $($selectedCountries.Count) countries..."

$probes = $candidates | ForEach-Object -ThrottleLimit $ThrottleLimit -Parallel {
    $candidate = $_
    $result = [ordered]@{ Hostname = $candidate.Hostname; Addresses = @(); ConnectMs = $null; Port = $null; Error = $null }
    try {
        $lookup = [Net.Dns]::GetHostAddressesAsync($candidate.Hostname, [Net.Sockets.AddressFamily]::InterNetwork)
        if (-not $lookup.Wait(5000)) { throw 'DNS lookup timed out.' }
        $result.Addresses = @($lookup.Result | ForEach-Object { $_.ToString() })
        if ($result.Addresses.Count -eq 0) { throw 'No IPv4 address.' }
        foreach ($port in 443, 80) {
            $times = foreach ($attempt in 1..3) {
                $client = [Net.Sockets.TcpClient]::new([Net.Sockets.AddressFamily]::InterNetwork)
                try {
                    $watch = [Diagnostics.Stopwatch]::StartNew()
                    $connect = $client.ConnectAsync([Net.IPAddress]::Parse($result.Addresses[0]), $port)
                    if ($connect.Wait(3000) -and $client.Connected) { $watch.Elapsed.TotalMilliseconds }
                }
                catch { }
                finally { $client.Dispose() }
            }
            if ($times) {
                $result.ConnectMs = [Math]::Round(($times | Measure-Object -Minimum).Minimum, 1)
                $result.Port = $port
                break
            }
        }
        if ($null -eq $result.ConnectMs) { throw 'No TCP connection on port 443 or 80.' }
    }
    catch {
        $result.Error = $_.Exception.GetBaseException().Message
    }
    [pscustomobject]$result
}
$probeByHost = @{}
foreach ($probe in $probes) { $probeByHost[$probe.Hostname] = $probe }

$store = [FingVibe.Core.RouteMap.DbIpDatabaseStore]::new($DatabaseDirectory)
if (-not $store.IsInstalled) { throw "DB-IP Lite databases are missing in $DatabaseDirectory. Download them from Route map first." }
$cdn = [FingVibe.Core.RouteMap.CdnClassifier]::LoadBundled()
$origin = Get-OriginLocation $store
$dbipMonth = $store.GetInfo([FingVibe.Core.RouteMap.DbIpDatabaseKind]::City).BuildDate.ToString('yyyy-MM')
$today = (Get-Date).ToString('yyyy-MM-dd')

$report = foreach ($candidate in $candidates) {
    $probe = $probeByHost[$candidate.Hostname]
    $located = @($probe.Addresses | ForEach-Object {
        $address = [Net.IPAddress]::Parse($_)
        $operator = $store.FindOperator($address)
        [pscustomobject]@{ Address = $_; Location = $store.Locate($address); Cdn = $cdn.Classify($address, $operator) }
    })
    $first = $located | Select-Object -First 1
    $distance = if ($first.Location) { [FingVibe.Core.RouteMap.RouteAnalyzer]::DistanceKm($origin, $first.Location) } else { $null }
    $minimum = if ($null -ne $distance) { [FingVibe.Core.RouteMap.RouteAnalyzer]::MinimumPlausibleRoundtrip($distance) } else { $null }
    $reason = if ($probe.Error) { $probe.Error }
        elseif ($located | Where-Object { -not $_.Location }) { 'DB-IP cannot locate every address.' }
        elseif ($located | Where-Object { $_.Location.CountryCode -ne $candidate.Country }) {
            'DB-IP locates an address in ' + (($located.Location.CountryCode | Select-Object -Unique) -join ', ') + '.'
        }
        elseif ($located | Where-Object { $_.Cdn }) { "Answers from a CDN ($(($located.Cdn | Select-Object -First 1).Name))." }
        elseif ($minimum -gt $probe.ConnectMs + [FingVibe.Core.RouteMap.RouteAnalyzer]::SuspiciousAllowanceMilliseconds) {
            "Connected in $($probe.ConnectMs) ms; $([Math]::Round($minimum, 1)) ms is the physical minimum."
        }
    [pscustomobject][ordered]@{
        Country = $candidate.Country
        Hostname = $candidate.Hostname
        Organization = $candidate.Name
        Category = $candidate.Category
        Addresses = $probe.Addresses -join ' '
        DbIpCountry = ($located.Location.CountryCode | Where-Object { $_ } | Select-Object -Unique) -join ' '
        DbIpCity = if ($first.Location) { $first.Location.Label -replace '\s*\(.*\)$', '' } else { '' }
        DistanceKm = if ($null -ne $distance) { [Math]::Round($distance) } else { '' }
        ConnectMs = $probe.ConnectMs
        MinimumMs = if ($null -ne $minimum) { [Math]::Round($minimum, 1) } else { '' }
        Verdict = if ($reason) { 'rejected' } else { 'accepted' }
        Reason = $reason
        Selected = $false
    }
}
foreach ($group in $report | Group-Object Country) {
    $group.Group | Where-Object Verdict -eq 'accepted' | Select-Object -First 5 | ForEach-Object { $_.Selected = $true }
}

if ($Country) {
    $report | Format-Table Country, Hostname, DbIpCountry, DbIpCity, ConnectMs, MinimumMs, Verdict, Reason -AutoSize | Out-String -Width 220
    return
}

$header = @(
    "# Route map destination curation, $today, from $($origin.Label), $($origin.CountryCode) (DB-IP Lite $dbipMonth)."
    '# Selected rows are the bundled suggestions. ConnectMs is the fastest of three TCP connections; MinimumMs is the'
    '# light-speed minimum for DistanceKm, 2 x max(0, distance - 200 km) / 299.79 km/ms, allowing 5 ms.'
)
Set-Content -LiteralPath $ReportPath -Encoding utf8 -Value ($header + ($report | ConvertTo-Csv -UseQuotes AsNeeded))

$catalogCountries = foreach ($entry in $selectedCountries | Sort-Object Name) {
    $chosen = @($report | Where-Object { $_.Country -eq $entry.Code -and $_.Selected })
    if ($chosen.Count -eq 0) { continue }
    [ordered]@{
        code = $entry.Code
        name = $entry.Name
        destinations = @($chosen | ForEach-Object {
            [ordered]@{
                hostname = $_.Hostname; name = $_.Organization; category = $_.Category; city = $_.DbIpCity
                source = "Curated; DB-IP Lite $dbipMonth"; verified = $today
            }
        })
    }
}
$companies = if (Test-Path -LiteralPath $CompaniesPath) { Get-Content -LiteralPath $CompaniesPath -Raw | ConvertFrom-Json } else { @() }
$catalog = [ordered]@{
    schema = 'fingvibe-route-destinations-v1'
    countries = @($catalogCountries)
    companies = @($companies)
}
Set-Content -LiteralPath $CatalogPath -Encoding utf8 -Value ($catalog | ConvertTo-Json -Depth 6)
$kept = @($report | Where-Object Selected).Count
Write-Host "Kept $kept destinations in $(@($catalogCountries).Count) countries and $(@($companies).Count) companies."
