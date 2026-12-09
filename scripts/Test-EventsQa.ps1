param(
    [string]$EvidenceRoot,
    # Also prepare the events scenario (publish, containerise and export both releases).
    [switch]$Package
)
# Runs every event-delivery proof from clean builds and keeps the evidence under TestResults: contract, delivery
# library, runtime broker and relay, Calendar and Organisation, and end to end in real containers. Needs the
# myshell-spike Podman machine. See docs/features/event-delivery.md.
$ErrorActionPreference = 'Stop'
$workspace = Split-Path -Parent $PSScriptRoot
$results = [IO.Path]::GetFullPath((Join-Path $workspace 'TestResults'))
if (!$EvidenceRoot) {
    $date = [TimeZoneInfo]::ConvertTimeBySystemTimeZoneId([DateTimeOffset]::UtcNow, 'E. Australia Standard Time').ToString('yyyy-MM-dd')
    $EvidenceRoot = Join-Path $results "$date/events-qa/run-$([guid]::NewGuid().ToString('N'))"
}
$EvidenceRoot = [IO.Path]::GetFullPath($EvidenceRoot)
if (!$EvidenceRoot.StartsWith($results + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'QA evidence must be under this workspace TestResults directory.'
}
New-Item -ItemType Directory -Force -Path $EvidenceRoot | Out-Null
Start-Transcript -Path (Join-Path $EvidenceRoot 'commands.log') | Out-Null
function Checked([string]$Executable, [string[]]$Arguments) {
    Write-Host "> $Executable $($Arguments -join ' ')"
    & $Executable @Arguments 2>&1 | Tee-Object -FilePath (Join-Path $EvidenceRoot 'output.log') -Append
    if ($LASTEXITCODE -ne 0) { throw "Command failed ($LASTEXITCODE): $Executable $($Arguments -join ' ')" }
}
Push-Location $workspace
try {
    # Suite, and an optional filter: the runtime acceptance suite runs only its event scenarios.
    $suites = @(
        @('tests/Platform/Widget.Contracts.Tests', $null),
        @('tests/Platform/Widget.Events.Tests', $null),
        @('tests/Runtime/Runtime.Domain.Tests', $null),
        @('tests/Runtime/Runtime.Infrastructure.Tests', $null),
        @('tests/Runtime/Runtime.Acceptance', 'Category=events'),
        @('tests/Calendar/Calendars.Domain.Tests', $null),
        @('tests/Calendar/Calendars.Tests', $null),
        @('tests/Organisation/Organisation.Domain.Tests', $null),
        @('tests/Organisation/Organisation.Infrastructure.Tests', $null),
        @('tests/Organisation/Organisation.Tests', $null),
        @('tests/EventDelivery/EventDelivery.EndToEnd', $null)
    )
    foreach ($entry in $suites) {
        $suite = $entry[0]; $name = Split-Path -Leaf $suite
        Checked dotnet @('build', $suite, '--no-incremental', '--nologo', '--verbosity', 'quiet')
        $arguments = @('test', $suite, '--no-build', '--nologo', '--verbosity', 'quiet', '--logger', "trx;LogFileName=$name.trx", '--results-directory', $EvidenceRoot)
        if ($entry[1]) { $arguments += @('--filter', $entry[1]) }
        Checked dotnet $arguments
        [xml]$trx = Get-Content -LiteralPath (Join-Path $EvidenceRoot "$name.trx")
        $counts = $trx.TestRun.ResultSummary.Counters
        if ([int]$counts.total -eq 0 -or [int]$counts.passed -ne [int]$counts.total) { throw "Incomplete .NET proof: $name" }
    }
    $uiTests = @(Get-ChildItem -LiteralPath (Join-Path $workspace 'tests/Organisation/Organisation.Ui.Tests') -Filter '*.test.mjs' | ForEach-Object { $_.FullName })
    Checked node (@('--test') + $uiTests)
    Push-Location (Join-Path $workspace 'src/Platform/Shell')
    try { Checked npm @('run', 'test:unit') } finally { Pop-Location }
    if ($Package) {
        & (Join-Path $PSScriptRoot 'Prepare-EventsScenario.ps1') -ScenarioRoot (Join-Path $EvidenceRoot 'prepared') -ResourcePrefix 'myshell-events-qa' 2>&1 | Tee-Object -FilePath (Join-Path $EvidenceRoot 'preparation.log')
    }
    # The shell's browser suite (developer tools) needs the Chrome channel and is run separately: npm test in src/Platform/Shell.
    'PASS: event delivery QA. See commands.log, output.log and the TRX files.' | Set-Content -LiteralPath (Join-Path $EvidenceRoot 'result.txt')
}
finally {
    Pop-Location
    Stop-Transcript | Out-Null
}
