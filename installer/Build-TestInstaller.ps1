[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [ValidateScript({
        if ($_ -notmatch '^\d+\.\d+\.\d+$') { return $false }
        $parts = $_.Split('.')
        [long]$major = 0
        [long]$minor = 0
        [long]$build = 0
        return [long]::TryParse($parts[0], [ref]$major) -and
            [long]::TryParse($parts[1], [ref]$minor) -and
            [long]::TryParse($parts[2], [ref]$build) -and
            $major -le 255 -and $minor -le 255 -and $build -le 65535
    })]
    [string]$Version,
    [Parameter(Mandatory)][uri]$LocalOrigin,
    [Parameter(Mandatory)][ValidateSet('Covered', 'Exempt')][string]$WiXFeeStatus,
    [string]$WiXCoverageEvidence,
    [Parameter(Mandatory)][string]$ProductLicenseRtf,
    [switch]$AcceptWiXEula
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

if (-not $AcceptWiXEula) {
    throw 'WiX v7 requires explicit acceptance of EULA ID wix7. Review the official terms, then rerun with -AcceptWiXEula.'
}
if ($WiXFeeStatus -eq 'Covered' -and (-not $WiXCoverageEvidence -or -not (Test-Path -LiteralPath $WiXCoverageEvidence -PathType Leaf))) {
    throw 'WiX fee status Covered requires the owner-held coverage evidence file path.'
}
if ($LocalOrigin.Scheme -ne 'https' -or -not $LocalOrigin.IsLoopback -or $LocalOrigin.UserInfo -or
    $LocalOrigin.Query -or $LocalOrigin.Fragment -or $LocalOrigin.AbsolutePath -ne '/') {
    throw 'LocalOrigin must be a loopback HTTPS origin, such as https://localhost:55443/.'
}
$licensePath = (Resolve-Path -LiteralPath $ProductLicenseRtf -ErrorAction Stop).Path
if ((Get-Item -LiteralPath $licensePath).Length -gt 2MB -or
    -not (Get-Content -LiteralPath $licensePath -TotalCount 1).StartsWith('{' + [char]92 + 'rtf', [StringComparison]::Ordinal)) {
    throw 'ProductLicenseRtf must be an approved, readable RTF license file no larger than 2 MiB.'
}

$repo = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$web = Join-Path $repo 'Gymvoryn.Web'
$localProject = Join-Path $repo 'Gymvoryn.Local.API\Gymvoryn.Local.API.csproj'
$workerProject = Join-Path $repo 'Gymvoryn.Devices.Worker\Gymvoryn.Devices.Worker.csproj'
$wixProject = Join-Path $PSScriptRoot 'Gymvoryn.Setup.wixproj'
if (-not (Test-Path (Join-Path $web 'node_modules')) -or -not (Test-Path $wixProject)) {
    throw 'Frontend packages or WiX project are unavailable. Restore tools through the approved process before packaging.'
}

$runId = [guid]::NewGuid().ToString('N')
$work = Join-Path $PSScriptRoot ("obj\package-$runId")
$localOut = Join-Path $work 'LocalApi'
$workerOut = Join-Path $work 'DeviceWorker'
$setupOut = Join-Path $localOut 'Setup'
$shortcutOut = Join-Path $work 'Shortcuts'
$output = Join-Path $repo 'artifacts\installer'
New-Item -ItemType Directory -Force -Path $localOut, $workerOut, $shortcutOut, $output | Out-Null

$previousGymMode = $env:VITE_GYM_MODE
try {
    $env:VITE_GYM_MODE = 'local'
    Push-Location $web
    try {
        & npm.cmd run build
        if ($LASTEXITCODE -ne 0) { throw "Gym Web local production build failed with exit code $LASTEXITCODE." }
    }
    finally { Pop-Location }
}
finally { $env:VITE_GYM_MODE = $previousGymMode }

& dotnet publish $localProject --configuration Release --runtime win-x64 --self-contained true `
    --output $localOut -p:PublishSingleFile=false -p:PublishTrimmed=false
if ($LASTEXITCODE -ne 0) { throw "Local API publish failed with exit code $LASTEXITCODE." }
& dotnet publish $workerProject --configuration Release --runtime win-x64 --self-contained true `
    --output $workerOut -p:PublishSingleFile=false -p:PublishTrimmed=false
if ($LASTEXITCODE -ne 0) { throw "Device Worker publish failed with exit code $LASTEXITCODE." }

# Ship the reviewed, explicit-authorization bootstrap handoff with the MSI. The package
# still installs services disabled; this does not run PowerShell or mutate machine state.
New-Item -ItemType Directory -Force -Path $setupOut | Out-Null
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Bootstrap.ps1') -Destination (Join-Path $setupOut 'Bootstrap.ps1')
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Bootstrap.Core.ps1') -Destination (Join-Path $setupOut 'Bootstrap.Core.ps1')
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'README.md') -Destination (Join-Path $setupOut 'README.md')

$webOutput = Join-Path $web 'dist'
if (-not (Test-Path (Join-Path $webOutput 'index.html') -PathType Leaf)) { throw 'Local Gym Web output is missing index.html.' }
$webRoot = Join-Path $localOut 'wwwroot'
New-Item -ItemType Directory -Force -Path $webRoot | Out-Null
Copy-Item -Path (Join-Path $webOutput '*') -Destination $webRoot -Recurse -Force
Remove-Item -LiteralPath (Join-Path $localOut 'appsettings.Development.json') -Force -ErrorAction SilentlyContinue

foreach ($required in @(
    (Join-Path $localOut 'Gymvoryn.Local.API.exe'),
    (Join-Path $workerOut 'Gymvoryn.Devices.Worker.exe'),
    (Join-Path $webRoot 'index.html')
)) {
    if (-not (Test-Path -LiteralPath $required -PathType Leaf)) { throw "Required published file is missing: $required" }
}
foreach ($root in @($localOut, $workerOut)) {
    $forbidden = Get-ChildItem -LiteralPath $root -Recurse -File | Where-Object {
        $_.Name -match '^(secrets(\..*)?\.json|appsettings\..*\.Local\.json)$' -or
        $_.Extension -in @('.pfx', '.p12', '.pem', '.key') -or $_.Name -like '.env*'
    }
    if ($forbidden) { throw "Publish output contains a credential or local override file: $($forbidden[0].Name)." }
}

$shortcut = "[InternetShortcut]`r`nURL=$($LocalOrigin.AbsoluteUri)`r`n"
Set-Content -LiteralPath (Join-Path $shortcutOut 'Gymvoryn.url') -Value $shortcut -Encoding ascii

# This is an unsigned test MSI. WiX terms are deliberately not accepted or
# fee status assumed by the project; the caller has made both decisions above.
& dotnet build $wixProject --configuration Release `
    "-p:AcceptEula=wix7" "-p:PackageVersion=$Version" `
    "-p:LocalApiPublishRoot=$localOut" "-p:DeviceWorkerPublishRoot=$workerOut" `
    "-p:ShortcutRoot=$shortcutOut" "-p:ProductLicenseRtf=$licensePath"
if ($LASTEXITCODE -ne 0) { throw "WiX packaging failed with exit code $LASTEXITCODE." }

$built = Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'bin\Release') -Filter 'Gymvoryn.Setup.msi' -File -Recurse |
    Sort-Object LastWriteTimeUtc -Descending | Select-Object -First 1
if (-not $built) { throw 'WiX build succeeded but did not produce Gymvoryn.Setup.msi.' }
$artifact = Join-Path $output "Gymvoryn-Test-$Version-unsigned.msi"
if (Test-Path -LiteralPath $artifact) { throw "Refusing to overwrite existing installer artifact: $artifact" }
Copy-Item -LiteralPath $built.FullName -Destination $artifact
$hash = (Get-FileHash -LiteralPath $artifact -Algorithm SHA256).Hash
Write-Output "Unsigned test MSI: $artifact"
Write-Output "SHA-256: $hash"
Write-Output 'The MSI installs both Windows services disabled. It is not operational until protected database/TLS configuration and migration readiness are independently provisioned and qualified.'
Write-Output 'The packaged operator handoff is under Local API\Setup\Bootstrap.ps1; run it only from an elevated owner-approved PowerShell session after reviewing installer\README.md.'
