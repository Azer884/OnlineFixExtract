# Installs the right-click entry for the current user. Shows one admin prompt to trust
# the local signing certificate (LocalMachine\TrustedPeople only).
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$out = Join-Path $root 'build'
$app = Join-Path $env:LOCALAPPDATA 'Programs\OnlineFixExtract'
$sdk = "${env:ProgramFiles(x86)}\Windows Kits\10\bin\10.0.26100.0\x64"

& "$root\build.ps1"

Get-AppxPackage -Name OnlineFixExtract | Remove-AppxPackage
New-Item -ItemType Directory -Force $app | Out-Null
foreach ($f in 'OnlineFixExtract.exe', 'OnlineFixExtract.exe.config', 'OnlineFixMenu.dll', 'logo.png') {
    Copy-Item "$out\$f" $app -Force
}

$pkgDir = Join-Path $out 'pkg'
New-Item -ItemType Directory -Force $pkgDir | Out-Null
Copy-Item "$root\package\AppxManifest.xml", "$out\logo.png" $pkgDir -Force
$msix = Join-Path $app 'OnlineFixExtract.msix'
& "$sdk\makeappx.exe" pack /o /nv /d $pkgDir /p $msix | Out-Null
if ($LASTEXITCODE) { throw 'makeappx failed' }

$cert = New-SelfSignedCertificate -Type Custom -Subject 'CN=OnlineFixExtract' -FriendlyName 'OnlineFixExtract local package' `
    -CertStoreLocation Cert:\CurrentUser\My -KeyUsage DigitalSignature -KeyExportPolicy NonExportable `
    -NotAfter (Get-Date).AddYears(10) -TextExtension '2.5.29.37={text}1.3.6.1.5.5.7.3.3', '2.5.29.19={text}'
try {
    & "$sdk\signtool.exe" sign /fd SHA256 /sha1 $cert.Thumbprint $msix | Out-Null
    if ($LASTEXITCODE) { throw 'signtool failed' }
    $cer = Join-Path $app 'OnlineFixExtract.cer'
    Export-Certificate -Cert $cert -FilePath $cer | Out-Null
}
finally {
    # The private key is only needed for the one signature above.
    Remove-Item "Cert:\CurrentUser\My\$($cert.Thumbprint)" -DeleteKey
}

$import = "Import-Certificate -FilePath '$($cer -replace "'", "''")' -CertStoreLocation Cert:\LocalMachine\TrustedPeople"
$encoded = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($import))
$p = Start-Process powershell.exe -Verb RunAs -Wait -PassThru -WindowStyle Hidden -ArgumentList '-NoProfile', '-EncodedCommand', $encoded
if ($p.ExitCode) { throw 'The certificate was not trusted.' }

Add-AppxPackage -Path $msix -ExternalLocation $app

$shell = New-Object -ComObject WScript.Shell
$link = $shell.CreateShortcut((Join-Path ([Environment]::GetFolderPath('Programs')) 'Online-Fix Extract Settings.lnk'))
$link.TargetPath = Join-Path $app 'OnlineFixExtract.exe'
$link.Arguments = '--settings'
$link.WorkingDirectory = $app
$link.Save()
'Installed'
