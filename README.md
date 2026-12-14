<p align="center"><img src="src/logo.png" width="96" alt="Broken Opener"></p>

<h1 align="center">Broken Opener</h1>

<p align="center"><b>İndirdiğin dosya açılmıyor mu? Buraya bırak.</b><br>
ISO ve benzeri disk kalıplarını sanal sürücüye takar, arşivleri açar, içindeki kurulumu bulup önüne getirir. Ücretsiz; reklam, üyelik ve ek sürücü yazılımı yok.</p>

<p align="center"><a href="#english">English</a> · <a href="https://github.com/HErkanuzun/BrokenOpener/releases">İndir / Download</a> · <a href="CHANGELOG.md">Sürüm geçmişi</a></p>

![Broken Opener](docs/images/screenshot-tr.png)

> 🧪 **Bu bir beta (0.2).** Temel işler çalışıyor ve sınandı, ama her türden gerçek dosyayla denenmedi. Açamadığı ya da yanlış açtığı bir dosya olursa [bildir](https://github.com/HErkanuzun/BrokenOpener/issues): dosyanın türünü ve programın yazdığı mesajı yaz. Eksikler [aşağıda](#10a-kadar).

## Ne yapar

Dosyayı pencereye bırak, gerisini program yapar. Örneğin `Oyun.part03.rar` bırakırsan:

1. Setin bütün parçalarını bulur, eksik varsa **hangisinin** eksik olduğunu söyler.
2. Parolalıysa önce hatırladığı parolaları dener, olmazsa sorar.
3. Çıkarır; içinden ISO çıkarsa onu da sanal sürücüye takar.
4. İçindeki kurulumu bulur, Windows Defender ile tarar ve **Kur** düğmesini gösterir.

## Neleri açar

| | |
|---|---|
| **Disk kalıpları** → sanal sürücü | ISO, UDF, BIN/CUE, MDF/MDS (Alcohol), NRG (Nero), IMG/CCD/SUB (CloneCD), ISZ (UltraISO), CDI, B5T/B6T, PDI… Uzantısı yanlış olsa da içine bakıp tanır. Çok oturumlu diskler, ses parçalı eski oyun CD'leri. |
| **Sanal hard diskler** | VHD, VHDX (Windows bunlar için yönetici onayı ister) |
| **Arşivler** | RAR (eski ve yeni), 7z, ZIP, TAR, GZ, BZ2, XZ, ZST, CAB, ARJ, LZH, WIM/ESD, DMG, VMDK, VDI, DEB, RPM… Çok parçalılar: `.part1.rar`, `.r00`, `.001`, `.z01` |
| **Kurulumlar** | EXE, MSI, MSIX/APPX, MSU, MSP. Inno Setup, NSIS, InstallShield, WiX, Advanced Installer, Squirrel gibi türleri tanır; kimin imzaladığını gösterir. 64 bit Windows'ta çalışamayacak 16 bit ve DOS kurulumlarını baştan söyler. |
| **Müzik CD kalıpları** | Parçalar WAV olarak çıkarılır |
| **Video, müzik, belge** | Windows'ta seçili programla açar; DVD/Blu-ray klasörünü VLC varsa menüsüyle oynatır |

Açamadığı türde (`.torrent`, `.apk`, `.daa`, konsol oyunu kalıpları…) hata kodu yerine dosyanın ne olduğunu ve ne yapman gerektiğini yazar. Yarım inmiş dosyaları da tanır.

## WinRAR gibi: içine bak

![Arşivin içi](docs/images/browse-tr.png)

**Arşivin içine bak** ile çıkarmadan klasörlerde gez, ara, tek dosyayı çift tıklayıp aç, seçtiklerini ya da hepsini çıkar.

## Broken ailesi

Windows'ta bozuk ya da sorunlu bir şeyi bulup onunla yaşamanı sağlayan küçük araçlar. Hepsi aynı tasarım dilinde, ücretsiz ve açık kaynak.

| | |
|---|---|
| [Broken Screen Resizer](https://github.com/HErkanuzun/BrokenScreenResizer) | Monitörün bozuk kısmını Windows'un dışında bırakır. |
| [Broken Disk Resizer](https://github.com/HErkanuzun/BrokenDiskResizer) | Hard diskin bozuk sektörlerini bulur, sadece sağlam kısımları bölümler. |
| [Broken Space Finder](https://github.com/HErkanuzun/BrokenSpaceFinder) | Diski neyin doldurduğunu bulur ve güvenle temizler. |
| [Broken Microphone](https://github.com/HErkanuzun/BrokenMicrophone) | Telefonu ya da tableti bilgisayarın mikrofonu yapar. |
| **Broken Opener** | Açılmayan indirmeleri açar, içindeki kurulumu bulur. *(beta)* |
| [Broken Hub](https://github.com/HErkanuzun/BrokenHub) | Bütün Broken araçlarını tek yerden kurar, günceller ve açar. |

## Kurulum

1. [Sürümler sayfasından](https://github.com/HErkanuzun/BrokenOpener/releases) `BrokenOpener-0.2-Setup.exe`'yi indir ve çalıştır. Yönetici izni istemez.
   [Broken Hub](https://github.com/HErkanuzun/BrokenHub) kuruluysa oradan tek tıkla da kurabilirsin (**Önizleme sürümleri** açık olmalı); Hub'ın içinde onun bir sayfası gibi açılır.
2. Başlat menüsünden **Broken Opener**'ı aç.
3. İstersen **Ayarlar**'dan ISO ve arşiv dosyalarına çift tıklayınca burada açılmasını seç. Kapatırsan dosyalar eski programına geri döner.

Kurulum istemiyorsan `Portable.zip`'i aç, içindeki exe'yi çalıştır (yanındaki `7zip` klasörü gerekli).

> Exe imzalı olmadığı için Windows SmartScreen ilk açılışta "Windows bilgisayarınızı korudu" diyebilir: **Ek bilgi → Yine de çalıştır**.

## Nasıl çalışır

- **Sanal sürücü Windows'un kendisinindir** (`virtdisk`). Ek sürücü yazılımı kurulmaz, yönetici izni gerekmez. Program kapansa da disk takılı kalır; **Diski çıkar** ya da bilgisayarı yeniden başlatmak çıkarır.
- BIN, MDF, NRG gibi türleri Windows tanımaz. Program bunları geçici bir ISO'ya çevirip takar (diskin kendisi kadar yer ister), çıkarınca siler. Asıl dosyaya hiç dokunmaz; torrent paylaşımın sürer.
- Arşivler için resmî [7-Zip](https://www.7-zip.org) kullanılır (`7zip` klasöründe, lisansıyla birlikte).
- Yer yetmiyorsa işe başlamadan söyler.

## Güvenlik

İndirilen kurulumların bir kısmı gerçekten virüslüdür. **Kur**'a basınca dosya önce Windows Defender ile taranır; tehdit bulunursa açıkça uyarılırsın. Bu tarama her şeyi yakalamaz: kurulumu yalnızca güvendiğin bir kaynaktan ve kullanma hakkın olan bir yazılımsa çalıştır. Programın bilgisayarında yaptığı her şey [SECURITY.md](SECURITY.md)'de.

## Sınırlar

- **DAA** (PowerISO), **UIF** (MagicISO), **MDX**, **ACE** ve şifreli ISZ açılmaz; bunlar kapalı ya da terk edilmiş biçimler.
- Kopya korumalı eski oyun diskleri (SafeDisc, SecuROM) taklit edilmez; takılır ama oyun diski tanımayabilir.
- Karışık CD'lerdeki müzik parçaları sanal sürücüde çalmaz; WAV olarak çıkarılır.
- Video oynatıcı içermez.
- Windows 10 ve üstü, 64 bit gerekir.

## 1.0'a kadar

Sınanması gerekenler:

- [ ] VHD/VHDX takma ve çıkarma (yönetici onayıyla)
- [x] Kurulum paketi: temiz kurulum, açıkken üstüne güncelleme, kaldırma
- [ ] Gerçek CDI, B5T/B6T, PDI ve UltraISO'nun ürettiği ISZ dosyaları (şimdiye kadar örnek dosyalarla sınandı)
- [ ] Windows 10, farklı ekran ölçekleri, birden fazla ekran
- [ ] 50 GB'tan büyük ve çok parçalı setlerin çıkarılması, yer yetmeme durumu
- [ ] Defender'ın tehdit bulduğu durum

Eklenmesi düşünülenler: DAA desteği, klasörden ISO yapma, arşiv oluşturma, bitince "arşivi sil" önerisi, videolar için yerleşik oynatıcı.

## Kaynaktan derleme

Ek bir araç gerekmez; Windows'un kendi .NET Framework 4 derleyicisi kullanılır.

| Dosya | Ne yapar |
|---|---|
| `build.bat` | 7-Zip'i resmî sürümünden indirir (SHA-256 özeti sabittir), programı derler → `bin\BrokenOpener.exe` |
| `paketle.bat` | Programı derler, Inno Setup yoksa `winget` ile kurar, `dist\` klasörüne **Setup.exe**, **Portable.zip** ve **SHA256SUMS.txt** üretir |
| `scripts\make-icon.ps1` | Logoyu ve simgeyi yeniden çizer |
| `tests\run.sh` | Motor testleri: diskleri gerçekten takar, içindekini karşılaştırır, çıkarır |

GitHub'a `v0.1` gibi bir etiket gönderildiğinde aynı paketler Actions ile derlenip sürüm olarak yayımlanır.

Ayarlar `%AppData%\BrokenOpener`, geçici dosyalar `%LocalAppData%\BrokenOpener` klasöründe tutulur.

---

## English

**Broken Opener** opens the downloads Windows can't. Drop a file on it: disc images are mounted as a virtual drive, archives are extracted, and the setup inside is found for you. Free, with no ads, accounts or extra drivers.

> 🧪 **This is a beta (0.2).** The basics work and are tested, but not with every kind of real-world file. If something doesn't open, please [report it](https://github.com/HErkanuzun/BrokenOpener/issues) with the file type and the message shown.

**It opens:**

- **Disc images** – ISO, UDF, BIN/CUE, MDF/MDS, NRG, IMG/CCD/SUB, ISZ, CDI, B5T/B6T, PDI. Recognized by content, so a wrong extension doesn't matter. Multi-session discs and old game CDs with audio tracks work.
- **Virtual hard disks** – VHD, VHDX (Windows asks for administrator approval).
- **Archives** – RAR, 7z, ZIP, TAR, GZ, BZ2, XZ, ZST, CAB, ARJ, LZH, WIM/ESD, DMG, VMDK, VDI and more, including multi-part sets. If a part is missing it tells you which one. Passwords you enter are remembered (encrypted for your Windows account).
- **Setups** – EXE, MSI, MSIX, MSU. It recognizes the installer type, shows who signed it, and warns up front about 16-bit and DOS installers that can't run on 64-bit Windows.
- **Audio CD images** – tracks are extracted as WAV.

An archive that contains an ISO that contains a setup is handled in one go. **Look inside** lets you browse, search and open single files without extracting. Unsupported types get an explanation instead of an error code.

**Install:** download `BrokenOpener-0.2-Setup.exe` from the [releases page](https://github.com/HErkanuzun/BrokenOpener/releases) (or use the portable ZIP and keep its `7zip` folder next to the program). The setup needs no administrator rights. You can also install it from [Broken Hub](https://github.com/HErkanuzun/BrokenHub) with *Preview versions* turned on, where it opens as a page of the Hub. Under *Settings* you can make disc images and archives open here on double-click; turning it off gives them back to the previous program.

**How it works:** the virtual drive is Windows' own (`virtdisk`), so no driver and no administrator rights are needed. Formats Windows doesn't know are converted to a temporary ISO, which is deleted when you eject. Your original files are never changed. Archives use the official [7-Zip](https://www.7-zip.org).

**Safety:** pressing *Install* scans the setup with Windows Defender first. No scan catches everything: only run software you have the right to use, from a source you trust. See [SECURITY.md](SECURITY.md).

**Limits:** DAA, UIF, MDX, ACE and encrypted ISZ are not supported. Copy protection on old game discs isn't emulated. No built-in video player. Needs 64-bit Windows 10 or later.

**Before 1.0:** VHD/VHDX mounting, real CDI/B5T/PDI and UltraISO files, Windows 10 and very large sets still need testing. Being considered: DAA support, making ISOs from folders, creating archives and a built-in video player.

**Build:** `build.bat` downloads 7-Zip (pinned SHA-256) and builds the exe with the .NET Framework compiler that ships with Windows. `paketle.bat` also builds the installer, portable ZIP and checksums.

**The Broken family:** [Broken Screen Resizer](https://github.com/HErkanuzun/BrokenScreenResizer) (keeps a monitor's broken area out of use) · [Broken Disk Resizer](https://github.com/HErkanuzun/BrokenDiskResizer) (keeps a disk's bad sectors out of use) · [Broken Space Finder](https://github.com/HErkanuzun/BrokenSpaceFinder) (finds what fills your disk) · [Broken Microphone](https://github.com/HErkanuzun/BrokenMicrophone) (turns a phone or tablet into the computer's microphone) · **Broken Opener** · [Broken Hub](https://github.com/HErkanuzun/BrokenHub) (installs, updates and opens all the Broken tools from one place).

![Broken Opener](docs/images/screenshot-en.png)

**[Code signing policy](SECURITY.md#code-signing-policy)** · Free code signing by SignPath Foundation · Kod imzalama politikası

MIT License. 7-Zip is © Igor Pavlov, under the GNU LGPL with the unRAR restriction; its license is in the `7zip` folder and its source at [7-zip.org](https://www.7-zip.org).
