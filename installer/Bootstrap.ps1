[CmdletBinding()]
param(
    [string]$PayloadPath,
    [string]$TargetPath,
    [switch]$Apply,
    [switch]$ConfirmGymvorynBootstrap,
    [switch]$ProvisionServiceIdentity,
    [switch]$ProvisionLocalDeployment,
    [switch]$InitializeServices,
    [switch]$InitializeInstallation
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Bootstrap.Core.ps1')

if ($InitializeInstallation) {
    if ($ProvisionServiceIdentity -or $ProvisionLocalDeployment -or $InitializeServices -or $Apply) {
        throw 'Full installation initialization is a separate explicit post-MSI operation.'
    }
    if (-not $ConfirmGymvorynBootstrap) { throw 'Full installation initialization requires -ConfirmGymvorynBootstrap.' }
    if (-not $TargetPath -or -not [IO.Path]::IsPathFullyQualified($TargetPath)) {
        throw 'Full installation initialization requires the absolute existing MSI installation directory.'
    }
    $target = (Resolve-Path -LiteralPath $TargetPath -ErrorAction Stop).Path
    Assert-GymvorynNoReparseTraversal -Path $target -IncludeDescendants
    $api = Join-Path $target 'Local API\Gymvoryn.Local.API.exe'
    if (-not (Test-Path -LiteralPath $api -PathType Leaf)) { throw 'Installed Local API executable is unavailable.' }
    $operator = [GymvorynDeploymentOperator]::new()
    $result = Invoke-GymvorynPostMsiInitialization -TargetPath $target -Operator $operator `
        -Migrate { $null = & $api --migrate-local-as-final-service-identity --authorize-local-migration --confirm-local-migration; $LASTEXITCODE } `
        -Complete { $null = & $api --complete-local-initialization --authorize-local-initialization --confirm-local-initialization; $LASTEXITCODE }
    $result | ConvertTo-Json -Depth 3
    exit 0
}

if ($InitializeServices) {
    if ($ProvisionServiceIdentity -or $ProvisionLocalDeployment -or $InitializeInstallation -or $Apply) {
        throw 'Service initialization is a separate explicit post-configuration action.'
    }
    if (-not $ConfirmGymvorynBootstrap) { throw 'Service initialization requires -ConfirmGymvorynBootstrap.' }
    if (-not $TargetPath -or -not [IO.Path]::IsPathFullyQualified($TargetPath)) {
        throw 'Service initialization requires the absolute existing MSI installation directory.'
    }
    $target = (Resolve-Path -LiteralPath $TargetPath -ErrorAction Stop).Path
    Assert-GymvorynNoReparseTraversal -Path $target -IncludeDescendants
    $operator = [GymvorynDeploymentOperator]::new()
    $operator.ValidateDeployment($target)
    $operator.StartServices($target)
    if (-not $operator.CheckHealth($target)) {
        try { $operator.StopServices($target) } catch { }
        throw 'Service initialization failed final health checks. Application files and database state were preserved; services were stopped.'
    }
    [pscustomobject]@{ Status = 'Ready'; Services = @('GymvorynLocalApi','GymvorynDeviceWorker'); Health = 'verified'; CustomerDataPreserved = $true } | ConvertTo-Json -Depth 3
    exit 0
}

if ($ProvisionServiceIdentity -or $ProvisionLocalDeployment) {
    if (-not $ConfirmGymvorynBootstrap) { throw 'This privileged bootstrap operation requires -ConfirmGymvorynBootstrap.' }
    if (-not $TargetPath -or -not [IO.Path]::IsPathFullyQualified($TargetPath)) {
        throw 'Service identity provisioning requires the absolute existing MSI installation directory.'
    }
    $target = (Resolve-Path -LiteralPath $TargetPath -ErrorAction Stop).Path
    Assert-GymvorynNoReparseTraversal -Path $target
    $api = Join-Path $target 'Local API\Gymvoryn.Local.API.exe'
    if (-not (Test-Path -LiteralPath $api -PathType Leaf)) { throw 'Installed Local API executable is unavailable.' }
    if ($ProvisionServiceIdentity -and $ProvisionLocalDeployment) {
        throw 'Run service identity provisioning first, then provide protected local deployment configuration as a separate confirmed step.'
    }
    if ($ProvisionServiceIdentity) {
        # No password or credential is sent to the child process. It generates the service
        # password in protected memory and configures only the two disabled installed services.
        & $api --provision-local-service-identity --authorize-service-identity --confirm-service-identity
    }
    else {
        # Database connection strings are entered through the child process's hidden console
        # prompt. Only non-secret paths/status are emitted and the services remain disabled.
        & $api --provision-local-deployment --authorize-local-deployment --confirm-local-deployment
    }
    if ($LASTEXITCODE -ne 0) { throw "Gymvoryn protected deployment bootstrap failed with exit code $LASTEXITCODE." }
    exit 0
}

if (-not $PayloadPath -or -not $TargetPath) {
    throw 'Supply PayloadPath and TargetPath for staged bootstrap validation, or use the explicit ProvisionServiceIdentity mode.'
}

$operator = [GymvorynDeploymentOperator]::new()
if (-not $Apply) {
    Invoke-GymvorynBootstrap -PayloadPath $PayloadPath -TargetPath $TargetPath -Apply:$false -Confirmed:$false -Operator $operator | ConvertTo-Json -Depth 4
    exit 0
}
if (-not $ConfirmGymvorynBootstrap) { throw 'Apply requires -ConfirmGymvorynBootstrap in addition to -Apply.' }
$result = Invoke-GymvorynBootstrap -PayloadPath $PayloadPath -TargetPath $TargetPath -Apply:$true -Confirmed:$true -Operator $operator
$result | ConvertTo-Json -Depth 4
