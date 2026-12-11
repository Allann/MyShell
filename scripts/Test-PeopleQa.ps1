param(
    [string]$EvidenceRoot,
    # Also publish, containerise and export the release (needs the myshell-spike Podman machine).
    [switch]$Package
)
# Runs every People suite from clean builds and keeps the evidence under TestResults.
$ErrorActionPreference = 'Stop'
$workspace = Split-Path -Parent $PSScriptRoot
$results = [IO.Path]::GetFullPath((Join-Path $workspace 'TestResults'))
if (!$EvidenceRoot) {
    $date = [TimeZoneInfo]::ConvertTimeBySystemTimeZoneId([DateTimeOffset]::UtcNow, 'E. Australia Standard Time').ToString('yyyy-MM-dd')
    $EvidenceRoot = Join-Path $results "$date/people-qa/run-$([guid]::NewGuid().ToString('N'))"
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
    $suites = @('People.Domain.Tests', 'People.Infrastructure.Tests', 'People.Tests')
    foreach ($suite in $suites) {
        Checked dotnet @('build', "tests/People/$suite/$suite.csproj", '--no-incremental', '--nologo', '--verbosity', 'quiet')
        Checked dotnet @('test', "tests/People/$suite/$suite.csproj", '--no-build', '--nologo', '--verbosity', 'quiet', '--logger', "trx;LogFileName=$suite.trx", '--results-directory', $EvidenceRoot)
        [xml]$trx = Get-Content -LiteralPath (Join-Path $EvidenceRoot "$suite.trx")
        $counts = $trx.TestRun.ResultSummary.Counters
        if ([int]$counts.total -eq 0 -or [int]$counts.passed -ne [int]$counts.total) { throw "Incomplete .NET proof: $suite" }
    }
    $uiTests = @(Get-ChildItem -LiteralPath (Join-Path $workspace 'tests/People/People.Ui.Tests') -Filter '*.test.mjs' | ForEach-Object { $_.FullName })
    if ($uiTests.Count -eq 0) { throw 'No People UI tests were found.' }
    Checked node (@('--test') + $uiTests)
    if ($Package) {
        & (Join-Path $PSScriptRoot 'Prepare-PeopleScenario.ps1') -ScenarioRoot (Join-Path $EvidenceRoot 'prepared') -ResourcePrefix 'myshell-people-qa' 2>&1 | Tee-Object -FilePath (Join-Path $EvidenceRoot 'preparation.log')
        foreach ($asset in Get-ChildItem -LiteralPath (Join-Path $workspace 'src/Platform/WidgetSdk/dist') -Filter '*.js') {
            $bundled = Join-Path $workspace "artifacts/people/wwwroot/sdk/$($asset.Name)"
            if ((Get-FileHash -LiteralPath $asset.FullName).Hash -ne (Get-FileHash -LiteralPath $bundled).Hash) { throw "Bundled SDK differs: $($asset.Name)" }
            Write-Host "Bundled SDK matches: $($asset.Name)"
        }
    }
    # No browser suite exists for People yet; the shell-hosted check is manual (see People Usage).
    'PASS: People QA. See commands.log, output.log and the TRX files.' | Set-Content -LiteralPath (Join-Path $EvidenceRoot 'result.txt')
}
finally {
    Pop-Location
    Stop-Transcript | Out-Null
}
