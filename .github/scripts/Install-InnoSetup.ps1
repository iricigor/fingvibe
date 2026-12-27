[CmdletBinding()]
param(
    [string] $DestinationDirectory = (Join-Path ([IO.Path]::GetTempPath()) "fingvibe-inno-$([guid]::NewGuid())")
)

$ErrorActionPreference = "Stop"
$url = "https://github.com/jrsoftware/issrc/releases/download/is-6_7_4/innosetup-6.7.4.exe"
$sha256 = "a549929319f9120716677c685535ca4671e4b937b5fdc87e2585f32d8eb30e8c"
$directory = [IO.Path]::GetFullPath($DestinationDirectory)
if (Test-Path -LiteralPath $directory) {
    throw "Inno Setup destination must not already exist: $directory"
}
$null = New-Item -ItemType Directory -Path $directory
$setup = Join-Path $directory "innosetup-6.7.4.exe"
try {
    Invoke-WebRequest -Uri $url -OutFile $setup
    $hash = (Get-FileHash -LiteralPath $setup -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($hash -ne $sha256) { throw "Inno Setup SHA-256 mismatch: $hash" }
    $installed = Start-Process -FilePath $setup -ArgumentList @(
        "/VERYSILENT", "/SUPPRESSMSGBOXES", "/NORESTART", "/SP-", "/CURRENTUSER",
        "/PORTABLE=1", "/NOICONS", "/DIR=`"$directory`""
    ) -Wait -PassThru
    if ($installed.ExitCode -ne 0) { throw "Installing Inno Setup failed ($($installed.ExitCode))." }
    $compiler = Join-Path $directory "ISCC.exe"
    if (-not (Test-Path -LiteralPath $compiler -PathType Leaf)) {
        throw "Inno Setup compiler not found: $compiler"
    }
    if ($env:GITHUB_ENV) { "FINGVIBE_ISCC=$compiler" >> $env:GITHUB_ENV }
    $env:FINGVIBE_ISCC = $compiler
    Write-Output $compiler
} finally {
    if (Test-Path -LiteralPath $setup) { Remove-Item -LiteralPath $setup }
}
