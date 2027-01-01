[CmdletBinding()]
param(
    [string]$PayloadPath,
    [string]$TargetPath,
    [switch]$Apply,
    [switch]$ConfirmGymvorynBootstrap,
    [switch]$ProvisionServiceIdentity
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Bootstrap.Core.ps1')

if ($ProvisionServiceIdentity) {
    if (-not $ConfirmGymvorynBootstrap) { throw 'Service identity provisioning requires -ConfirmGymvorynBootstrap.' }
    if (-not $TargetPath -or -not [IO.Path]::IsPathFullyQualified($TargetPath)) {
        throw 'Service identity provisioning requires the absolute existing MSI installation directory.'
    }
    $target = (Resolve-Path -LiteralPath $TargetPath -ErrorAction Stop).Path
    Assert-GymvorynNoReparseTraversal -Path $target
    $api = Join-Path $target 'Local API\Gymvoryn.Local.API.exe'
    if (-not (Test-Path -LiteralPath $api -PathType Leaf)) { throw 'Installed Local API executable is unavailable.' }
    # No password or credential is sent to the child process. It generates the service
    # password in protected memory and configures only the two disabled installed services.
    & $api --provision-local-service-identity --authorize-service-identity --confirm-service-identity
    if ($LASTEXITCODE -ne 0) { throw "Local service identity provisioning failed with exit code $LASTEXITCODE." }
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
