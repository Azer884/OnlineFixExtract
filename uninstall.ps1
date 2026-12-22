# Removes the menu entry, app, settings and certificate. Games and their shortcuts stay.
$ErrorActionPreference = 'Stop'
Get-AppxPackage -Name OnlineFixExtract | Remove-AppxPackage

$remove = "Get-ChildItem Cert:\LocalMachine\TrustedPeople | Where-Object Subject -eq 'CN=OnlineFixExtract' | Remove-Item"
$encoded = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($remove))
Start-Process powershell.exe -Verb RunAs -Wait -WindowStyle Hidden -ArgumentList '-NoProfile', '-EncodedCommand', $encoded

$link = Join-Path ([Environment]::GetFolderPath('Programs')) 'Online-Fix Extract Settings.lnk'
foreach ($path in $link, "$env:LOCALAPPDATA\Programs\OnlineFixExtract", "$env:LOCALAPPDATA\OnlineFixExtract") {
    if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Recurse -Force }
}
'Uninstalled'
