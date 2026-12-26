param(
    [Parameter(Mandatory)] [string]$Podman,
    [Parameter(Mandatory)] [string]$Connection,
    [Parameter(Mandatory)] [string]$ResourcePrefix
)
# Starts a scenario's stopped widget containers, keeping each container and so its data.
# A reboot stops them all, and the runtime deliberately leaves a stopped container stopped.
# A widget container carries the runtime's installation label and is named <prefix>-<installation id>;
# both must agree, so no other container is touched. The runtime starts the broker itself.
$ErrorActionPreference = 'Stop'
$installationLabel = 'io.myshell.installation'
$listed = & $Podman --connection $Connection ps --all --filter "label=$installationLabel" --format json
if ($LASTEXITCODE -ne 0) { throw "Could not list the widget containers; check the running $Connection connection." }
# Assigned first: Windows PowerShell passes a parsed JSON array down a pipeline as one object.
$containers = ($listed -join "`n") | ConvertFrom-Json
foreach ($container in $containers) {
    $name = $container.Names[0]
    if ($name -cne "$ResourcePrefix-$($container.Labels.$installationLabel)") { continue }
    if ($container.State -notin 'exited', 'created', 'stopped') { continue }
    & $Podman --connection $Connection start $name | Out-Null
    if ($LASTEXITCODE -eq 0) { Write-Host "Started: $name" }
    else { Write-Warning "Could not start $name; its widget will show as unavailable." }
}
# A widget that could not start is reported above and must not stop the others or the shell.
exit 0
