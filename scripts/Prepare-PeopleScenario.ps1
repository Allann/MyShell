param(
    [string]$ScenarioRoot,
    [string]$ResourcePrefix = 'myshell-people',
    [string]$Connection = 'myshell-spike',
    # Adds the People release to a scenario whose shell is already prepared.
    [switch]$SkipShell
)
# Prepares the first shell scenario plus a People release. People stands alone (slice 1):
# no Organisation release is needed; its replica is seeded by the developer sample.
$ErrorActionPreference = 'Stop'
$workspace = Split-Path -Parent $PSScriptRoot
if (!$ScenarioRoot) { $ScenarioRoot = Join-Path $workspace 'artifacts/people-scenario' }
$ScenarioRoot = [IO.Path]::GetFullPath($ScenarioRoot)
if (!$SkipShell) {
    & (Join-Path $PSScriptRoot 'Prepare-FirstShellScenario.ps1') -ScenarioRoot $ScenarioRoot -ResourcePrefix $ResourcePrefix -Connection $Connection
}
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
& dotnet publish (Join-Path $workspace 'src/People/People/People.csproj') -c Release -o (Join-Path $workspace 'artifacts/people')
if ($LASTEXITCODE -ne 0) { throw 'People publish failed.' }
$image = 'localhost/myshell-people-dev:1.0.0'
& $podmanExecutable --connection $Connection build --tag $image --file (Join-Path $workspace 'src/People/People/Containerfile') $workspace
if ($LASTEXITCODE -ne 0) { throw 'People image build failed.' }
$releaseFolder = Join-Path $ScenarioRoot 'releases/people'
New-Item -ItemType Directory -Path $releaseFolder -Force | Out-Null
$marker = Join-Path $releaseFolder 'release.json'
if (Test-Path -LiteralPath $marker) { Remove-Item -LiteralPath $marker }
$archive = Join-Path $releaseFolder 'image.tar'
if (Test-Path -LiteralPath $archive) { Remove-Item -LiteralPath $archive }
& $podmanExecutable --connection $Connection save --output $archive $image
if ($LASTEXITCODE -ne 0) { throw 'People image export failed.' }
$declarationPath = Join-Path $ScenarioRoot 'people-declaration.json'
& dotnet (Join-Path $workspace 'artifacts/people/People.dll') --export-declaration $declarationPath
if ($LASTEXITCODE -ne 0) { throw 'People declaration export failed.' }
$declaration = Get-Content -LiteralPath $declarationPath -Raw | ConvertFrom-Json
[ordered]@{
    contractVersion = $declaration.contractVersion
    manifest = $declaration.manifest
    hosting = $declaration.hosting
    image = $image
    sha256 = (Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash
} | ConvertTo-Json -Depth 20 | Set-Content -LiteralPath $marker
Write-Host "Prepared People release: $releaseFolder"
Write-Host 'F5 starts the shell. Copy releases/people into this scenario approved folder to install it.'
