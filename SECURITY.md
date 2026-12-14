# Security Policy · Güvenlik Politikası

## Supported versions · Desteklenen sürümler

Only the [latest release](https://github.com/HErkanuzun/BrokenOpener/releases) receives fixes.
Düzeltmeler yalnızca [son sürüme](https://github.com/HErkanuzun/BrokenOpener/releases) gelir.

## Reporting a vulnerability · Güvenlik açığı bildirme

Please **do not** open a public issue for security problems. Report them privately on GitHub:
**Security → Report a vulnerability** ([link](https://github.com/HErkanuzun/BrokenOpener/security/advisories/new)).

Güvenlik sorunları için lütfen herkese açık bir konu (issue) **açma**. GitHub'da gizli olarak bildir:
**Security → Report a vulnerability** ([bağlantı](https://github.com/HErkanuzun/BrokenOpener/security/advisories/new)).

## What the app does on your computer · Program bilgisayarında ne yapar

| | |
|---|---|
| Administrator rights · Yönetici izni | No, the setup installs for the current user only. Only mounting or ejecting a VHD/VHDX starts a small elevated copy of the app (UAC prompt), because Windows requires it. Setups you run may ask for their own. · Hayır, kurulum yalnızca geçerli kullanıcı içindir. Yalnızca VHD/VHDX takıp çıkarırken, Windows zorunlu tuttuğu için programın küçük bir kopyası UAC onayıyla yönetici olarak açılır. Çalıştırdığın kurulumlar kendi iznini isteyebilir. |
| Your files · Dosyaların | The file you open is only read, never changed, moved or deleted. Archives are extracted to a **new** folder; existing files are never overwritten. A disc image or archive that came out of that folder and was opened too is deleted if it is larger than 100 MB and fully extracted. · Açtığın dosya yalnızca okunur; değiştirilmez, taşınmaz, silinmez. Arşivler **yeni** bir klasöre çıkarılır, var olan dosyaların üstüne yazılmaz. O klasörün içinden çıkan bir arşiv de tamamen açıldıysa ve 100 MB'tan büyükse silinir. |
| Virtual drive · Sanal sürücü | Windows' own `virtdisk.dll`. No driver or service is installed. · Windows'un kendi `virtdisk.dll`'i. Sürücü yazılımı ya da hizmet kurulmaz. |
| Programs it runs · Çalıştırdığı programlar | `7zip\7z.exe` (official 7-Zip 26.06, SHA-256 pinned in `scripts/get-7zip.ps1`) and Windows Defender's `MpCmdRun.exe`. Setups only when you press the button. · `7zip\7z.exe` (resmî 7-Zip 26.06; özeti `scripts/get-7zip.ps1` içinde sabit) ve Windows Defender'ın `MpCmdRun.exe`'si. Kurulumlar yalnızca sen düğmeye basınca. |
| Internet mark · İnternet işareti | Windows' "downloaded from the internet" mark is passed on to extracted files, so SmartScreen keeps working. · Windows'un "internetten indirildi" işareti çıkarılan dosyalara da geçer; SmartScreen çalışmaya devam eder. |
| Passwords · Parolalar | The last 20 archive passwords are kept in `%AppData%\BrokenOpener\passwords.dat`, encrypted with DPAPI for your Windows account. They are passed to 7-Zip through its input, never on the command line. · Son 20 arşiv parolası, Windows hesabına özel şifrelenmiş olarak (DPAPI) tutulur. 7-Zip'e komut satırından değil, giriş akışından verilir. |
| Network · Ağ | Only when you press "Check for updates" in About: one request to the GitHub API. No telemetry. · Yalnızca Hakkında'da "Güncellemeleri denetle"ye basınca GitHub API'sine tek istek. Veri toplamaz. |
| Files · Dosyalar | `%AppData%\BrokenOpener`: settings, list of extracted archives, passwords. `%LocalAppData%\BrokenOpener`: converted discs and files opened from inside archives (cleaned at start). If the system drive is too full, converted discs go to a hidden `.BrokenOpener` folder on another drive. · Ayarlar, çıkarılan arşivlerin listesi ve parolalar; dönüştürülen diskler ve arşivden açılan dosyalar (açılışta temizlenir). Sistem sürücüsünde yer yoksa dönüştürülen diskler başka sürücüde gizli `.BrokenOpener` klasörüne gider. |
| Registry · Kayıt defteri | Nothing until you turn on a file type switch; then only under `HKCU\Software\Classes` and `HKCU\Software\BrokenOpener`. Turning it off restores the previous program. · Dosya türü anahtarını açana kadar hiçbir şey; açınca yalnızca kendi kullanıcı bölümüne yazar. Kapatınca önceki program geri gelir. |

Uninstalling from Windows "Apps" gives file types back to their previous programs, ejects converted discs, removes temporary files and asks whether to delete `%AppData%\BrokenOpener`. Extracted folders stay.
Windows "Uygulamalar"dan kaldırınca dosya türleri eski programlarına döner, dönüştürülmüş diskler çıkarılır, geçici dosyalar silinir; ayar klasörünün de silinip silinmeyeceği sorulur. Çıkardığın klasörler yerinde kalır.

## Verifying releases · Sürümleri doğrulama

Release files are built from this repository by GitHub Actions. Each release includes `SHA256SUMS.txt`:

```powershell
Get-FileHash .\BrokenOpener-0.1-Setup.exe -Algorithm SHA256
```

<a id="code-signing-policy"></a>
## Code signing policy · Kod imzalama politikası

Free code signing provided by [SignPath.io](https://about.signpath.io), certificate by [SignPath Foundation](https://signpath.org).

Ücretsiz kod imzalama hizmetini [SignPath.io](https://about.signpath.io) sağlar, sertifika [SignPath Foundation](https://signpath.org)'a aittir.

| Role · Görev | Members · Kişiler |
|---|---|
| Committers and reviewers · Geliştirenler ve inceleyenler | [HErkanuzun](https://github.com/HErkanuzun) |
| Approvers · İmzayı onaylayanlar | [HErkanuzun](https://github.com/HErkanuzun) |

Only files built by GitHub Actions from this repository are signed: the program and its setup in each release. The bundled 7-Zip files are unmodified and are not signed by us. Every signing request is approved by hand. Changes from people outside the team are reviewed before they are merged.

Sadece bu depodan GitHub Actions ile derlenen dosyalar imzalanır: her sürümdeki program ve kurulum paketi. Yanındaki 7-Zip dosyaları değiştirilmez ve bizim tarafımızdan imzalanmaz. Her imza isteği elle onaylanır. Ekip dışından gelen değişiklikler birleştirilmeden önce incelenir.

### Privacy · Gizlilik

This program will not transfer any information to other networked systems unless specifically requested by the user or the person installing or operating it.

Bu program, kullanıcı ya da kuran kişi özellikle istemedikçe hiçbir bilgiyi başka bir ağ sistemine göndermez.
