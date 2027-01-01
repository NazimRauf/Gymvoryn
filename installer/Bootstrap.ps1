[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$PayloadPath,
    [Parameter(Mandatory)][string]$TargetPath,
    [switch]$Apply,
    [switch]$ConfirmGymvorynBootstrap
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Bootstrap.Core.ps1')

$operator = [GymvorynDeploymentOperator]::new()
if (-not $Apply) {
    Invoke-GymvorynBootstrap -PayloadPath $PayloadPath -TargetPath $TargetPath -Apply:$false -Confirmed:$false -Operator $operator | ConvertTo-Json -Depth 4
    exit 0
}
if (-not $ConfirmGymvorynBootstrap) { throw 'Apply requires -ConfirmGymvorynBootstrap in addition to -Apply.' }
$result = Invoke-GymvorynBootstrap -PayloadPath $PayloadPath -TargetPath $TargetPath -Apply:$true -Confirmed:$true -Operator $operator
$result | ConvertTo-Json -Depth 4
