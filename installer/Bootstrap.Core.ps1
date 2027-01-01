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

function ConvertTo-GymvorynServiceIdentity {
    param([Parameter(Mandatory)][string]$Identity)
    $value = $Identity.Trim()
    if ($value -match '^\.\\([A-Za-z][A-Za-z0-9_.-]{0,19})$') {
        return ($env:COMPUTERNAME + '\' + $Matches[1]).ToUpperInvariant()
    }
    if ($value -match '^[A-Za-z0-9.-]{1,63}\\([A-Za-z][A-Za-z0-9_.-]{0,19})$') {
        return $value.ToUpperInvariant()
    }
    if ($value -match '^[A-Za-z0-9.-]{1,63}\\([A-Za-z][A-Za-z0-9_.-]{0,59}\$$)') {
        return $value.ToUpperInvariant()
    }
    throw 'Service identity must be an explicitly provisioned local named account or a domain gMSA.'
}

function Assert-GymvorynSharedServiceIdentity {
    param(
        [Parameter(Mandatory)][string]$Expected,
        [Parameter(Mandatory)][string]$LocalApi,
        [Parameter(Mandatory)][string]$DeviceWorker
    )
    $normalizedExpected = ConvertTo-GymvorynServiceIdentity $Expected
    $normalizedApi = ConvertTo-GymvorynServiceIdentity $LocalApi
    $normalizedWorker = ConvertTo-GymvorynServiceIdentity $DeviceWorker
    if ($normalizedExpected -ne $normalizedApi -or $normalizedExpected -ne $normalizedWorker) {
        throw 'Both services must use the same explicitly provisioned dedicated account.'
    }
    return $normalizedExpected
}

function Get-GymvorynBootstrapPreflight {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$ConfigurationPath,
        [Parameter(Mandatory)][string]$TlsCertificateThumbprint,
        [Parameter(Mandatory)][string]$ExpectedRuntimeRole,
        [Parameter(Mandatory)][string]$ExpectedMigrationRole,
        [Parameter(Mandatory)][string]$ExpectedServiceIdentity,
        [Parameter(Mandatory)][string]$LocalApiServiceIdentity,
        [Parameter(Mandatory)][string]$DeviceWorkerServiceIdentity
    )
    # This provider only inspects already provisioned inputs. It never creates accounts,
    # certificates, secrets, ACLs, services, or databases. Apply remains blocked until a
    # complete installation-scoped backup, authorized migration and service recovery workflow exist.
    if ([Environment]::OSVersion.Platform -ne [PlatformID]::Win32NT) { throw 'Windows deployment preflight is supported only on Windows.' }
    if (-not [System.IO.Path]::IsPathFullyQualified($ConfigurationPath) -or
        -not (Test-Path -LiteralPath $ConfigurationPath -PathType Leaf)) { throw 'Protected configuration file is unavailable.' }
    Assert-GymvorynNoReparseTraversal -Path $ConfigurationPath
    if ($TlsCertificateThumbprint -notmatch '^(?i)[0-9a-f]{64}$') { throw 'TLS certificate identifier must be a SHA-256 certificate fingerprint.' }
    if ($ExpectedRuntimeRole -notmatch '^gym_(local|cloud)$' -or $ExpectedMigrationRole -notmatch '^gym_(local|cloud)_setup$') {
        throw 'Database role names are not an approved runtime/setup pair.'
    }
    $serviceIdentity = Assert-GymvorynSharedServiceIdentity -Expected $ExpectedServiceIdentity `
        -LocalApi $LocalApiServiceIdentity -DeviceWorker $DeviceWorkerServiceIdentity
    $certificate = Get-ChildItem Cert:\LocalMachine\My | Where-Object {
        $sha256 = [Security.Cryptography.SHA256]::Create()
        try { $fingerprint = [BitConverter]::ToString($sha256.ComputeHash($_.RawData)).Replace('-', '') }
        finally { $sha256.Dispose() }
        $fingerprint -ieq $TlsCertificateThumbprint -and $_.HasPrivateKey -and
        $_.NotBefore -le [DateTime]::Now -and $_.NotAfter -gt [DateTime]::Now
    } | Select-Object -First 1
    if (-not $certificate) { throw 'A current machine TLS certificate with an accessible private key is required.' }
    $identity = [Security.Principal.WindowsIdentity]::GetCurrent().Name
    if ((ConvertTo-GymvorynServiceIdentity $identity) -ne $serviceIdentity) {
        throw 'Bootstrap must run under the intended service identity to validate current-user protected configuration and installation-key enrollment.'
    }
    return [pscustomobject]@{
        Status = 'InputsPresentButNotAuthorizedForApply'
        RuntimeRole = $ExpectedRuntimeRole
        MigrationRole = $ExpectedMigrationRole
        ServiceIdentity = $serviceIdentity
        CertificateThumbprint = $certificate.Thumbprint
        CanApply = $false
        Blocker = 'No reviewed protected-config decoder or restricted migration executor is wired; input inspection does not authorize migration or service changes.'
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
        return [pscustomobject]@{ Status = 'Validated'; Target = $target; WritesPerformed = $false; Blockers = @('Run the confirmed service identity and protected configuration bootstrap stages; complete installation backup and authorized migration providers remain unavailable.') }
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
    [void] ValidateDeployment([string]$Target) { throw 'No complete installation-scoped pre-migration backup source or qualified migration/service recovery workflow is configured. Bootstrap refused.' }
    [void] StartServices([string]$Target) { throw 'Service start is not configured.' }
    [bool] CheckHealth([string]$Target) { return $false }
    [void] StopServices([string]$Target) { }
}
