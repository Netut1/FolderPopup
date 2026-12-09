
; =========================================================
; Folder Popup - Inno Setup Script
; Universal installer: x64 + x86
; =========================================================

#define AppName "Folder Popup"
#define AppVer  "1.2.3"
#define AppExe  "FolderPopup.exe"

[Setup]
AppId={{25BE1A68-1FD7-4DEF-BB19-2B6C361E1AC8}
AppName={#AppName}
AppVersion={#AppVer}
AppPublisher=Netut1

DefaultDirName={autopf}\FolderPopup
DisableDirPage=auto
DisableProgramGroupPage=yes

ShowLanguageDialog=yes
UsePreviousLanguage=yes

PrivilegesRequired=lowest

MinVersion=10.0.14393
ArchitecturesInstallIn64BitMode=x64compatible

RestartApplications=no

OutputDir=Output
OutputBaseFilename=FolderPopup-Setup-{#AppVer}

Compression=zip
SolidCompression=yes

WizardStyle=modern
UninstallDisplayIcon={app}\{#AppExe}


; =========================================================
; LANGUAGES
; =========================================================

[Languages]
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"


; =========================================================
; CUSTOM MESSAGES
; =========================================================

[CustomMessages]

english.DotNetMissing=.NET 10 Desktop Runtime (%1) is required to run {#AppName}, but it was not found.%n%nOpen the download page? After installing .NET, click Next again.

russian.DotNetMissing=Для работы {#AppName} нужен .NET 10 Desktop Runtime (%1), но он не найден.%n%nОткрыть страницу загрузки? После установки .NET нажмите «Далее» ещё раз.

english.PinTaskbar=Pin to the &taskbar
russian.PinTaskbar=Закрепить на &панели задач

english.BuildInfo=Version to install: %1
russian.BuildInfo=Будет установлена версия: %1


; =========================================================
; FILES
; Include both builds, install only the matching one
; =========================================================

[Files]

Source: "..\publish\x64\FolderPopup_x64.exe"; DestDir: "{app}"; DestName: "{#AppExe}"; Check: IsX64Compatible; Flags: ignoreversion

Source: "..\publish\x86\FolderPopup_x86.exe"; DestDir: "{app}"; DestName: "{#AppExe}"; Check: not IsX64Compatible; Flags: ignoreversion


; =========================================================
; OPTIONAL TASKS (checkboxes on the "Select Additional Tasks" page)
; =========================================================

[Tasks]

Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked
Name: "taskbarpin"; Description: "{cm:PinTaskbar}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked


; =========================================================
; SHORTCUTS
; =========================================================

[Icons]

Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon


; =========================================================
; RUN AFTER INSTALLATION
; =========================================================

[Run]

Filename: "{app}\{#AppExe}"; Parameters: "--repair"; Flags: runhidden

; Best effort: Windows has no official API for pinning, the app tries a workaround and ignores failures
Filename: "{app}\{#AppExe}"; Parameters: "--pin-taskbar"; Tasks: taskbarpin; Flags: runhidden

Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent


; =========================================================
; CLEANUP BEFORE UNINSTALL
; =========================================================

[UninstallRun]

Filename: "{app}\{#AppExe}"; Parameters: "--cleanup"; RunOnceId: "FolderPopupCleanup"; Flags: runhidden


; =========================================================
; CODE
; =========================================================

[Code]


function Arch: String;
begin
  if IsX64Compatible then
    Result := 'x64'
  else
    Result := 'x86';
end;

function IsDotNet10Installed: Boolean;
var
  Names: TArrayOfString;
  I: Integer;
  FindRec: TFindRec;
  Dir: String;
  Found: Boolean;
begin
  Result := False;

  if IsX64Compatible then
    Found := RegGetValueNames(
      HKLM64,
      'SOFTWARE\dotnet\Setup\InstalledVersions\x64\sharedfx\Microsoft.WindowsDesktop.App',
      Names
    )
  else
    Found := RegGetValueNames(
      HKLM32,
      'SOFTWARE\dotnet\Setup\InstalledVersions\x86\sharedfx\Microsoft.WindowsDesktop.App',
      Names
    );

  if Found then
    for I := 0 to GetArrayLength(Names) - 1 do
      if Copy(Names[I], 1, 3) = '10.' then
      begin
        Result := True;
        Exit;
      end;

  if IsX64Compatible then
    Dir := ExpandConstant('{commonpf64}\dotnet')
  else
    Dir := ExpandConstant('{commonpf32}\dotnet');

  if FindFirst(
    Dir + '\shared\Microsoft.WindowsDesktop.App\10.*',
    FindRec
  ) then
  begin
    FindClose(FindRec);
    Result := True;
  end;
end;


function CheckDotNet: Boolean;
var
  ErrCode: Integer;
begin
  Result := IsDotNet10Installed;

  if not Result then
    if MsgBox(
      FmtMessage(CustomMessage('DotNetMissing'), [Arch]),
      mbConfirmation,
      MB_YESNO
    ) = IDYES then
      ShellExec(
        'open',
        'https://dotnet.microsoft.com/download/dotnet/10.0/runtime/desktop',
        '',
        '',
        SW_SHOWNORMAL,
        ewNoWait,
        ErrCode
      );
end;



function UpdateReadyMemo(
  Space,
  NewLine,
  MemoUserInfoInfo,
  MemoDirInfo,
  MemoTypeInfo,
  MemoComponentsInfo,
  MemoGroupInfo,
  MemoTasksInfo: String
): String;
begin
  Result :=
    MemoDirInfo +
    NewLine +
    NewLine +
    FmtMessage(CustomMessage('BuildInfo'), [Arch]);
end;



function NextButtonClick(CurPageID: Integer): Boolean;
begin
  Result := True;

  if (CurPageID = wpSelectDir) or (CurPageID = wpReady) then
    if not CheckDotNet then
    begin
      Result := False;
      Exit;
    end;
end;
