<#
  Creates the portable ZIP and the installer from the published app, each with a SHA256 file:
  Portlotse-<Label>-portable-win-x64.zip, Portlotse-<Label>-setup-win-x64.exe
  Installed versions look for *-setup-win-x64.exe (GitHubReleaseSource.cs).
#>
param(
    [Parameter(Mandatory)] [string] $AppFolder,
    [Parameter(Mandatory)] [string] $OutputFolder,
    [Parameter(Mandatory)] [string] $Version,
    [Parameter(Mandatory)] [string] $Label
)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
New-Item -ItemType Directory -Force $OutputFolder | Out-Null
$output = (Resolve-Path $OutputFolder).Path

# Symbols are only useful for developers, who can build them.
$staging = Join-Path ([System.IO.Path]::GetTempPath()) "package-$([guid]::NewGuid())"
Copy-Item $AppFolder $staging -Recurse
Get-ChildItem $staging -Recurse -Filter *.pdb | Remove-Item
Copy-Item (Join-Path $root 'README.md'), (Join-Path $root 'LICENSE') $staging

$zip = Join-Path $output "Portlotse-$Label-portable-win-x64.zip"
$setupName = "Portlotse-$Label-setup-win-x64"
Compress-Archive -Path (Join-Path $staging '*') -DestinationPath $zip -Force

# Preinstalled on the GitHub runners, but not in PATH everywhere.
$iscc = (Get-Command iscc.exe -ErrorAction SilentlyContinue).Source
if (-not $iscc) { $iscc = Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6/ISCC.exe' }
& $iscc /Qp "/DAppVersion=$Version" "/DNumericVersion=$($Version -replace '[-+].*')" "/DSourceFolder=$staging" `
    "/DOutputFolder=$output" "/DOutputName=$setupName" (Join-Path $root 'installer/Portlotse.iss')
if ($LASTEXITCODE -ne 0) { throw "Inno Setup failed with exit code $LASTEXITCODE" }

foreach ($file in $zip, (Join-Path $output "$setupName.exe")) {
    $hash = (Get-FileHash $file -Algorithm SHA256).Hash.ToLower()
    "$hash  $(Split-Path $file -Leaf)" | Out-File "$file.sha256" -Encoding ascii
}

$files = Get-ChildItem $staging -Recurse -File
Write-Host ('{0} files, {1:N1} MB unpacked' -f $files.Count, (($files | Measure-Object Length -Sum).Sum / 1MB))
Get-ChildItem $output | ForEach-Object { Write-Host ('{0}: {1:N1} MB' -f $_.Name, ($_.Length / 1MB)) }
Remove-Item $staging -Recurse
