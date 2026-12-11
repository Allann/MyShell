param(
    # The published folder the Containerfile copies into the image.
    [Parameter(Mandatory)] [string]$Published,
    [Parameter(Mandatory)] [string]$Containerfile
)
# Prints a SHA-256 of a widget image's inputs: each published file's relative path and content, then the Containerfile.
# Timestamps are ignored, so republishing unchanged code gives the same id. Podman image ids are not used: they change
# whenever Podman's build cache is lost, as it is after the runtime replaces an installation.
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath($Published).TrimEnd('\', '/')
$lines = Get-ChildItem -LiteralPath $root -Recurse -File |
    ForEach-Object { $_.FullName.Substring($root.Length + 1).Replace('\', '/') + ':' + (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash } |
    Sort-Object -CaseSensitive
$lines += 'Containerfile:' + (Get-FileHash -LiteralPath $Containerfile -Algorithm SHA256).Hash
$sha = [Security.Cryptography.SHA256]::Create()
try { $digest = $sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($lines -join "`n")) } finally { $sha.Dispose() }
-join ($digest | ForEach-Object { $_.ToString('x2') })
