# Packs and signs the shell package from .\build. The signing key is made for this one
# signature and deleted right after, so the certificate cannot sign anything else.
param(
    [Parameter(Mandatory = $true)][string]$Msix,
    [Parameter(Mandatory = $true)][string]$Certificate
)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$out = Join-Path $root 'build'
$sdk = "${env:ProgramFiles(x86)}\Windows Kits\10\bin\10.0.26100.0\x64"

$pkgDir = Join-Path $out 'pkg'
New-Item -ItemType Directory -Force $pkgDir | Out-Null
Copy-Item "$root\package\AppxManifest.xml", "$out\logo.png" $pkgDir -Force
& "$sdk\makeappx.exe" pack /o /nv /d $pkgDir /p $Msix | Out-Null
if ($LASTEXITCODE) { throw 'makeappx failed' }

$cert = New-SelfSignedCertificate -Type Custom -Subject 'CN=OnlineFixExtract' -FriendlyName 'OnlineFixExtract local package' `
    -CertStoreLocation Cert:\CurrentUser\My -KeyUsage DigitalSignature -KeyExportPolicy NonExportable `
    -NotAfter (Get-Date).AddYears(10) -TextExtension '2.5.29.37={text}1.3.6.1.5.5.7.3.3', '2.5.29.19={text}'
try {
    & "$sdk\signtool.exe" sign /fd SHA256 /sha1 $cert.Thumbprint $Msix | Out-Null
    if ($LASTEXITCODE) { throw 'signtool failed' }
    Export-Certificate -Cert $cert -FilePath $Certificate | Out-Null
}
finally {
    Remove-Item "Cert:\CurrentUser\My\$($cert.Thumbprint)" -DeleteKey
}
