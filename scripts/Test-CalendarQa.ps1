param([string]$EvidenceRoot)
$ErrorActionPreference = 'Stop'
$workspace = Split-Path -Parent $PSScriptRoot
if (!$EvidenceRoot) {
    $date = [TimeZoneInfo]::ConvertTimeBySystemTimeZoneId([DateTimeOffset]::UtcNow, 'Australia/Brisbane').ToString('yyyy-MM-dd')
    $EvidenceRoot = Join-Path $workspace "TestResults/$date/calendar-qa/run-$([guid]::NewGuid().ToString('N'))"
}
$EvidenceRoot = [IO.Path]::GetFullPath($EvidenceRoot)
$relative = [IO.Path]::GetRelativePath((Join-Path $workspace 'TestResults'), $EvidenceRoot)
if ($relative.StartsWith('..') -or [IO.Path]::IsPathRooted($relative)) { throw 'QA evidence must be under this workspace TestResults directory.' }
New-Item -ItemType Directory -Force -Path $EvidenceRoot | Out-Null
Start-Transcript -Path (Join-Path $EvidenceRoot 'commands.log') | Out-Null
$names = 'CALENDAR_PREPARED', 'CALENDAR_QA_EVIDENCE', 'CALENDAR_EVIDENCE', 'PLAYWRIGHT_JSON_OUTPUT_NAME'
$savedEnvironment = @{}
foreach ($name in $names) { $savedEnvironment[$name] = [Environment]::GetEnvironmentVariable($name) }
function Checked([string]$Executable, [string[]]$Arguments) {
    Write-Host "> $Executable $($Arguments -join ' ')"
    & $Executable @Arguments 2>&1 | Tee-Object -FilePath (Join-Path $EvidenceRoot 'output.log') -Append
    if ($LASTEXITCODE -ne 0) { throw "Command failed ($LASTEXITCODE): $Executable $($Arguments -join ' ')" }
}
Push-Location $workspace
try {
    # QA 1, 14: existing machine only; no VM creation, configuration or certificate changes.
    $podmanCommand = Get-Command podman.exe -ErrorAction SilentlyContinue
    if ($podmanCommand) {
        $podman = $podmanCommand.Source
    } else {
        $podmanCandidates = @(
            (Join-Path $env:LOCALAPPDATA 'Programs/Podman/podman.exe'),
            (Join-Path $env:ProgramFiles 'RedHat\Podman\podman.exe'),
            (Join-Path $env:ProgramFiles 'Podman\podman.exe')
        )
        $podman = $podmanCandidates | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
    }
    if (!$podman) { throw 'Podman was not found. Install Podman Desktop or add podman.exe to PATH.' }
    $machine = (& $podman machine inspect myshell-spike | ConvertFrom-Json)[0]
    if ($LASTEXITCODE -ne 0) { throw 'The existing myshell-spike machine is required.' }
    if ($machine.State -ne 'running') { Checked $podman @('machine', 'start', 'myshell-spike') }
    Checked $podman @('--connection', 'myshell-spike', 'info', '--format', 'json')
    $env:CALENDAR_PREPARED = Join-Path $EvidenceRoot 'prepared'
    $env:CALENDAR_QA_EVIDENCE = $EvidenceRoot
    # Force ordinary production assemblies after mutation tooling; timestamps are insufficient.
    $projectFolders = @{ Runtime = "Runtime/Runtime"; Calculator = "Calculator/Calculator.Ui"; Calendars = "Calendar/Calendars" }
    $folders = @{ "Calendars.Domain.Tests" = "Calendar"; "Calendars.Tests" = "Calendar"; "Calendars.ArchitectureTests" = "Calendar"; "Calendars.Acceptance" = "Calendar"; "Widget.Contracts.Tests" = "Platform"; "Calculator.Tests" = "Calculator" }
    foreach ($project in @('Runtime', 'Calculator', 'Calendars')) {
        $configuration = if ($project -eq 'Runtime') { 'Debug' } else { 'Release' }
        Checked dotnet @('build', "src/$($projectFolders[$project])/$project.csproj", '-c', $configuration, '--no-incremental', '--nologo', '--verbosity', 'quiet')
    }
    & (Join-Path $PSScriptRoot 'Prepare-CalendarScenario.ps1') -ScenarioRoot $env:CALENDAR_PREPARED -ResourcePrefix 'myshell-calendar-qa-prepared' 2>&1 | Tee-Object -FilePath (Join-Path $EvidenceRoot 'preparation.log')
    foreach ($asset in Get-ChildItem -LiteralPath (Join-Path $workspace 'src/Platform/WidgetSdk/dist') -Filter '*.js') {
        $bundled = Join-Path $workspace "artifacts/calendars/wwwroot/sdk/$($asset.Name)"
        if ((Get-FileHash -LiteralPath $asset.FullName).Hash -ne (Get-FileHash -LiteralPath $bundled).Hash) { throw "Bundled SDK differs: $($asset.Name)" }
        Write-Host "Bundled SDK matches: $($asset.Name)"
    }
    # real.config runs the debug host; preparation publishes the release separately.
    Checked dotnet @('build', 'src/Calendar/Calendars/Calendars.csproj', '--no-incremental', '--nologo', '--verbosity', 'quiet')
    # QA 2-12: exact fixtures, validation, CRUD, ranges, clock, restart, concurrency;
    # CalendarQaTests adds an actual HTTP-triggered SQLite transaction rollback.
    foreach ($suite in @('Calendars.Domain.Tests', 'Calendars.Tests', 'Calendars.ArchitectureTests', 'Widget.Contracts.Tests', 'Calculator.Tests', 'Calendars.Acceptance')) {
        Checked dotnet @('build', "tests/$($folders[$suite])/$suite/$suite.csproj", '--no-incremental', '--nologo', '--verbosity', 'quiet')
        Checked dotnet @('test', "tests/$($folders[$suite])/$suite/$suite.csproj", '--no-build', '--nologo', '--verbosity', 'quiet', '--logger', "trx;LogFileName=$suite.trx", '--results-directory', $EvidenceRoot)
    }
    foreach ($suite in @('Calendars.Domain.Tests', 'Calendars.Tests', 'Calendars.ArchitectureTests', 'Widget.Contracts.Tests', 'Calculator.Tests', 'Calendars.Acceptance')) {
        [xml]$trx = Get-Content -LiteralPath (Join-Path $EvidenceRoot "$suite.trx")
        $counts = $trx.TestRun.ResultSummary.Counters
        if ([int]$counts.total -eq 0 -or [int]$counts.passed -ne [int]$counts.total) { throw "Incomplete .NET proof: $suite" }
        if ($suite -eq 'Calendars.Tests') {
            $regression = @($trx.TestRun.Results.UnitTestResult | Where-Object testName -Like '*Step09_date_query_includes_custom_occurrence_from_two_nominal_years_earlier*')
            if ($regression.Count -ne 1 -or $regression[0].outcome -ne 'Passed') { throw 'Original step 9 regression did not pass.' }
        }
    }
    Checked node @('--test', 'tests/Calendar/Calendars.Ui.Tests/*.test.mjs')
    # QA 1-13: execute ALL browser checks, not only those selected by Gherkin.
    Push-Location (Join-Path $workspace 'src/Platform/Shell')
    try {
        foreach ($config in @('playwright', 'real', 'platform')) {
            $env:CALENDAR_EVIDENCE = Join-Path $EvidenceRoot "$config-browser"
            $env:PLAYWRIGHT_JSON_OUTPUT_NAME = Join-Path $EvidenceRoot "$config-report.json"
            Checked node @('node_modules/@playwright/test/cli.js', 'test', '--config', "../../../tests/Calendar/Calendars.Browser/$config.config.ts", '--reporter=json')
            $report = Get-Content -LiteralPath $env:PLAYWRIGHT_JSON_OUTPUT_NAME -Raw | ConvertFrom-Json
            $expected = @{ playwright = 8; real = 2; platform = 1 }[$config]
            if ($report.stats.expected -ne $expected -or $report.stats.unexpected -or $report.stats.skipped -or $report.stats.flaky -or $report.errors.Count) { throw "Incomplete browser proof: $config" }
        }
    }
    finally { Pop-Location }
    # Earlier cleaner/architect/hardener reports remain the measured gauntlet evidence.
    # QA does not silently repeat expensive mutation runs or call those scores 100%.
    'PASS: Calendar final-source QA. See commands.log, TRX, browser JSON and prepared releases.' | Set-Content -LiteralPath (Join-Path $EvidenceRoot 'result.txt')
}
finally {
    foreach ($name in $names) { [Environment]::SetEnvironmentVariable($name, $savedEnvironment[$name]) }
    Pop-Location
    Stop-Transcript | Out-Null
}
