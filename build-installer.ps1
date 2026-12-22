# Builds dist\OnlineFixExtract-Setup.exe, which installs without any build tools.
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$out = Join-Path $root 'build'
$dist = Join-Path $root 'dist'

& "$root\build.ps1"
New-Item -ItemType Directory -Force $dist | Out-Null
& "$root\package.ps1" -Msix "$out\OnlineFixExtract.msix" -Certificate "$out\OnlineFixExtract.cer"

$res = 'OnlineFixExtract.exe', 'OnlineFixExtract.exe.config', 'OnlineFixMenu.dll', 'logo.png', 'OnlineFixExtract.msix', 'OnlineFixExtract.cer' |
    ForEach-Object { "/resource:$out\$_,$_" }
$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
& "$fw\csc.exe" /nologo /target:winexe /platform:x64 /optimize+ /warnaserror+ `
    "/out:$dist\OnlineFixExtract-Setup.exe" "/win32manifest:$root\src\app.manifest" `
    /r:System.Windows.Forms.dll /r:Microsoft.CSharp.dll $res "$root\src\Setup.cs"
if ($LASTEXITCODE) { throw 'Setup build failed' }
"Installer: $dist\OnlineFixExtract-Setup.exe"
