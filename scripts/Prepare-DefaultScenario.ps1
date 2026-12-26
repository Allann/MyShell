param(
    [string]$ScenarioRoot,
    [string]$ResourcePrefix = 'myshell-default',
    [string]$Connection = 'myshell-spike'
)
# Prepares the Default scenario: one shell with every product widget (Calculator, Calendar, Organisation, People, Leave)
# approved, so the runtime installs them all when it starts. See docs/features/default-scenario.md.
# A widget whose build inputs are unchanged keeps its installation and data; a changed widget is reinstalled and starts empty.
$ErrorActionPreference = 'Stop'
$workspace = Split-Path -Parent $PSScriptRoot
if (!$ScenarioRoot) { $ScenarioRoot = Join-Path $workspace 'artifacts/default-scenario' }
$ScenarioRoot = [IO.Path]::GetFullPath($ScenarioRoot)

# The approved folder may change only while the runtime is stopped: a running runtime would install a replaced
# release while still running the old one. Nothing is changed when a runtime from this workspace is running.
$runtimeFolder = [IO.Path]::GetFullPath((Join-Path $workspace 'src/Runtime/Runtime/bin')).ToLowerInvariant()
$running = Get-CimInstance Win32_Process | Where-Object {
    $command = ("$($_.CommandLine) $($_.ExecutablePath)").Replace('/', '\').ToLowerInvariant()
    $command.Contains($runtimeFolder) -and ($command.Contains('runtime.dll') -or $command.Contains('runtime.exe'))
}
if ($running) {
    throw "The MyShell runtime is running (process $(@($running.ProcessId) -join ', ')). Stop it, then prepare the Default scenario again."
}

# Fails before anything is built when Podman is missing; the widget scripts use it.
$podmanCommand = Get-Command podman.exe -ErrorAction SilentlyContinue
if ($podmanCommand) {
    $podmanExecutable = $podmanCommand.Source
} else {
    $podmanCandidates = @(
        (Join-Path $env:LOCALAPPDATA 'Programs/Podman/podman.exe'),
        (Join-Path $env:ProgramFiles 'RedHat\Podman\podman.exe'),
        (Join-Path $env:ProgramFiles 'Podman\podman.exe')
    )
    $podmanExecutable = $podmanCandidates | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
}
if (!$podmanExecutable) {
    throw 'Podman was not found. Install Podman Desktop or add podman.exe to PATH.'
}

$scenario = @{ ScenarioRoot = $ScenarioRoot; ResourcePrefix = $ResourcePrefix; Connection = $Connection }
& (Join-Path $PSScriptRoot 'Prepare-FirstShellScenario.ps1') @scenario
& (Join-Path $PSScriptRoot 'Prepare-CalendarScenario.ps1') @scenario -SkipShell
& (Join-Path $PSScriptRoot 'Prepare-OrganisationScenario.ps1') @scenario -SkipShell
& (Join-Path $PSScriptRoot 'Prepare-PeopleScenario.ps1') @scenario -SkipShell
& (Join-Path $PSScriptRoot 'Prepare-LeaveScenario.ps1') @scenario -SkipShell

# Each release records the id of the inputs its image was built from; the approved folder is named after it.
$inputs = [ordered]@{
    calculator = @('artifacts/calculator', 'src/Calculator/Calculator.Ui/Containerfile')
    calendars = @('artifacts/calendars', 'src/Calendar/Calendars/Containerfile')
    organisation = @('artifacts/organisation', 'src/Organisation/Organisation/Containerfile')
    people = @('artifacts/people', 'src/People/People/Containerfile')
    leave = @('artifacts/leave', 'src/Leave/Leave/Containerfile')
}
$releases = Join-Path $ScenarioRoot 'releases'
foreach ($release in $inputs.Keys) {
    $published, $containerfile = $inputs[$release] | ForEach-Object { Join-Path $workspace $_ }
    $id = & (Join-Path $PSScriptRoot 'Get-BuildId.ps1') -Published $published -Containerfile $containerfile
    Set-Content -LiteralPath (Join-Path $releases "$release/build-id") -Value $id
}
& (Join-Path $PSScriptRoot 'Sync-ApprovedReleases.ps1') -Releases $releases -Approved (Join-Path $ScenarioRoot 'approved')
& (Join-Path $PSScriptRoot 'Start-ScenarioContainers.ps1') -Podman $podmanExecutable -Connection $Connection -ResourcePrefix $ResourcePrefix
Write-Host "Prepared the Default scenario: $ScenarioRoot"
Write-Host 'F5 starts the shell with Calculator, Calendar, Organisation, People and Leave installed.'
