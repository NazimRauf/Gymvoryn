[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Bootstrap.Core.ps1')

$localIdentity = '.\GymvorynService'
$qualifiedIdentity = $env:COMPUTERNAME + '\GymvorynService'
$normalizedIdentity = Assert-GymvorynSharedServiceIdentity -Expected $localIdentity `
    -LocalApi $localIdentity -DeviceWorker $qualifiedIdentity
if ($normalizedIdentity -ne $qualifiedIdentity.ToUpperInvariant()) { throw 'Equivalent local identity names did not normalize consistently.' }

try {
    Assert-GymvorynSharedServiceIdentity -Expected '.\GymvorynService' `
        -LocalApi '.\GymvorynService' -DeviceWorker '.\GymvorynOtherService'
    throw 'Different service identities unexpectedly passed preflight.'
} catch { if ($_.Exception.Message -notmatch 'same explicitly provisioned') { throw } }

try {
    Assert-GymvorynSharedServiceIdentity -Expected 'EXAMPLE\GymvorynSvc$' `
        -LocalApi 'EXAMPLE\GymvorynSvc$' -DeviceWorker 'EXAMPLE\OtherSvc$'
    throw 'Different gMSAs unexpectedly passed preflight.'
} catch { if ($_.Exception.Message -notmatch 'same explicitly provisioned') { throw } }

try {
    ConvertTo-GymvorynServiceIdentity 'NT SERVICE\GymvorynShared' | Out-Null
    throw 'Shared virtual service identity unexpectedly passed validation.'
} catch { if ($_.Exception.Message -notmatch 'dedicated account') { throw } }

try {
    Get-GymvorynBootstrapPreflight -ConfigurationPath (Join-Path $env:TEMP 'gymvoryn-missing-protected-config.json') `
        -TlsCertificateThumbprint ('A' * 64) -ExpectedRuntimeRole 'gym_local' -ExpectedMigrationRole 'gym_local_setup' `
        -ExpectedServiceIdentity $localIdentity -LocalApiServiceIdentity $localIdentity -DeviceWorkerServiceIdentity $localIdentity | Out-Null
    throw 'Missing protected configuration unexpectedly passed preflight.'
} catch { if ($_.Exception.Message -notmatch 'configuration file is unavailable') { throw } }

class FakeBootstrapOperator {
    [int]$ValidateCalls = 0
    [int]$StartCalls = 0
    [int]$HealthCalls = 0
    [int]$StopCalls = 0
    [bool]$Healthy = $true
    [System.Collections.Generic.List[string]]$Actions = [System.Collections.Generic.List[string]]::new()
    [void] ValidateDeployment([string]$Target) { $this.ValidateCalls++; $this.Actions.Add('validate') }
    [void] StartServices([string]$Target) { $this.StartCalls++; $this.Actions.Add('start') }
    [bool] CheckHealth([string]$Target) { $this.HealthCalls++; $this.Actions.Add('health'); return $this.Healthy }
    [void] StopServices([string]$Target) { $this.StopCalls++; $this.Actions.Add('stop') }
}

$root = Join-Path $env:TEMP ('gymvoryn-bootstrap-test-' + [guid]::NewGuid().ToString('N'))
$payload = Join-Path $root 'payload'
$target = Join-Path $root 'install'
New-Item -ItemType Directory -Path $payload -Force | Out-Null
Set-Content -LiteralPath (Join-Path $payload 'Gymvoryn.Local.API.exe') -Value 'synthetic' -Encoding ascii
Set-Content -LiteralPath (Join-Path $payload 'Gymvoryn.Devices.Worker.exe') -Value 'synthetic' -Encoding ascii

try {
    $fake = [FakeBootstrapOperator]::new()
    $plan = Invoke-GymvorynBootstrap -PayloadPath $payload -TargetPath $target -Apply:$false -Confirmed:$false -Operator $fake
    if ($plan.Status -ne 'Validated' -or $plan.WritesPerformed -or $fake.ValidateCalls -ne 0) { throw 'Plan mode must not write or call deployment operators.' }

    try {
        Invoke-GymvorynBootstrap -PayloadPath $payload -TargetPath $target -Apply:$true -Confirmed:$false -Operator $fake | Out-Null
        throw 'Unconfirmed apply unexpectedly succeeded.'
    } catch { if ($_.Exception.Message -notmatch 'explicit owner confirmation') { throw } }
    if (Test-Path -LiteralPath $target) { throw 'Unconfirmed apply changed the target.' }

    $ready = Invoke-GymvorynBootstrap -PayloadPath $payload -TargetPath $target -Apply:$true -Confirmed:$true -Operator $fake
    if ($ready.Status -ne 'Ready' -or $fake.StartCalls -ne 1 -or $fake.HealthCalls -ne 1) { throw 'Fake successful apply path failed.' }
    if (-not (Test-Path -LiteralPath (Join-Path $target 'Gymvoryn.Local.API.exe'))) { throw 'Payload was not atomically published.' }

    $failedTarget = Join-Path $root 'failed-install'
    $unhealthy = [FakeBootstrapOperator]::new()
    $unhealthy.Healthy = $false
    try {
        Invoke-GymvorynBootstrap -PayloadPath $payload -TargetPath $failedTarget -Apply:$true -Confirmed:$true -Operator $unhealthy | Out-Null
        throw 'Unhealthy apply unexpectedly succeeded.'
    } catch { if ($_.Exception.Message -notmatch 'health check failed') { throw } }
    if (-not (Test-Path -LiteralPath (Join-Path $failedTarget 'Gymvoryn.Local.API.exe')) -or $unhealthy.StopCalls -ne 1) {
        throw 'Failed apply did not stop services while preserving the published installation for repair.'
    }
    $failedJournal = Read-GymvorynBootstrapJournal -TargetPath $failedTarget
    if ($failedJournal.State -ne 'RecoveryRequired') { throw 'Failed apply did not persist an explicit recovery-required state.' }
    $recoveryOperator = [FakeBootstrapOperator]::new()
    try {
        Invoke-GymvorynBootstrap -PayloadPath $payload -TargetPath $failedTarget -Apply:$true -Confirmed:$true -Operator $recoveryOperator | Out-Null
        throw 'A recovery-required installation unexpectedly entered another install operation.'
    } catch { if ($_.Exception.Message -notmatch 'explicit repair') { throw } }
    if (-not (Test-Path -LiteralPath (Join-Path $failedTarget 'Gymvoryn.Local.API.exe'))) { throw 'Recovery discarded published files.' }

    $interruptedTarget = Join-Path $root 'interrupted-install'
    $interruptedStage = Join-Path $root ('.gymvoryn-stage-' + [guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $interruptedStage | Out-Null
    Set-Content -LiteralPath (Join-Path $interruptedStage 'partial-customer-state.bin') -Value 'preserve' -Encoding ascii
    Write-GymvorynBootstrapJournal -TargetPath $interruptedTarget -State 'Staging' -StagePath $interruptedStage
    $recovered = Invoke-GymvorynBootstrap -PayloadPath $payload -TargetPath $interruptedTarget -Apply:$true -Confirmed:$true -Operator ([FakeBootstrapOperator]::new())
    $quarantine = $interruptedStage -replace '\.gymvoryn-stage-', '.gymvoryn-interrupted-'
    if ($recovered.Status -ne 'Ready' -or
        -not (Test-Path -LiteralPath (Join-Path $quarantine 'partial-customer-state.bin'))) {
        throw 'Interrupted staging recovery did not quarantine and preserve the prior stage before retry.'
    }

    try {
        Invoke-GymvorynBootstrap -PayloadPath $payload -TargetPath $target -Apply:$true -Confirmed:$true -Operator $fake | Out-Null
        throw 'Existing target unexpectedly replaced.'
    } catch { if ($_.Exception.Message -notmatch 'existing target') { throw } }

    $realAdapter = [GymvorynDeploymentOperator]::new()
    $realAdapterBlocked = $false
    try {
        Invoke-GymvorynBootstrap -PayloadPath $payload -TargetPath (Join-Path $root 'blocked-install') -Apply:$true -Confirmed:$true -Operator $realAdapter | Out-Null
    } catch { $realAdapterBlocked = $true }
    if (-not $realAdapterBlocked -or (Test-Path -LiteralPath (Join-Path $root 'blocked-install'))) {
        throw 'Concrete operator did not fail closed before touching the unavailable service installation.'
    }

    $initialization = [FakeBootstrapOperator]::new()
    $completed = Invoke-GymvorynPostMsiInitialization -TargetPath (Join-Path $root 'full-init') -Operator $initialization `
        -Migrate { $initialization.Actions.Add('migrate'); 0 } -Complete { $initialization.Actions.Add('complete'); 0 }
    if ($completed.Status -ne 'Ready' -or
        ($initialization.Actions -join ',') -ne 'validate,migrate,start,health,complete') {
        throw 'Full post-MSI initialization did not validate, migrate, start, health-check, and complete in order.'
    }

    $migrationRejected = [FakeBootstrapOperator]::new()
    try {
        Invoke-GymvorynPostMsiInitialization -TargetPath (Join-Path $root 'failed-migration') -Operator $migrationRejected `
            -Migrate { 23 } -Complete { throw 'Completion must not run after failed migration.' } | Out-Null
        throw 'Failed migration unexpectedly advanced service startup.'
    } catch { if ($_.Exception.Message -notmatch 'migration exited') { throw } }
    if (($migrationRejected.Actions -join ',') -ne 'validate,stop') { throw 'Failed migration started services or skipped safe stop handling.' }

    $readinessRejected = [FakeBootstrapOperator]::new()
    $readinessRejected.Healthy = $false
    try {
        Invoke-GymvorynPostMsiInitialization -TargetPath (Join-Path $root 'failed-health') -Operator $readinessRejected `
            -Migrate { 0 } -Complete { throw 'Completion must not run after readiness failure.' } | Out-Null
        throw 'Unhealthy services unexpectedly completed initialization.'
    } catch { if ($_.Exception.Message -notmatch 'readiness failed') { throw } }
    if (($readinessRejected.Actions -join ',') -ne 'validate,start,health,stop') { throw 'Readiness failure did not stop the named services before preserving installation state.' }

    $completionRejected = [FakeBootstrapOperator]::new()
    try {
        Invoke-GymvorynPostMsiInitialization -TargetPath (Join-Path $root 'failed-completion') -Operator $completionRejected `
            -Migrate { 0 } -Complete { 29 } | Out-Null
        throw 'Failed retry-secret cleanup unexpectedly reported initialization ready.'
    } catch { if ($_.Exception.Message -notmatch 'completion exited') { throw } }
    if (($completionRejected.Actions -join ',') -ne 'validate,start,health,stop') { throw 'Failed initialization completion did not stop services for recovery.' }
    Write-Output 'Bootstrap fake-adapter tests passed; no Windows services, ACLs, certificates, or databases were touched.'
}
finally { Remove-Item -LiteralPath $root -Recurse -Force -ErrorAction SilentlyContinue }
