param(
    [string]$ScenarioRoot,
    [string]$ResourcePrefix = 'myshell-events',
    [string]$Connection = 'myshell-spike'
)
# Prepares the event-delivery scenario: the shell with Calendar and Organisation releases in one scenario.
# Install Calendar, add calendars, then install Organisation: it bootstraps from Calendar's snapshot and follows
# its events through the runtime's broker. See docs/vault/Events Usage.md.
$ErrorActionPreference = 'Stop'
$workspace = Split-Path -Parent $PSScriptRoot
if (!$ScenarioRoot) { $ScenarioRoot = Join-Path $workspace 'artifacts/events-scenario' }
$ScenarioRoot = [IO.Path]::GetFullPath($ScenarioRoot)
& (Join-Path $PSScriptRoot 'Prepare-CalendarScenario.ps1') -ScenarioRoot $ScenarioRoot -ResourcePrefix $ResourcePrefix -Connection $Connection
if ($LASTEXITCODE -and $LASTEXITCODE -ne 0) { throw 'Calendar preparation failed.' }
& (Join-Path $PSScriptRoot 'Prepare-OrganisationScenario.ps1') -ScenarioRoot $ScenarioRoot -ResourcePrefix $ResourcePrefix -Connection $Connection -SkipShell
if ($LASTEXITCODE -and $LASTEXITCODE -ne 0) { throw 'Organisation preparation failed.' }
Write-Host "Prepared the events scenario: $ScenarioRoot"
Write-Host 'F5 starts the shell. Copy releases/calendars, then releases/organisation, into this scenario approved folder.'
