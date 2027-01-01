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

function Get-GymvorynBootstrapJournalPath {
    param([Parameter(Mandatory)][string]$TargetPath)
    $target = [System.IO.Path]::GetFullPath($TargetPath)
    $parent = Split-Path -Parent $target
    if (-not $parent -or -not (Test-Path -LiteralPath $parent -PathType Container)) {
        throw 'Installation parent must already exist before bootstrap recovery state is written.'
    }
    Assert-GymvorynNoReparseTraversal -Path $parent
    return Join-Path $parent ('.' + [System.IO.Path]::GetFileName($target) + '.gymvoryn-bootstrap.json')
}

function Write-GymvorynBootstrapJournal {
    param(
        [Parameter(Mandatory)][string]$TargetPath,
        [Parameter(Mandatory)][ValidateSet('Staging','Published','Starting','Ready','Failed','RecoveryRequired')][string]$State,
        [string]$StagePath,
        [string]$FailureCode
    )
    $journalPath = Get-GymvorynBootstrapJournalPath -TargetPath $TargetPath
    Assert-GymvorynNoReparseTraversal -Path $journalPath
    $record = [ordered]@{
        FormatVersion = 1
        TargetPath = [System.IO.Path]::GetFullPath($TargetPath)
        State = $State
        StagePath = $StagePath
        FailureCode = $FailureCode
        UpdatedUtc = [DateTimeOffset]::UtcNow.ToString('O')
    }
    $bytes = [System.Text.UTF8Encoding]::new($false).GetBytes(($record | ConvertTo-Json -Depth 4 -Compress))
    $temporary = Join-Path (Split-Path -Parent $journalPath) ('.gymvoryn-journal-' + [guid]::NewGuid().ToString('N') + '.tmp')
    try {
        $stream = [System.IO.FileStream]::new($temporary, [System.IO.FileMode]::CreateNew,
            [System.IO.FileAccess]::Write, [System.IO.FileShare]::None, 4096, [System.IO.FileOptions]::WriteThrough)
        try { $stream.Write($bytes, 0, $bytes.Length); $stream.Flush($true) }
        finally { $stream.Dispose() }
        Assert-GymvorynNoReparseTraversal -Path $journalPath
        Move-Item -LiteralPath $temporary -Destination $journalPath -Force
    }
    finally {
        [System.Security.Cryptography.CryptographicOperations]::ZeroMemory($bytes)
        if (Test-Path -LiteralPath $temporary) { Remove-Item -LiteralPath $temporary -Force }
    }
}

function Read-GymvorynBootstrapJournal {
    param([Parameter(Mandatory)][string]$TargetPath)
    $journalPath = Get-GymvorynBootstrapJournalPath -TargetPath $TargetPath
    if (-not (Test-Path -LiteralPath $journalPath -PathType Leaf)) { return $null }
    Assert-GymvorynNoReparseTraversal -Path $journalPath
    $item = Get-Item -LiteralPath $journalPath
    if ($item.Length -le 0 -or $item.Length -gt 8192) { throw 'Bootstrap recovery journal is outside its size limit.' }
    try { $record = Get-Content -LiteralPath $journalPath -Raw -Encoding utf8 | ConvertFrom-Json -ErrorAction Stop }
    catch { throw 'Bootstrap recovery journal is invalid; files and services were preserved.' }
    if ($record.FormatVersion -ne 1 -or $record.TargetPath -ne [System.IO.Path]::GetFullPath($TargetPath) -or
        $record.State -notin @('Staging','Published','Starting','Ready','Failed','RecoveryRequired')) {
        throw 'Bootstrap recovery journal does not match this installation target; files and services were preserved.'
    }
    if ($record.StagePath) {
        $parent = (Split-Path -Parent ([System.IO.Path]::GetFullPath($TargetPath))).TrimEnd([System.IO.Path]::DirectorySeparatorChar)
        $stageFull = [System.IO.Path]::GetFullPath([string]$record.StagePath)
        if ((Split-Path -Parent $stageFull).TrimEnd([System.IO.Path]::DirectorySeparatorChar) -ne $parent -or
            [System.IO.Path]::GetFileName($stageFull) -notmatch '^\.gymvoryn-stage-[0-9a-f]{32}$') {
            throw 'Bootstrap recovery journal stage path is invalid; files were preserved.'
        }
        Assert-GymvorynNoReparseTraversal -Path $stageFull
    }
    return $record
}

function Recover-GymvorynInterruptedBootstrap {
    param([Parameter(Mandatory)][string]$TargetPath, [Parameter(Mandatory)]$Operator)
    $record = Read-GymvorynBootstrapJournal -TargetPath $TargetPath
    if (-not $record) { return $false }
    if ($record.State -eq 'Staging') {
        if (Test-Path -LiteralPath $TargetPath) {
            # Atomic directory publication may have completed just before a process restart.
            Write-GymvorynBootstrapJournal -TargetPath $TargetPath -State 'Published' -StagePath $record.StagePath
            $record.State = 'Published'
        }
        else {
            if ($record.StagePath -and (Test-Path -LiteralPath $record.StagePath -PathType Container)) {
                Assert-GymvorynNoReparseTraversal -Path $record.StagePath -IncludeDescendants
                $quarantine = $record.StagePath -replace '\.gymvoryn-stage-', '.gymvoryn-interrupted-'
                if (Test-Path -LiteralPath $quarantine) {
                    throw 'An interrupted staging directory and its recovery copy both exist; no files were changed.'
                }
                Move-Item -LiteralPath $record.StagePath -Destination $quarantine
            }
            Write-GymvorynBootstrapJournal -TargetPath $TargetPath -State 'Failed' -FailureCode 'staging_interrupted_preserved'
            return $false
        }
    }
    if (-not (Test-Path -LiteralPath $TargetPath -PathType Container)) {
        Write-GymvorynBootstrapJournal -TargetPath $TargetPath -State 'RecoveryRequired' -FailureCode 'published_target_missing'
        throw 'Bootstrap journal reports published files missing; recovery is required before installation.'
    }

    # Never remove a published installation during recovery. Reconcile only the two named
    # services through the operator, then start and wait for health when publication finished
    # before a prior process could start them.
    if ($record.State -in @('Failed','RecoveryRequired')) {
        try { $Operator.StopServices($TargetPath) } catch { }
        throw 'A previous bootstrap failed after publication. Services were stopped and installation files were preserved for explicit repair.'
    }
    if ($record.State -eq 'Ready' -and $Operator.CheckHealth($TargetPath)) { return $true }
    try { $Operator.StopServices($TargetPath) } catch {
        Write-GymvorynBootstrapJournal -TargetPath $TargetPath -State 'RecoveryRequired' -FailureCode 'service_stop_failed'
        throw 'Could not safely stop managed services during bootstrap recovery; installation files were preserved.'
    }
    try { $Operator.StartServices($TargetPath) } catch {
        try { $Operator.StopServices($TargetPath) } catch { }
        Write-GymvorynBootstrapJournal -TargetPath $TargetPath -State 'RecoveryRequired' -FailureCode 'service_start_failed'
        throw 'Managed services did not restart during recovery; installation files were preserved.'
    }
    if ($Operator.CheckHealth($TargetPath)) {
        Write-GymvorynBootstrapJournal -TargetPath $TargetPath -State 'Ready' -FailureCode $null
        return $true
    }
    Write-GymvorynBootstrapJournal -TargetPath $TargetPath -State 'RecoveryRequired' -FailureCode 'published_installation_unhealthy'
    throw 'Previously published installation is unhealthy. Services were stopped and files were preserved for repair.'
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

    if (Recover-GymvorynInterruptedBootstrap -TargetPath $target -Operator $Operator) {
        return [pscustomobject]@{ Status = 'RecoveredReady'; Target = $target; WritesPerformed = $false; Blockers = @() }
    }

    $parent = Split-Path -Parent $target
    if (-not (Test-Path -LiteralPath $parent -PathType Container)) { throw 'Target parent must exist; bootstrap will not create a privileged parent tree.' }
    if (Test-Path -LiteralPath $target) { throw 'Bootstrap refuses an existing target. Use the MSI major-upgrade path; this prevents replacement or deletion of unknown customer data.' }
    $stage = Join-Path $parent ('.gymvoryn-stage-' + [guid]::NewGuid().ToString('N'))
    $published = $false
    try {
        Write-GymvorynBootstrapJournal -TargetPath $target -State 'Staging' -StagePath $stage
        New-Item -ItemType Directory -Path $stage | Out-Null
        Copy-Item -Path (Join-Path $payload '*') -Destination $stage -Recurse -Force
        Move-Item -LiteralPath $stage -Destination $target
        $published = $true
        Write-GymvorynBootstrapJournal -TargetPath $target -State 'Published' -StagePath $stage
        Write-GymvorynBootstrapJournal -TargetPath $target -State 'Starting' -StagePath $stage
        $Operator.StartServices($target)
        if (-not $Operator.CheckHealth($target)) { throw 'Service health check failed after bootstrap.' }
        Write-GymvorynBootstrapJournal -TargetPath $target -State 'Ready' -StagePath $stage
        return [pscustomobject]@{ Status = 'Ready'; Target = $target; WritesPerformed = $true; Blockers = @() }
    }
    catch {
        try { $Operator.StopServices($target) } catch { }
        try { Write-GymvorynBootstrapJournal -TargetPath $target -State $(if ($published) { 'RecoveryRequired' } else { 'Failed' }) -StagePath $stage -FailureCode 'bootstrap_operation_failed' } catch { }
        # A published target is never deleted during rollback; the service may already have
        # created durable state there. Preserve it for an explicit repair/recovery workflow.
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
