<#
.SYNOPSIS
Builds the standalone Windows command-line tool as signed archives.
.DESCRIPTION
Writes powerbginfo-<version>-win-x64.zip, the win-arm64 one and their checksums to Artefacts/Cli.
Attach them to the GitHub release yourself.
The Linux and macOS archives are built and attached by the cli-release workflow when a release is published.
.PARAMETER Runtime
The Windows runtimes to build.
.PARAMETER NoSign
Builds unsigned files for local testing.
.EXAMPLE
./Build/Build-Cli.ps1 -Runtime win-x64 -NoSign
#>
[CmdletBinding()]
param(
    [ValidateSet('win-x64', 'win-arm64')]
    [string[]] $Runtime = @('win-x64', 'win-arm64'),
    [switch] $NoSign
)

$ErrorActionPreference = 'Stop'
Import-Module PSPublishModule -ErrorAction Stop

$version = (Import-PowerShellDataFile -LiteralPath (Join-Path $PSScriptRoot '../PowerBGInfo.psd1')).ModuleVersion
$result = Invoke-DotNetPublish -ConfigPath (Join-Path $PSScriptRoot 'powerforge.dotnetpublish.json') -Runtimes $Runtime -NoPublishSign:$NoSign
if (-not $result.Succeeded) { throw "Building the command-line tool failed: $($result.ErrorMessage)" }

$output = Join-Path $PSScriptRoot '../Artefacts/Cli'
$archives = foreach ($name in $Runtime) {
    $target = Join-Path $output "powerbginfo-$version-$name.zip"
    Move-Item -LiteralPath (Join-Path $output "powerbginfo-$name.zip") -Destination $target -Force
    Get-Item -LiteralPath $target
}
$archives | ForEach-Object { '{0}  {1}' -f (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant(), $_.Name } |
    Set-Content -LiteralPath (Join-Path $output 'powerbginfo-win-SHA256SUMS.txt')
$archives
