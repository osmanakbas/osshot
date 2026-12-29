# Iki parcayi derler, sonucu <Cikti>\uygulama klasorune koyar. -Bagimsiz: .NET'i de icine katar (setup icin).
param([Parameter(Mandatory)][string]$Cikti, [switch]$Bagimsiz)
$ErrorActionPreference = 'Stop'
$bagimsizMi = if ($Bagimsiz) { 'true' } else { 'false' }
New-Item -ItemType Directory "$Cikti\uygulama" -Force | Out-Null
$vs = & "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe" -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if (-not $vs) { throw 'Visual Studio C++ araclari bulunamadi.' }
$agent = Join-Path $PSScriptRoot 'agent'
$bat = Join-Path $Cikti 'derle.cmd'
@"
@call "$vs\VC\Auxiliary\Build\vcvars64.bat" >nul 2>nul || exit /b 1
@cd /d "$agent" || exit /b 1
@rc /nologo /fo "$Cikti\agent.res" agent.rc || exit /b 1
@cl /nologo /utf-8 /std:c++17 /O1 /MT /EHsc /W3 /DUNICODE /D_UNICODE agent.cpp "$Cikti\agent.res" /Fo"$Cikti\\" /Fe"$Cikti\uygulama\osshot.exe" /link /SUBSYSTEM:WINDOWS /MANIFEST:EMBED /MANIFESTINPUT:agent.manifest || exit /b 1
"@ | Set-Content $bat -Encoding Default
cmd /c $bat
if ($LASTEXITCODE -ne 0) { throw 'osshot.exe derlenemedi.' }

# ReadyToRun: arayuz her seferinde sifirdan acildigi icin onemli.
dotnet publish (Join-Path $PSScriptRoot 'src\osshot.csproj') -c Release -r win-x64 --self-contained $bagimsizMi -p:PublishReadyToRun=true "-p:RestoreSources=https://api.nuget.org/v3/index.json" -o "$Cikti\uygulama" --nologo -v q
if ($LASTEXITCODE -ne 0) { throw 'osshot.UI.exe derlenemedi.' }
