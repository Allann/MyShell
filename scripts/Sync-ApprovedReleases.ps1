param(
    # Prepared releases, one folder each holding release.json, image.tar and build-id (from Get-BuildId.ps1).
    [Parameter(Mandatory)] [string]$Releases,
    # The runtime's approved folder. Run this only while the runtime is stopped.
    [Parameter(Mandatory)] [string]$Approved
)
# Approves each prepared release as approved/<release>-<first 12 hex of its build id>.
# An unchanged build keeps its folder, so the runtime resumes it with its data.
# A changed build gets a new folder and the old one is removed, so the runtime uninstalls the old
# installation and installs the new one at its next start (it never reinstalls a folder it tracks).
# image.tar is copied before release.json because the runtime treats a release as complete once release.json exists.
$ErrorActionPreference = 'Stop'
New-Item -ItemType Directory -Path $Approved -Force | Out-Null
foreach ($release in Get-ChildItem -LiteralPath $Releases -Directory) {
    $name = $release.Name
    $marker = Join-Path $release.FullName 'release.json'
    $archive = Join-Path $release.FullName 'image.tar'
    $idFile = Join-Path $release.FullName 'build-id'
    if (!(Test-Path -LiteralPath $marker)) { continue }
    if (!(Test-Path -LiteralPath $archive)) { throw "Release $name has no image.tar; it was not approved." }
    if (!(Test-Path -LiteralPath $idFile)) { throw "Release $name has no build-id; it was not approved." }
    $id = (Get-Content -LiteralPath $idFile -Raw).Trim().ToLowerInvariant()
    if ($id -notmatch '^[0-9a-f]{12}') { throw "Release $name has an unreadable build-id '$id'." }
    $folderName = "$name-$($id.Substring(0, 12))"
    $target = Join-Path $Approved $folderName
    if (Test-Path -LiteralPath (Join-Path $target 'release.json')) {
        Write-Host "Unchanged: $folderName"
    } else {
        New-Item -ItemType Directory -Path $target -Force | Out-Null
        Copy-Item -LiteralPath $archive -Destination (Join-Path $target 'image.tar') -Force
        Copy-Item -LiteralPath $marker -Destination (Join-Path $target 'release.json') -Force
        Write-Host "Approved: $folderName"
    }
    $previous = '^' + [regex]::Escape($name) + '-[0-9a-f]{12}$'
    foreach ($old in Get-ChildItem -LiteralPath $Approved -Directory | Where-Object { $_.Name -match $previous -and $_.Name -ne $folderName }) {
        Remove-Item -LiteralPath $old.FullName -Recurse -Force
        Write-Host "Replaced: $($old.Name)"
    }
}
