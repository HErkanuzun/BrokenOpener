# Broken Opener - arşiv motorunu (7-Zip) resmî GitHub sürümünden indirir, SHA-256 özetini denetler, 7zip\ klasörüne koyar.
# Sürümü yükseltirken: $tag, $file ve iki özeti https://github.com/ip7z/7zip/releases sayfasındakilerle değiştir.
$ErrorActionPreference = 'Stop'
$tag = '26.06'
$files = @{
    '7z2606-x64.exe' = '9b697f65ecc2d9b0152f5ee96d72dde522a7827690349d9307935dacf40f42ec'
    '7zr.exe'        = 'e80db2dad715a6c5adabe292d31ed54e11f4e9b99ca349827b50573b175891bc'
}
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
$root = Split-Path -Parent $PSScriptRoot
$tmp = Join-Path ([IO.Path]::GetTempPath()) ('bo-7zip-' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
New-Item -ItemType Directory $tmp | Out-Null
try {
    foreach ($f in $files.Keys) {
        $p = Join-Path $tmp $f
        (New-Object Net.WebClient).DownloadFile("https://github.com/ip7z/7zip/releases/download/$tag/$f", $p)
        $h = (Get-FileHash $p -Algorithm SHA256).Hash.ToLowerInvariant()
        if ($h -ne $files[$f]) { throw "$f dosyasinin ozeti uyusmuyor: $h" }
    }
    # kurulum dosyası aynı zamanda bir 7z arşividir; kurmadan, sadece gereken üç dosya alınır
    $to = Join-Path $root '7zip'
    New-Item -ItemType Directory -Force $to | Out-Null
    & (Join-Path $tmp '7zr.exe') e -y "-o$to" (Join-Path $tmp '7z2606-x64.exe') 7z.exe 7z.dll License.txt | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "7-Zip acilamadi ($LASTEXITCODE)" }
    Write-Host "7-Zip $tag hazir: $to"
}
finally { Remove-Item -LiteralPath $tmp -Recurse -Force }
