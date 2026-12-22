<#
  Replaces assets/usb.ids with the latest version from the USB ID Repository. If it cannot be downloaded or does not look
  right, the file stays as it is and a warning is shown: old vendor names must not stop a release.
#>
param([string] $Path = (Join-Path $PSScriptRoot '../../assets/usb.ids'))

$ErrorActionPreference = 'Stop'
# The HTTPS address of www.linux-usb.org.
$url = 'https://linux-usb.sourceforge.net/usb.ids'

function Get-Version([string] $file) {
    $line = Get-Content $file -TotalCount 30 | Select-String '^# Version: (\d{4}\.\d{2}\.\d{2})$'
    if (-not $line) { throw "$file has no version" }
    $line.Matches[0].Groups[1].Value
}

$download = Join-Path ([System.IO.Path]::GetTempPath()) "usb-$([guid]::NewGuid()).ids"
try {
    Invoke-WebRequest $url -OutFile $download -TimeoutSec 60 -MaximumRetryCount 3 -RetryIntervalSec 10
    $old = Get-Version $Path
    $new = Get-Version $download
    $vendors = (Select-String '^[0-9a-f]{4}  \S' $download).Count
    if ($vendors -lt 3000) { throw "only $vendors vendors" }
    if ([string]::CompareOrdinal($new, $old) -lt 0) { throw "version $new is older than $old" }
    Copy-Item $download $Path
    Write-Host "usb.ids: $old -> $new, $vendors vendors"
}
catch {
    Write-Host "::warning::usb.ids was not updated: $_"
}
finally {
    Remove-Item $download -ErrorAction SilentlyContinue
}
