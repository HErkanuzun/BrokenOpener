@echo off
rem Broken Opener - derleme betigi. Windows'un icindeki .NET Framework derleyicisini kullanir, ekstra kurulum gerekmez.
cd /d "%~dp0"
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
if not exist "%CSC%" (
  echo .NET Framework 4 derleyicisi bulunamadi.
  if "%1"=="" pause
  exit /b 1
)

rem Arsiv motoru: resmi 7-Zip (surumu ve SHA-256 ozeti scripts\get-7zip.ps1 icinde sabit)
if not exist 7zip\7z.dll powershell -NoProfile -ExecutionPolicy Bypass -File scripts\get-7zip.ps1
if not exist 7zip\7z.dll (
  echo 7-Zip indirilemedi; internet baglantisini kontrol et.
  if "%1"=="" pause
  exit /b 1
)
if not exist bin\7zip mkdir bin\7zip
copy /y 7zip\*.* bin\7zip >nul
"%CSC%" /nologo /codepage:65001 /target:winexe /optimize+ /platform:anycpu ^
  /win32icon:src\app.ico /win32manifest:src\app.manifest ^
  /resource:src\app.ico,BrokenOpener.app.ico /resource:src\logo.png,BrokenOpener.logo.png ^
  /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Core.dll /r:Microsoft.VisualBasic.dll /r:System.Security.dll ^
  /out:bin\BrokenOpener.exe src\*.cs
if errorlevel 1 (
  echo.
  echo DERLEME HATASI
  if "%1"=="" pause
  exit /b 1
)
echo.
echo TAMAM: bin\BrokenOpener.exe
if "%1"=="" pause
