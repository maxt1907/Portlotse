<#
  Prints the version of a build that is not a release: the next patch after the last release (0.1.0 before the first
  one), so it sorts after that release, e.g. 0.1.1-nightly.123+abc1234.
#>
param(
    [Parameter(Mandatory)] [string] $Label,
    [Parameter(Mandatory)] [string] $RunNumber,
    [Parameter(Mandatory)] [string] $Commit
)

$ErrorActionPreference = 'Stop'
$released = (Get-Content (Join-Path $PSScriptRoot '../../.release-please-manifest.json') -Raw | ConvertFrom-Json).'.'
$next = '0.1.0'
if ($released) {
    $version = [version]($released -replace '[-+].*')
    $next = "$($version.Major).$($version.Minor).$($version.Build + 1)"
}
"$next-$Label.$RunNumber+$($Commit.Substring(0, 7))"
