$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$dependencyDir = Join-Path $root 'installer\dependencies'
$runtimeInstaller = Join-Path $dependencyDir 'vc_redist.x64.exe'
$outputDir = Join-Path $root 'release'
New-Item -ItemType Directory -Path $dependencyDir,$outputDir -Force | Out-Null

$iscc = Get-ChildItem (Join-Path $env:LOCALAPPDATA 'Programs') -Directory -Filter 'Inno Setup *' -ErrorAction SilentlyContinue |
  ForEach-Object { Join-Path $_.FullName 'ISCC.exe' } | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { throw 'Inno Setup 6 bulunamadı. Inno Setup 6 kurup bu dosyayı yeniden çalıştır.' }

Write-Host 'Ekranlık x64 yayın dosyaları hazırlanıyor...'
dotnet publish (Join-Path $root 'EkranArsivi.csproj') -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false -o (Join-Path $root 'publish')
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish başarısız oldu.' }
$publishRoot = [IO.Path]::GetFullPath((Join-Path $root 'publish'))
$x86Path = [IO.Path]::GetFullPath((Join-Path $publishRoot 'x86'))
if (-not $x86Path.StartsWith($publishRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) { throw 'Yayın klasörü dışındaki bir yol temizlenmeye çalışıldı.' }
if (Test-Path $x86Path) { Remove-Item -LiteralPath $x86Path -Recurse -Force }

if (-not (Test-Path $runtimeInstaller)) {
  Write-Host 'Microsoft imzalı x64 çalışma bileşeni indiriliyor...'
  Invoke-WebRequest 'https://aka.ms/vc14/vc_redist.x64.exe' -OutFile $runtimeInstaller
}
$signature = Get-AuthenticodeSignature -FilePath $runtimeInstaller
if ($signature.Status -ne 'Valid' -or $signature.SignerCertificate.Subject -notmatch 'Microsoft Corporation') {
  throw 'Visual C++ bileşeninin Microsoft imzası doğrulanamadı; kurucu oluşturulmadı.'
}

Write-Host 'Türkçe kurulum dosyası oluşturuluyor...'
& $iscc /Q (Join-Path $root 'installer\Ekranlik.iss')
if ($LASTEXITCODE -ne 0) { throw 'Inno Setup kurucuyu oluşturamadı.' }
Get-ChildItem $outputDir -Filter 'Ekranlik-Kurulum-*.exe' | Select-Object FullName,@{Name='MB';Expression={[math]::Round($_.Length/1MB,1)}}
