[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$wxsPath = Join-Path $PSScriptRoot 'Package.wxs'
$projectPath = Join-Path $PSScriptRoot 'Gymvoryn.Setup.wixproj'
$buildPath = Join-Path $PSScriptRoot 'Build-TestInstaller.ps1'

function Read-SafeXml([string]$Path) {
    $settings = [System.Xml.XmlReaderSettings]::new()
    $settings.DtdProcessing = [System.Xml.DtdProcessing]::Prohibit
    $settings.XmlResolver = $null
    $reader = [System.Xml.XmlReader]::Create($Path, $settings)
    try {
        $document = [System.Xml.XmlDocument]::new()
        $document.XmlResolver = $null
        $document.Load($reader)
        return $document
    }
    finally { $reader.Dispose() }
}

$project = Read-SafeXml $projectPath
$wxs = Read-SafeXml $wxsPath
$buildTokens = $null
$parseErrors = $null
[System.Management.Automation.Language.Parser]::ParseFile($buildPath, [ref]$buildTokens, [ref]$parseErrors) | Out-Null
if ($parseErrors.Count -gt 0) { throw "Build script PowerShell parse failed: $($parseErrors[0].Message)" }

if ($project.Project.Sdk -ne 'WixToolset.Sdk/7.0.1') { throw 'WiX SDK version is not pinned to the reviewed 7.0.1 release.' }
if (-not ($project.Project.ItemGroup.PackageReference | Where-Object { $_.Include -eq 'WixToolset.UI.wixext' -and $_.Version -eq '7.0.1' })) {
    throw 'Pinned WiX UI extension package reference is missing.'
}
$ns = [System.Xml.XmlNamespaceManager]::new($wxs.NameTable)
$ns.AddNamespace('w', 'http://wixtoolset.org/schemas/v4/wxs')
$services = $wxs.SelectNodes('//w:ServiceInstall', $ns)
if ($services.Count -ne 2 -or @($services | Where-Object { $_.Start -ne 'disabled' }).Count -ne 0) {
    throw 'Expected exactly two disabled services; no service may auto-start from this test package.'
}
if (@($services | Where-Object { $_.Account -ne 'NT AUTHORITY\LocalService' }).Count -ne 0) {
    throw 'Unexpected service account; review and explicitly qualify the service identity before changing it.'
}
if ($wxs.OuterXml -match '(?i)(password|secret|connectionstring)\s*=') { throw 'WiX source must not embed credentials or connection strings.' }
if ($wxs.OuterXml -notmatch 'DowngradeErrorMessage' -or $wxs.OuterXml -notmatch 'Remove="uninstall"') {
    throw 'Upgrade or uninstall service cleanup authoring is missing.'
}
if ($wxs.OuterXml -notmatch 'WixUILicenseRtf') { throw 'An approved product license input must be required for the wizard.' }
if ($buildPath -notmatch 'Build-TestInstaller') { throw 'Unexpected packaging script.' }

Write-Output 'Installer XML parses with DTD disabled.'
Write-Output 'WiX 7.0.1 SDK/UI package versions are pinned.'
Write-Output 'Both service registrations are disabled and use the declared least-privilege built-in account.'
Write-Output 'No credential fields are embedded; MSI compilation/install is not performed by this validation.'
