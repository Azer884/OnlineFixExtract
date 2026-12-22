# Installs the right-click entry for the current user. Shows one admin prompt to trust
# the local signing certificate (LocalMachine\TrustedPeople only).
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$out = Join-Path $root 'build'
$app = Join-Path $env:LOCALAPPDATA 'Programs\OnlineFixExtract'

& "$root\build.ps1"

Get-AppxPackage -Name OnlineFixExtract | Remove-AppxPackage
New-Item -ItemType Directory -Force $app | Out-Null
foreach ($f in 'OnlineFixExtract.exe', 'OnlineFixExtract.exe.config', 'OnlineFixMenu.dll', 'logo.png') {
    Copy-Item "$out\$f" $app -Force
}

$msix = Join-Path $app 'OnlineFixExtract.msix'
$cer = Join-Path $app 'OnlineFixExtract.cer'
& "$root\package.ps1" -Msix $msix -Certificate $cer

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
