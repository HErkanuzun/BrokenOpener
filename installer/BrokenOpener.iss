; Broken Opener - kurulum paketi (Inno Setup 6)
; Derleme: paketle.bat  (ya da: ISCC.exe /DAppVersion=0.1 installer\BrokenOpener.iss, önce build.bat)
;
; - Program normal kullanıcı olarak çalışır; kurulum Program Files'a yapıldığı için kurulum paketi yönetici izni ister.
; - Program kuruluysa aynı yere üzerine kurar (güncelleme); çalışan kopya önce düzgünce kapatılır.
; - Windows "Uygulamalar" listesinde sürümüyle görünür. Kaldırırken ayarların da silinip silinmeyeceği sorulur.

#ifndef AppVersion
  #define AppVersion "0.1"
#endif
#define AppName "Broken Opener"
#define AppExe "BrokenOpener.exe"
#define AppUrl "https://github.com/HErkanuzun/BrokenOpener"

[Setup]
; AppId hiç değişmemeli: güncellemenin eski kurulumu bulması buna bağlı
AppId={{31D8485C-7BE4-4E87-AC55-E305056BF9F8}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher=HErkanuzun
AppPublisherURL={#AppUrl}
AppSupportURL={#AppUrl}/issues
AppUpdatesURL={#AppUrl}/releases
AppCopyright=Copyright (c) 2026 HErkanuzun. MIT License.
VersionInfoVersion={#AppVersion}.0.0
VersionInfoProductName={#AppName}
VersionInfoDescription={#AppName} Setup
DefaultDirName={autopf}\{#AppName}
DisableProgramGroupPage=yes
DisableDirPage=auto
UsePreviousAppDir=yes
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
LicenseFile=..\LICENSE
SetupIconFile=..\src\app.ico
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName}
OutputDir=..\dist
OutputBaseFilename=BrokenOpener-{#AppVersion}-Setup
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
RestartApplications=no
ShowLanguageDialog=auto

[Languages]
Name: "turkish"; MessagesFile: "compiler:Languages\Turkish.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[CustomMessages]
turkish.DeleteData=Ayarlar da silinsin mi?%n%n(%1)
english.DeleteData=Also delete the settings?%n%n(%1)
turkish.Warning=ISO ve RAR dosyalarına çift tıklayınca Broken Opener'da açılsın istersen programdaki Ayarlar bölümünden tek tıkla açabilirsin.
english.Warning=To make ISO and RAR files open in Broken Opener on double-click, turn it on with one click under Settings in the program.

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "..\bin\{#AppExe}"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\bin\7zip\*"; DestDir: "{app}\7zip"; Flags: ignoreversion
Source: "..\LICENSE"; DestDir: "{app}"; DestName: "LICENSE.txt"; Flags: ignoreversion
Source: "..\packaging\README.txt"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent runasoriginaluser

[UninstallRun]
; Açık kopya varsa önce düzgünce kapatılır
Filename: "{app}\{#AppExe}"; Parameters: "--exit"; Flags: waituntilterminated runhidden; RunOnceId: "CloseApp"
; Dosya türleri eski programlarına döner, takılı geçici diskler çıkarılır
Filename: "{app}\{#AppExe}"; Parameters: "--unregister"; Flags: waituntilterminated runhidden; RunOnceId: "Unregister"

[Code]
// Dosyalar değiştirilmeden önce çalışan kopya düzgünce kapatılır:
// yeni exe geçici klasörden "--exit" ile çalıştırılır.
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  ResultCode: Integer;
begin
  ExtractTemporaryFile('{#AppExe}');
  Exec(ExpandConstant('{tmp}\{#AppExe}'), '--exit', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  Result := '';
end;

procedure CurPageChanged(CurPageID: Integer);
begin
  if CurPageID = wpFinished then
    WizardForm.FinishedLabel.Caption := WizardForm.FinishedLabel.Caption + #13#10#13#10 + CustomMessage('Warning');
end;

// Kaldırma bitince kullanıcı verisi sorulur (sessiz kaldırmada dokunulmaz)
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  DataDir: String;
begin
  if CurUninstallStep = usPostUninstall then
  begin
    DataDir := ExpandConstant('{localappdata}\BrokenOpener');
    if DirExists(DataDir) then DelTree(DataDir, True, True, True);      // geçici dosyalar
    DataDir := ExpandConstant('{userappdata}\BrokenOpener');
    if DirExists(DataDir) and not UninstallSilent then
      if MsgBox(FmtMessage(CustomMessage('DeleteData'), [DataDir]), mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES then
        DelTree(DataDir, True, True, True);
  end;
end;
