param(
    [string] $CatalogPath = (Join-Path $PSScriptRoot '..\src\FingVibe.Core\RouteMap\RouteDestinations.json'),
    [int] $Concurrency = 16,
    [int] $TimeoutSeconds = 10
)

# Live DNS check for Route map suggestions: every hostname must resolve to at least one A or AAAA record. It doesn't
# check reachability, hosting location or CDN use; curation checks those once (tools\RouteDestinations).
$ErrorActionPreference = 'Stop'

function Resolve-RouteDestinationBatch([string[]] $Hostnames) {
    $failures = [Collections.Generic.List[string]]::new()
    $running = [Collections.Generic.List[object]]::new()
    $queue = [Collections.Generic.Queue[string]]::new([string[]]$Hostnames)
    while ($queue.Count -gt 0 -or $running.Count -gt 0) {
        while ($queue.Count -gt 0 -and $running.Count -lt $Concurrency) {
            $hostname = $queue.Dequeue()
            $cancellation = [Threading.CancellationTokenSource]::new([TimeSpan]::FromSeconds($TimeoutSeconds))
            $running.Add([pscustomobject]@{
                Hostname = $hostname
                Cancellation = $cancellation
                Task = [Net.Dns]::GetHostAddressesAsync($hostname, $cancellation.Token)
            })
        }
        $index = [Threading.Tasks.Task]::WaitAny([Threading.Tasks.Task[]]@($running.Task))
        $done = $running[$index]
        $running.RemoveAt($index)
        $problem = if ($done.Task.IsCanceled) { "no answer within $TimeoutSeconds s" }
            elseif ($done.Task.IsFaulted) { $done.Task.Exception.GetBaseException().Message }
            elseif (@($done.Task.Result).Count -eq 0) { 'no A or AAAA record' }
        if ($problem) { $failures.Add("$($done.Hostname): $problem") }
        $done.Cancellation.Dispose()
    }
    $failures.ToArray()
}

function Test-RouteDestinationDns([string[]] $Hostnames) {
    $failures = @(Resolve-RouteDestinationBatch $Hostnames)
    if ($failures.Count -eq 0) { return }
    # Windows caches negative answers, so a transient failure is retried against public resolvers directly.
    Start-Sleep -Seconds 2
    foreach ($failure in $failures) {
        $hostname = $failure.Split(':')[0]
        $retry = foreach ($server in '1.1.1.1', '8.8.8.8') {
            try {
                $answers = @(Resolve-DnsName -Name $hostname -Type A_AAAA -Server $server -QuickTimeout -ErrorAction Stop |
                    Where-Object { $_.Type -in 'A', 'AAAA' })
                if ($answers.Count -gt 0) { 'resolved'; break }
                "${server}: no A or AAAA record"
            }
            catch { "${server}: $($_.Exception.Message)" }
        }
        if ($retry -notcontains 'resolved') { "$failure; retry $($retry -join '; ')" }
    }
}

$selfCheck = @(Test-RouteDestinationDns @('route-destinations-check.invalid'))
if ($selfCheck.Count -ne 1 -or $selfCheck[0] -notlike 'route-destinations-check.invalid: *') {
    throw "The DNS check must name a failing hostname and its error, got: $($selfCheck -join '; ')"
}

$catalog = Get-Content -LiteralPath $CatalogPath -Raw -Encoding utf8 | ConvertFrom-Json
$hostnames = @(@($catalog.countries.destinations.hostname) + @($catalog.companies.hostname) | Sort-Object -Unique)
if ($hostnames.Count -eq 0) { throw "No hostnames found in $CatalogPath." }
$watch = [Diagnostics.Stopwatch]::StartNew()
$failures = @(Test-RouteDestinationDns $hostnames)
Write-Host "Resolved $($hostnames.Count - $failures.Count) of $($hostnames.Count) Route map suggestions in $([Math]::Round($watch.Elapsed.TotalSeconds)) s."
if ($failures.Count -gt 0) {
    throw "$($failures.Count) Route map suggestion(s) no longer resolve. Update the candidates in tools\RouteDestinations and rerun curation:`n" +
        ($failures -join "`n")
}
