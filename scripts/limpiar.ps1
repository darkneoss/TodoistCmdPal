<#
.SYNOPSIS
  Removes TodoistCmdPal and the changes recorded by instalar.ps1.
.DESCRIPTION
  Run as Administrator in the same Windows account used for installation.
  Settings contain the Todoist token in plain text. Regenerate it afterwards:
  https://app.todoist.com/app/settings/integrations/developer
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
function Write-Step($msg) { Write-Host "`n==> $msg" -ForegroundColor Cyan }
$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()
    ).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin) { throw 'Run this script from a PowerShell opened as Administrator.' }

$stateDir = Join-Path $env:LOCALAPPDATA 'TodoistCmdPal-test'
$statePath = Join-Path $stateDir 'state.json'
$state = if (Test-Path -LiteralPath $statePath) { Get-Content -LiteralPath $statePath -Raw | ConvertFrom-Json } else { $null }
if (-not $state) { Write-Warning 'No state.json found: removing the extension and settings; shared certificate protection still applies.' }

Write-Step 'Removing the extension and its settings'
$packagesRoot = [IO.Path]::GetFullPath((Join-Path $env:LOCALAPPDATA 'Packages'))
# darkneoss.TodoistCmdPal is the pre-Store test identity (0.1.x); remove it too if it is still installed.
$packageNames = @('darkneoss.TodoistforCommandPalette', 'darkneoss.TodoistCmdPal')
$settingsDirs = @()
foreach ($name in $packageNames) {
    $pkg = Get-AppxPackage -Name $name
    if ($pkg) {
        $settingsDirs += Join-Path $packagesRoot $pkg.PackageFamilyName
        Remove-AppxPackage -Package $pkg.PackageFullName
        Write-Host "Removed $($pkg.PackageFullName)"
    } else {
        $settingsDirs += @(Get-ChildItem -LiteralPath $packagesRoot -Directory -Filter "$($name)_*" -ErrorAction SilentlyContinue | Select-Object -ExpandProperty FullName)
        Write-Host "$name was not installed."
    }
}
foreach ($settingsDir in $settingsDirs) {
    $resolved = [IO.Path]::GetFullPath($settingsDir)
    $leaf = [IO.Path]::GetFileName($resolved)
    # Validate the final absolute target before recursive deletion.
    if ([IO.Path]::GetDirectoryName($resolved) -ne $packagesRoot -or
        -not ($packageNames | Where-Object { $leaf -like "$($_)_*" })) {
        throw "Refusing unexpected settings path: $resolved"
    }
    if (Test-Path -LiteralPath $resolved) {
        Remove-Item -LiteralPath $resolved -Recurse -Force
        Write-Host "Deleted $resolved"
    }
}

Write-Step 'Checking the test certificate'
# This certificate is shared with RaindropCmdPal. Removing it breaks a Raindrop
# extension installed from the same kit certificate, so retain it while that package exists.
$raindrop = Get-AppxPackage -Name 'darkneoss.RaindropforCommandPalette'
if ($raindrop) {
    Write-Host 'RaindropCmdPal is installed; retaining the shared certificate.'
} elseif ($state -and -not $state.certImportedByUs) {
    Write-Host 'The certificate was not imported by this kit; leaving it trusted.'
} else {
    $thumb = if ($state) { $state.certThumbprint } else { $null }
    if ($thumb) {
        if ($thumb -notmatch '^[A-Fa-f0-9]{40}$') { throw 'Invalid recorded certificate thumbprint.' }
        $certPath = "Cert:\LocalMachine\TrustedPeople\$thumb"
        if (Test-Path -LiteralPath $certPath) {
            Remove-Item -LiteralPath $certPath
            Write-Host "Removed certificate $thumb"
        }
    } else {
        Get-ChildItem 'Cert:\LocalMachine\TrustedPeople' |
            Where-Object { $_.Subject -eq 'CN=042B73EC-9E03-4437-8640-580CF72BA404' } |
            ForEach-Object { Remove-Item -LiteralPath $_.PSPath; Write-Host "Removed certificate $($_.Thumbprint)" }
    }
}

if ($state -and $state.powerToysInstalledByUs) {
    Write-Step 'Uninstalling PowerToys (installed by this kit)'
    winget uninstall --id Microsoft.PowerToys --exact
    if ($LASTEXITCODE -ne 0) { throw "winget uninstall failed (exit $LASTEXITCODE)." }
} else {
    Write-Host 'PowerToys was not installed by this kit; leaving it alone.'
}

# Check the exact state-directory target before recursive deletion.
$resolvedState = [IO.Path]::GetFullPath($stateDir)
$expectedState = [IO.Path]::GetFullPath((Join-Path $env:LOCALAPPDATA 'TodoistCmdPal-test'))
if ($resolvedState -ne $expectedState) { throw 'Unexpected state directory.' }
if (Test-Path -LiteralPath $resolvedState) { Remove-Item -LiteralPath $resolvedState -Recurse -Force }
Write-Host 'Cleanup finished. Regenerate your Todoist token at https://app.todoist.com/app/settings/integrations/developer' -ForegroundColor Green
