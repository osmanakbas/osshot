# Kurulum dosyasini uretir: <Cikti>\osshot-setup.exe
param([string]$Cikti = (Join-Path $PSScriptRoot '..\cikti'))
$ErrorActionPreference = 'Stop'
$kok = Split-Path $PSScriptRoot
$Cikti = [IO.Path]::GetFullPath($Cikti)
New-Item -ItemType Directory $Cikti -Force | Out-Null
$surum = ([xml](Get-Content "$kok\src\osshot.csproj")).Project.PropertyGroup.Version | Select-Object -First 1

& "$kok\derle.ps1" -Cikti $Cikti -Bagimsiz

# Setup .NET'i de dagitir; lisans metinleri yaninda gitmeli.
$lisans = New-Item -ItemType Directory "$Cikti\uygulama\licenses" -Force
$dotnet = Split-Path (Get-Command dotnet).Source
Copy-Item "$dotnet\LICENSE.txt" "$lisans\dotnet-LICENSE.txt"
Copy-Item "$dotnet\ThirdPartyNotices.txt" "$lisans\dotnet-ThirdPartyNotices.txt"
Copy-Item "$kok\LICENSE" "$lisans\osshot-LICENSE.txt"

# Inno Setup'in resmi surumu, saglamasi denetlenerek ve sisteme kurulmadan (tasinabilir) kullanilir.
$inno = "$Cikti\inno"
if (-not (Test-Path "$inno\ISCC.exe")) {
  $indir = "$Cikti\innosetup.exe"
  $ProgressPreference = 'SilentlyContinue'
  [Net.ServicePointManager]::SecurityProtocol = 'Tls12'
  Invoke-WebRequest 'https://github.com/jrsoftware/issrc/releases/download/is-7_1_1/innosetup-7.1.1-x64.exe' -OutFile $indir -UseBasicParsing
  if ((Get-FileHash $indir).Hash -ne '8a5a6711c3766a6e5fb74f280ba0e3551e719ce94538d901fdbd1f8f9920b3f0') { throw 'Inno Setup saglamasi tutmadi.' }
  Start-Process $indir -ArgumentList '/PORTABLE=1', '/CURRENTUSER', '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', "/DIR=`"$inno`"" -Wait
}
& "$inno\ISCC.exe" /Qp "/DSurum=$surum" "/DKaynak=$Cikti\uygulama" "/O$Cikti" "$PSScriptRoot\osshot.iss"
if ($LASTEXITCODE -ne 0) { throw 'Setup olusturulamadi.' }
Write-Host "Hazir: $Cikti\osshot-setup.exe ($surum)"
