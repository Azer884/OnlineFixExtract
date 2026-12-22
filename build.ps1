# Builds the app and the menu DLL into .\build
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$out = Join-Path $root 'build'
New-Item -ItemType Directory -Force $out, "$out\obj" | Out-Null

$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
& "$fw\csc.exe" /nologo /target:winexe /platform:x64 /optimize+ /warnaserror+ `
    "/out:$out\OnlineFixExtract.exe" "/win32manifest:$root\src\app.manifest" `
    /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll `
    /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll /r:Microsoft.CSharp.dll `
    "$root\src\Extractor.cs"
if ($LASTEXITCODE) { throw 'C# build failed' }
Copy-Item "$root\src\app.config" "$out\OnlineFixExtract.exe.config" -Force

$vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$vs = & $vswhere -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
$vcvars = Join-Path $vs 'VC\Auxiliary\Build\vcvars64.bat'
$cl = "cl /nologo /LD /O1 /EHsc /MT /W3 /DUNICODE /D_UNICODE /Fo`"$out\obj\\`" `"$root\src\MenuCommand.cpp`" " +
      "/link /DEF:`"$root\src\MenuCommand.def`" /OUT:`"$out\OnlineFixMenu.dll`" /IMPLIB:`"$out\obj\OnlineFixMenu.lib`" " +
      "runtimeobject.lib shlwapi.lib shell32.lib ole32.lib user32.lib advapi32.lib"
cmd /c "`"$vcvars`" >nul && $cl"
if ($LASTEXITCODE) { throw 'C++ build failed' }

Add-Type -AssemblyName System.Drawing
$bmp = New-Object System.Drawing.Bitmap 150, 150
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.Clear([System.Drawing.Color]::FromArgb(40, 90, 200))
$font = New-Object System.Drawing.Font 'Segoe UI', 42, ([System.Drawing.FontStyle]::Bold)
$g.DrawString('OF', $font, [System.Drawing.Brushes]::White, 22, 34)
$bmp.Save("$out\logo.png", [System.Drawing.Imaging.ImageFormat]::Png)
$g.Dispose(); $bmp.Dispose(); $font.Dispose()
'Build OK'
