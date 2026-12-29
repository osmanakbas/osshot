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
  & (Join-Path $PSScriptRoot 'derle.ps1') -Cikti $cikti

  Durdur
  if (Test-Path $hedef) { Remove-Item $hedef -Recurse -Force }
  Copy-Item "$cikti\uygulama" $hedef -Recurse
  # Setup ile kurulmus surumun yerine gecildi; Windows'un uygulama listesinde bos kayit kalmasin.
  Remove-Item 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\{47656A20-8CC5-4BA3-9016-9981222A57BE}_is1' -Recurse -ErrorAction SilentlyContinue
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
