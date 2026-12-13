# MyG Orkestra ekran görüntülerini demo veriyle docs\screenshots klasörüne alır.
# Geliştirici aracı: tools\ klasörü CI'da derlenmez, kurulum paketine ve release'e girmez.
# Hiçbir yapay zekâ sağlayıcısına istek atılmaz, API anahtarı okunmaz/gösterilmez; veriler uydurmadır.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$out = Join-Path $root 'docs\screenshots'
$bin = Join-Path $env:TEMP 'myg-screenshots\Orkestra'

dotnet build (Join-Path $PSScriptRoot 'Screenshots\Screenshots.csproj') -c Release -o $bin --nologo -v q
if ($LASTEXITCODE -ne 0) { throw 'Derleme başarısız' }
& (Join-Path $bin 'MyG.Orkestra.Screenshots.exe') $out
if ($LASTEXITCODE -ne 0) { throw 'Ekran görüntüsü alınamadı' }
Write-Host "Ekran görüntüleri: $out"
