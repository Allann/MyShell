param(
    [string]$ScenarioRoot,
    [string]$ResourcePrefix = 'myshell-first-shell',
    # Development tooling names the Podman connection explicitly; the runtime has no default.
    [string]$Connection = 'myshell-spike'
)

$ErrorActionPreference = 'Stop'
$workspace = Split-Path -Parent $PSScriptRoot
if (!$ScenarioRoot) { $ScenarioRoot = Join-Path $workspace 'artifacts/first-shell' }
$ScenarioRoot = [System.IO.Path]::GetFullPath($ScenarioRoot)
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

& dotnet build (Join-Path $workspace 'src/Runtime/Runtime/Runtime.csproj')
if ($LASTEXITCODE -ne 0) { throw 'Runtime build failed.' }
& dotnet publish (Join-Path $workspace 'src/Calculator/Calculator.Ui/Calculator.csproj') -c Release -o (Join-Path $workspace 'artifacts/calculator')
if ($LASTEXITCODE -ne 0) { throw 'Calculator publish failed.' }
Push-Location (Join-Path $workspace 'src/Platform/Shell')
try {
    & npm ci --no-audit --no-fund
    if ($LASTEXITCODE -ne 0) { throw 'Shell dependency install failed.' }
    & npm run build
    if ($LASTEXITCODE -ne 0) { throw 'Shell build failed.' }
}
finally { Pop-Location }

$image = 'localhost/myshell-calculator-dev:1.0.0'
& $podmanExecutable --connection $Connection build --tag $image --file (Join-Path $workspace 'src/Calculator/Calculator.Ui/Containerfile') $workspace
if ($LASTEXITCODE -ne 0) { throw "Calculator image build failed; check the running $Connection connection." }
$releaseFolder = Join-Path $ScenarioRoot 'releases/calculator'
New-Item -ItemType Directory -Path $releaseFolder -Force | Out-Null
$marker = Join-Path $releaseFolder 'release.json'
if (Test-Path -LiteralPath $marker) { Remove-Item -LiteralPath $marker }
$archive = Join-Path $releaseFolder 'image.tar'
& $podmanExecutable --connection $Connection save --output $archive $image
if ($LASTEXITCODE -ne 0) { throw 'Calculator image export failed.' }
# The calculator is the single source of its manifest and hosting; the release embeds them unchanged.
$declarationPath = Join-Path $ScenarioRoot 'calculator-declaration.json'
& dotnet (Join-Path $workspace 'artifacts/calculator/Calculator.dll') --export-declaration $declarationPath
if ($LASTEXITCODE -ne 0) { throw 'Calculator declaration export failed.' }
$declaration = Get-Content -LiteralPath $declarationPath -Raw | ConvertFrom-Json
$release = [ordered]@{
    contractVersion = $declaration.contractVersion
    manifest = $declaration.manifest
    hosting = $declaration.hosting
    image = $image
    sha256 = (Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash
}
$release | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $marker
New-Item -ItemType Directory -Path (Join-Path $ScenarioRoot 'approved') -Force | Out-Null
$tokenBytes = New-Object byte[] 32
$random = [Security.Cryptography.RandomNumberGenerator]::Create()
try { $random.GetBytes($tokenBytes) } finally { $random.Dispose() }
$token = -join ($tokenBytes | ForEach-Object { $_.ToString('X2') })
$settings = @(
    'ASPNETCORE_ENVIRONMENT=Development'
    'Shell__Origin=https://shell.dev.localhost:7443'
    'Shell__Port=7443'
    "Shell__Token=$token"
    "Shell__ResourcePrefix=$ResourcePrefix"
    "Shell__Connection=$Connection"
    "Shell__Podman=$podmanExecutable"
    "Shell__ApprovedFolder=$ScenarioRoot/approved"
    "Shell__CacheFolder=$ScenarioRoot/cache"
    "Shell__StaticFiles=$workspace/src/Platform/Shell/dist"
    'Shell__PrintLaunchUrl=true'
)
$settings.Replace('\', '/') | Set-Content -LiteralPath (Join-Path $ScenarioRoot 'debug.env')
Write-Host "Prepared calculator release: $releaseFolder"
Write-Host 'F5 starts the shell. Copy this release folder into the scenario approved folder to install it.'
