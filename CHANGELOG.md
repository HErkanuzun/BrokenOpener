# Changelog

All notable changes to Broken Opener. The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/).

## [0.2] - 2026-12-14

### Added
- Opens inside Broken Hub 1.4 as a page of its window. It still works on its own as before; files double-clicked in Explorer go to whichever is open.

## [0.1] - 2026-12-14

First public beta.

### Added
- **Virtual drive** through Windows' own `virtdisk`: no extra driver, no administrator rights, works while a torrent app is still sharing the file. VHD/VHDX mount with a UAC prompt.
- **Disc images recognized by content**: ISO/UDF, BIN/CUE, MDF/MDS, NRG, IMG/CCD/SUB, ISZ, CDI, B5T/B6T, PDI. Raw sectors are converted to a temporary ISO that is deleted on eject. Multi-session discs; audio tracks are extracted as WAV.
- **Archives** through the official 7-Zip 26.06: RAR, 7z, ZIP, TAR and many more, multi-part sets opened from any part, missing parts named, passwords remembered with DPAPI. Free space is checked before extracting.
- **One go**: an archive with a disc image or another archive inside is opened all the way to the setup.
- **Setup detection**: Inno Setup, NSIS, WiX, InstallShield, Advanced Installer, Squirrel, MSI, MSIX and others, with the signer's name. 16-bit and DOS installers are explained instead of failing.
- **Windows Defender scan** of the setup before it runs; scan of a whole disc or folder from the menu.
- **Look inside**: browse and search an archive, open a single file, extract a selection.
- **File types**: one-click association for disc images and archives for the current user; turning it off restores the previous program.
- Explanations for files that can't be opened (`.torrent`, `.apk`, `.daa`, console images, unfinished downloads).
- The setup installs for the current user and needs no administrator rights.
- Turkish and English, the same design, installer and portable ZIP as the rest of the Broken family.
