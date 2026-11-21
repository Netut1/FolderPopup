; ===== Настройки (подставь свои) =====
#define AppName "Folder Popup"
#define AppVer  "1.1.0"
#define AppExe  "FolderPopup.exe"
; Ссылка на публичный репозиторий без слеша в конце, например https://github.com/ник/репозиторий
#define Repo    "https://github.com/Netut1/FolderPopup"

#if Repo == "https://github.com/USER/REPO"
  #error Укажи в Repo ссылку на свой GitHub-репозиторий
#endif

; SHA-256 скачиваемых exe (необязательно, пусто = без проверки): /DSha256x64=... /DSha256x86=...
#ifndef Sha256x64
  #define Sha256x64 ""
#endif
#ifndef Sha256x86
  #define Sha256x86 ""
#endif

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
; Windows 10 1607 или новее (требование .NET 10); на более старых системах установщик не запустится
MinVersion=10.0.14393
; Один установщик на все системы: на 64-разрядной Windows ставится x64, на 32-разрядной x86
ArchitecturesInstallIn64BitMode=x64compatible
RestartApplications=no
OutputDir=Output
OutputBaseFilename=FolderPopup-Setup-{#AppVer}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
UninstallDisplayIcon={app}\{#AppExe}

[Languages]
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[CustomMessages]
english.DotNetMissing=.NET 10 Desktop Runtime (%1) is required to run {#AppName}, but it was not found.%n%nOpen the download page? After installing .NET, click Next again.
russian.DotNetMissing=Для работы {#AppName} нужен .NET 10 Desktop Runtime (%1), но он не найден.%n%nОткрыть страницу загрузки? После установки .NET нажмите «Далее» ещё раз.
english.DownloadFailed=Could not download {#AppName} from GitHub. Check your internet connection and try again.
russian.DownloadFailed=Не удалось скачать {#AppName} с GitHub. Проверьте подключение к интернету и повторите попытку.
english.BuildInfo=Version to install: %1
russian.BuildInfo=Будет установлена версия: %1

[Files]
; Нужный exe (x64 или x86) скачивается на странице подготовки и копируется из временной папки
Source: "{tmp}\{#AppExe}"; DestDir: "{app}"; Flags: external ignoreversion

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"

[Run]
; Старые ярлыки (в том числе от версии 1.x) привязываем к установленной программе
Filename: "{app}\{#AppExe}"; Parameters: "--repair"; Flags: runhidden
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent

[UninstallRun]
Filename: "{app}\{#AppExe}"; Parameters: "--cleanup"; RunOnceId: "FolderPopupCleanup"; Flags: runhidden

[Code]
var
  DownloadPage: TDownloadWizardPage;

// Разрядность устанавливаемой версии: x64 на 64-разрядной Windows (и ARM64 с эмуляцией x64), иначе x86
function Arch: String;
begin
  if IsX64Compatible then Result := 'x64' else Result := 'x86';
end;

function ExeUrl: String;
begin
  Result := '{#Repo}/releases/download/v{#AppVer}/FolderPopup_' + Arch + '.exe';
end;

function ExeSha: String;
begin
  if IsX64Compatible then Result := '{#Sha256x64}' else Result := '{#Sha256x86}';
end;

// Установлен ли .NET 10 Desktop Runtime нужной разрядности
function IsDotNet10Installed: Boolean;
var
  Names: TArrayOfString;
  I: Integer;
  FindRec: TFindRec;
  Dir: String;
  Found: Boolean;
begin
  Result := False;

  // Способ 1: реестр
  if IsX64Compatible then
    Found := RegGetValueNames(HKLM64, 'SOFTWARE\dotnet\Setup\InstalledVersions\x64\sharedfx\Microsoft.WindowsDesktop.App', Names)
  else
    Found := RegGetValueNames(HKLM32, 'SOFTWARE\dotnet\Setup\InstalledVersions\x86\sharedfx\Microsoft.WindowsDesktop.App', Names);
  if Found then
    for I := 0 to GetArrayLength(Names) - 1 do
      if Copy(Names[I], 1, 3) = '10.' then
      begin
        Result := True;
        Exit;
      end;

  // Способ 2: стандартная папка рантайма
  if IsX64Compatible then Dir := ExpandConstant('{commonpf64}\dotnet') else Dir := ExpandConstant('{commonpf32}\dotnet');
  if FindFirst(Dir + '\shared\Microsoft.WindowsDesktop.App\10.*', FindRec) then
  begin
    FindClose(FindRec);
    Result := True;
  end;
end;

// Если .NET нет, предлагаем открыть страницу загрузки; шаг «Далее» блокируется
function CheckDotNet: Boolean;
var
  ErrCode: Integer;
begin
  Result := IsDotNet10Installed;
  if not Result then
    if MsgBox(FmtMessage(CustomMessage('DotNetMissing'), [Arch]), mbConfirmation, MB_YESNO) = IDYES then
      ShellExec('open', 'https://dotnet.microsoft.com/download/dotnet/10.0/runtime/desktop', '', '', SW_SHOWNORMAL, ewNoWait, ErrCode);
end;

function OnDownloadProgress(const Url, FileName: String; const Progress, ProgressMax: Int64): Boolean;
begin
  Result := True;   // продолжать загрузку
end;

procedure InitializeWizard;
begin
  DownloadPage := CreateDownloadPage(SetupMessage(msgWizardPreparing), SetupMessage(msgPreparingDesc), @OnDownloadProgress);
end;

// На странице «Всё готово к установке» показываем, какая версия будет установлена
function UpdateReadyMemo(Space, NewLine, MemoUserInfoInfo, MemoDirInfo, MemoTypeInfo, MemoComponentsInfo, MemoGroupInfo, MemoTasksInfo: String): String;
begin
  Result := MemoDirInfo + NewLine + NewLine + FmtMessage(CustomMessage('BuildInfo'), [Arch]);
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

  if CurPageID = wpReady then
  begin
    DownloadPage.Clear;
    DownloadPage.Add(ExeUrl, '{#AppExe}', ExeSha);
    DownloadPage.Show;
    try
      try
        DownloadPage.Download;
      except
        if not DownloadPage.AbortedByUser then
          SuppressibleMsgBox(CustomMessage('DownloadFailed') + #13#10#13#10 + GetExceptionMessage, mbCriticalError, MB_OK, IDOK);
        Result := False;
      end;
    finally
      DownloadPage.Hide;
    end;
  end;
end;
