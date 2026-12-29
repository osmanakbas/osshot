# osshot'u derleyip kurar. Kaldırmak için: .\kur.ps1 -Kaldir  (Resimler\osshot klasörüne dokunmaz)
param([switch]$Kaldir)
$ErrorActionPreference = 'Stop'
$hedef = Join-Path $env:LOCALAPPDATA 'Programs\osshot'
$exe = Join-Path $hedef 'osshot.exe'
$kisayol = Join-Path ([Environment]::GetFolderPath('Programs')) 'osshot.lnk'

function Durdur {
  Get-Process osshot, osshot.UI -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$hedef\*" } | ForEach-Object { Stop-Process -Id $_.Id -Force; [void]$_.WaitForExit(5000) }
}

if ($Kaldir) {
  Durdur
  Remove-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name osshot -ErrorAction SilentlyContinue
  Remove-Item 'HKCU:\Software\Classes\Directory\Background\shell\osshot', 'HKCU:\Software\osshot' -Recurse -ErrorAction SilentlyContinue
  Remove-Item $kisayol, $hedef, (Join-Path $env:LOCALAPPDATA 'osshot') -Recurse -Force -ErrorAction SilentlyContinue
  Write-Host 'osshot kaldirildi.'; return
}

# Once gecici klasore derle; hata olursa kurulu surume dokunulmaz.
$cikti = Join-Path $env:TEMP "osshot-derleme-$PID"
New-Item -ItemType Directory $cikti | Out-Null
try {
  $vs = & "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe" -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
  if (-not $vs) { throw 'Visual Studio C++ araclari bulunamadi.' }
  $agent = Join-Path $PSScriptRoot 'agent'
  $bat = Join-Path $cikti 'derle.cmd'
  @"
@call "$vs\VC\Auxiliary\Build\vcvars64.bat" >nul 2>nul || exit /b 1
@cd /d "$agent" || exit /b 1
@rc /nologo /fo "$cikti\agent.res" agent.rc || exit /b 1
@cl /nologo /utf-8 /std:c++17 /O1 /MT /EHsc /W3 /DUNICODE /D_UNICODE agent.cpp "$cikti\agent.res" /Fo"$cikti\\" /Fe"$cikti\osshot.exe" /link /SUBSYSTEM:WINDOWS /MANIFEST:EMBED /MANIFESTINPUT:agent.manifest || exit /b 1
"@ | Set-Content $bat -Encoding Default
  cmd /c $bat
  if ($LASTEXITCODE -ne 0) { throw 'osshot.exe derlenemedi.' }

  # ReadyToRun: arayuz her seferinde sifirdan acildigi icin onemli.
  dotnet publish (Join-Path $PSScriptRoot 'src\osshot.csproj') -c Release -r win-x64 --self-contained false -p:PublishReadyToRun=true "-p:RestoreSources=https://api.nuget.org/v3/index.json" -o "$cikti\ui" --nologo -v q
  if ($LASTEXITCODE -ne 0) { throw 'osshot.UI.exe derlenemedi.' }

  Durdur
  if (Test-Path $hedef) { Remove-Item $hedef -Recurse -Force }
  Copy-Item "$cikti\ui" $hedef -Recurse
  Copy-Item "$cikti\osshot.exe" $exe
}
finally { Remove-Item $cikti -Recurse -Force }

# Antivirus yeni dosyayi tararken ilk calistirma reddedilebilir; bitmesini bekle.
for ($i = 1; ; $i++) {
  try { Start-Process (Join-Path $hedef 'osshot.UI.exe') -ArgumentList '--setup' -Wait; break }
  catch { if ($i -ge 10) { throw }; Start-Sleep 1 }
}
$s = (New-Object -ComObject WScript.Shell).CreateShortcut($kisayol); $s.TargetPath = $exe; $s.WorkingDirectory = $hedef; $s.Save()
Start-Process $exe -ArgumentList '--background'
Write-Host "Kuruldu: $exe"
