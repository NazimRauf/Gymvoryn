Set-StrictMode -Version Latest

function Test-GymvorynBootstrapTarget {
    param([Parameter(Mandatory)][string]$TargetPath)
    if (-not [System.IO.Path]::IsPathFullyQualified($TargetPath)) { throw 'Target path must be absolute.' }
    $full = [System.IO.Path]::GetFullPath($TargetPath)
    if ($full.TrimEnd([System.IO.Path]::DirectorySeparatorChar) -eq [System.IO.Path]::GetPathRoot($full).TrimEnd([System.IO.Path]::DirectorySeparatorChar)) {
        throw 'A filesystem root cannot be an installation target.'
    }
    return $full
}

function Assert-GymvorynNoReparseTraversal {
    param([Parameter(Mandatory)][string]$Path, [switch]$IncludeDescendants)
    $current = [System.IO.Path]::GetFullPath($Path)
    while ($current) {
        if (Test-Path -LiteralPath $current) {
            if ((Get-Item -LiteralPath $current -Force).Attributes.HasFlag([IO.FileAttributes]::ReparsePoint)) {
                throw "Reparse-point traversal is rejected: $current"
            }
        }
        $next = Split-Path -Parent $current
        if (-not $next -or $next -eq $current) { break }
        $current = $next
    }
    if ($IncludeDescendants) {
        Get-ChildItem -LiteralPath $Path -Force -Recurse | ForEach-Object {
            if ($_.Attributes.HasFlag([IO.FileAttributes]::ReparsePoint)) { throw "Reparse-point payload is rejected: $($_.FullName)" }
        }
    }
}

function Invoke-GymvorynBootstrap {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$PayloadPath,
        [Parameter(Mandatory)][string]$TargetPath,
        [Parameter(Mandatory)][bool]$Apply,
        [Parameter(Mandatory)][bool]$Confirmed,
        [Parameter(Mandatory)]$Operator
    )
    $target = Test-GymvorynBootstrapTarget $TargetPath
    if (-not (Test-Path -LiteralPath $PayloadPath -PathType Container)) { throw 'Installer payload directory is missing.' }
    $payload = (Resolve-Path -LiteralPath $PayloadPath).Path
    Assert-GymvorynNoReparseTraversal -Path $payload -IncludeDescendants
    Assert-GymvorynNoReparseTraversal -Path (Split-Path -Parent $target)
    foreach ($name in @('Gymvoryn.Local.API.exe', 'Gymvoryn.Devices.Worker.exe')) {
        if (-not (Test-Path -LiteralPath (Join-Path $payload $name) -PathType Leaf)) { throw "Required payload is missing: $name" }
    }
    if (-not $Apply) {
        return [pscustomobject]@{ Status = 'Validated'; Target = $target; WritesPerformed = $false; Blockers = @('Service/database/TLS readiness must be checked by an approved deployment operator.') }
    }
    if (-not $Confirmed) { throw 'Apply mode requires explicit owner confirmation.' }
    if (-not $Operator -or -not $Operator.PSObject.Methods['ValidateDeployment'] -or
        -not $Operator.PSObject.Methods['StartServices'] -or -not $Operator.PSObject.Methods['CheckHealth'] -or
        -not $Operator.PSObject.Methods['StopServices']) {
        throw 'A deployment operator with validation, start, health and rollback methods is required.'
    }
    $Operator.ValidateDeployment($target)

    $parent = Split-Path -Parent $target
    if (-not (Test-Path -LiteralPath $parent -PathType Container)) { throw 'Target parent must exist; bootstrap will not create a privileged parent tree.' }
    if (Test-Path -LiteralPath $target) { throw 'Bootstrap refuses an existing target. Use the MSI major-upgrade path; this prevents replacement or deletion of unknown customer data.' }
    $stage = Join-Path $parent ('.gymvoryn-stage-' + [guid]::NewGuid().ToString('N'))
    $published = $false
    try {
        New-Item -ItemType Directory -Path $stage | Out-Null
        Copy-Item -Path (Join-Path $payload '*') -Destination $stage -Recurse -Force
        Move-Item -LiteralPath $stage -Destination $target
        $published = $true
        $Operator.StartServices($target)
        if (-not $Operator.CheckHealth($target)) { throw 'Service health check failed after bootstrap.' }
        return [pscustomobject]@{ Status = 'Ready'; Target = $target; WritesPerformed = $true; Blockers = @() }
    }
    catch {
        try { $Operator.StopServices($target) } catch { }
        if ($published -and (Test-Path -LiteralPath $target)) { Remove-Item -LiteralPath $target -Recurse -Force }
        throw
    }
    finally { if (Test-Path -LiteralPath $stage) { Remove-Item -LiteralPath $stage -Recurse -Force } }
}

class GymvorynDeploymentOperator {
    [void] ValidateDeployment([string]$Target) { throw 'No qualified protected database configuration, TLS certificate, or migration-authorization provider is configured. Bootstrap refused.' }
    [void] StartServices([string]$Target) { throw 'Service start is not configured.' }
    [bool] CheckHealth([string]$Target) { return $false }
    [void] StopServices([string]$Target) { }
}
