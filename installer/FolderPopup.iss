; =========================================================
; Folder Popup - Inno Setup 6 script
; Universal installer: x64 + x86, 5 languages (en, fr, de, ru, zh)
;
; Build:   build-release.ps1   (passes /DAppVer=<version from Directory.Build.props>)
; Silent:  FolderPopup-Setup-X.Y.Z.exe /VERYSILENT /SUPPRESSMSGBOXES [/ALLUSERS | /CURRENTUSER]
;            [/DIR="C:\Apps\FolderPopup"] [/LANG=english|french|german|russian|chinesesimp]
;            [/TASKS="autostart,startmenuicon,desktopicon,explorernew"]   (prefix a task with ! to turn it off)
;            [/DATAMODE=keep|backup|fresh]                    (what to do with data of a previous install, default keep)
; Remove:  unins000.exe /VERYSILENT [/PURGEDATA=1]            (default keeps the user's popups and settings)
; =========================================================

#define AppName "Folder Popup"
#ifndef AppVer
  #define AppVer "1.4.3"
#endif
#define AppExe  "FolderPopup.exe"
#define AppUrl  "https://github.com/Netut1/FolderPopup"

[Setup]
AppId={{25BE1A68-1FD7-4DEF-BB19-2B6C361E1AC8}
AppName={#AppName}
AppVersion={#AppVer}
AppVerName={#AppName} {#AppVer}
AppPublisher=Netut1
AppPublisherURL={#AppUrl}
AppSupportURL={#AppUrl}/issues
AppUpdatesURL={#AppUrl}/releases
VersionInfoVersion={#AppVer}

; Per-user by default (one user, own popups and links). The "for all users" choice is offered in a dialog at start.
DefaultDirName={autopf}\FolderPopup
DisableDirPage=no
UsePreviousAppDir=yes
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog commandline

; English is the default; the language dialog is always shown, the previous choice is remembered
ShowLanguageDialog=yes
LanguageDetectionMethod=none
UsePreviousLanguage=yes

MinVersion=10.0.14393
ArchitecturesInstallIn64BitMode=x64compatible
SetupMutex=FolderPopupSetupMutex

; The running program is closed by our own code (graceful --quit, then taskkill)
CloseApplications=no
RestartApplications=no

OutputDir=Output
OutputBaseFilename=FolderPopup-Setup-{#AppVer}
SetupIconFile=..\src\FolderPopup.App\app.ico
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName}

Compression=lzma2
SolidCompression=yes

; Wizard pictures in the colours of the app (graphite + indigo); several sizes for different screen scaling
WizardStyle=modern
WizardImageFile=assets\wizard-large-100.bmp,assets\wizard-large-150.bmp,assets\wizard-large-200.bmp
WizardSmallImageFile=assets\wizard-small-100.bmp,assets\wizard-small-150.bmp,assets\wizard-small-200.bmp
WizardImageBackColor=$1C1C1E


[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "french";  MessagesFile: "compiler:Languages\French.isl"
Name: "german";  MessagesFile: "compiler:Languages\German.isl"
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"
Name: "chinesesimp"; MessagesFile: "compiler:Languages\ChineseSimplified.isl"


[CustomMessages]
; ---- .NET ----
english.DotNetMissing=.NET 10 Desktop Runtime (%1) is required to run {#AppName}, but it was not found.%n%nOpen the download page? After installing .NET, click Next again.
french.DotNetMissing=.NET 10 Desktop Runtime (%1) est nécessaire pour exécuter {#AppName}, mais il est introuvable.%n%nOuvrir la page de téléchargement ? Après l’installation de .NET, cliquez de nouveau sur Suivant.
german.DotNetMissing=Für {#AppName} wird die .NET 10 Desktop Runtime (%1) benötigt, sie wurde aber nicht gefunden.%n%nDie Download-Seite öffnen? Klicken Sie nach der Installation von .NET erneut auf Weiter.
russian.DotNetMissing=Для работы {#AppName} нужен .NET 10 Desktop Runtime (%1), но он не найден.%n%nОткрыть страницу загрузки? После установки .NET нажмите «Далее» ещё раз.
chinesesimp.DotNetMissing=运行 {#AppName} 需要 .NET 10 Desktop Runtime (%1)，但未检测到该组件。%n%n是否打开下载页面？安装 .NET 后，请再次单击“下一步”。

english.BuildInfo=Version to install: %1
french.BuildInfo=Version à installer : %1
german.BuildInfo=Zu installierende Version: %1
russian.BuildInfo=Будет установлена версия: %1
chinesesimp.BuildInfo=将安装的版本：%1

; ---- tasks ----
english.GroupStartup=Startup
french.GroupStartup=Démarrage
german.GroupStartup=Start
russian.GroupStartup=Запуск
chinesesimp.GroupStartup=启动

english.TaskAutostart=Start {#AppName} with &Windows (quietly, in the tray: popups open instantly)
french.TaskAutostart=Lancer {#AppName} avec &Windows (discrètement, dans la zone de notification : les popups s’ouvrent instantanément)
german.TaskAutostart={#AppName} mit &Windows starten (unauffällig im Infobereich: Popups öffnen sich sofort)
russian.TaskAutostart=Запускать {#AppName} вместе с &Windows (тихо, в трее: попапы открываются мгновенно)
chinesesimp.TaskAutostart=随 &Windows 启动 {#AppName}（静默运行于系统托盘中，弹出窗口可立即打开）
english.TaskExplorerNew=Add “New → Popup” to the Explorer right-click menu
french.TaskExplorerNew=Ajouter « Nouveau → Popup » au menu contextuel de l’Explorateur
german.TaskExplorerNew=„Neu → Popup“ zum Explorer-Kontextmenü hinzufügen
russian.TaskExplorerNew=Добавить «Создать → Попап» в контекстное меню проводника
chinesesimp.TaskExplorerNew=在文件资源管理器右键菜单中添加“新建 → 弹出窗口”

english.GroupShortcuts=Shortcuts
french.GroupShortcuts=Raccourcis
german.GroupShortcuts=Verknüpfungen
russian.GroupShortcuts=Ярлыки
chinesesimp.GroupShortcuts=快捷方式

english.TaskStartMenu=In the &Start menu app list
french.TaskStartMenu=Dans la liste des applications du menu &Démarrer
german.TaskStartMenu=In der App-Liste des &Startmenüs
russian.TaskStartMenu=В списке приложений меню &Пуск
chinesesimp.TaskStartMenu=显示在“&开始”菜单的应用列表中

; ---- data of a previous installation (wizard page) ----
english.DataTitle=Existing data found
french.DataTitle=Données existantes détectées
german.DataTitle=Vorhandene Daten gefunden
russian.DataTitle=Найдены прежние данные
chinesesimp.DataTitle=检测到现有数据

english.DataDesc=Choose what to do with your popups and settings from the previous version.
french.DataDesc=Choisissez ce qu’il faut faire des popups et paramètres de la version précédente.
german.DataDesc=Wählen Sie, was mit Ihren Popups und Einstellungen der vorherigen Version geschehen soll.
russian.DataDesc=Выберите, что сделать с попапами и настройками прежней версии.
chinesesimp.DataDesc=请选择如何处理上一版本中的弹出窗口和设置。

english.DataSub=Data location: %1%nThere are your popups (links, icons), settings and the operation journal. Your files and programs are never touched. Nothing is deleted in any option.
french.DataSub=Emplacement des données : %1%nIl contient vos popups (liens, icônes), vos paramètres et le journal des opérations. Vos fichiers et programmes ne sont jamais modifiés. Aucune option ne supprime quoi que ce soit.
german.DataSub=Speicherort der Daten: %1%nDort liegen Ihre Popups (Verknüpfungen, Symbole), die Einstellungen und das Vorgangsprotokoll. Ihre Dateien und Programme werden nie verändert. Keine der Optionen löscht etwas.
russian.DataSub=Где лежат данные: %1%nТам ваши попапы (ссылки, иконки), настройки и журнал действий. Ваши файлы и программы не затрагиваются. Ни один вариант ничего не удаляет.
chinesesimp.DataSub=数据位置：%1%n其中包含您的弹出窗口（链接和图标）、设置及操作日志。您的文件和程序不会受到影响。无论选择哪个选项，都不会删除任何内容。

english.DataKeep=Keep and update automatically (recommended)
french.DataKeep=Conserver et mettre à jour automatiquement (recommandé)
german.DataKeep=Behalten und automatisch aktualisieren (empfohlen)
russian.DataKeep=Сохранить и обновить автоматически
chinesesimp.DataKeep=保留并自动更新（推荐） (рекомендуется)

english.DataBackup=Keep, and first make a backup copy next to it
french.DataBackup=Conserver, après avoir fait une copie de sauvegarde à côté
german.DataBackup=Behalten und vorher eine Sicherungskopie daneben anlegen
russian.DataBackup=Сохранить, предварительно сделав резервную копию рядом
chinesesimp.DataBackup=保留，并先在旁边创建备份副本

english.DataFresh=Start fresh (the old data is moved to a backup folder)
french.DataFresh=Repartir de zéro (les anciennes données sont déplacées dans un dossier de sauvegarde)
german.DataFresh=Neu beginnen (die alten Daten werden in einen Sicherungsordner verschoben)
russian.DataFresh=Начать с чистого листа (старые данные переедут в папку-копию)
chinesesimp.DataFresh=重新开始（旧数据将移动到备份文件夹）

english.ReadyData=Existing data: %1
french.ReadyData=Données existantes : %1
german.ReadyData=Vorhandene Daten: %1
russian.ReadyData=Прежние данные: %1
chinesesimp.ReadyData=现有数据：%1

; ---- uninstall question ----
english.UninstTitle=What should happen to your data?
french.UninstTitle=Que faire de vos données ?
german.UninstTitle=Was soll mit Ihren Daten geschehen?
russian.UninstTitle=Что сделать с вашими данными?
chinesesimp.UninstTitle=如何处理您的数据？

english.UninstText=Folder Popup will be removed and the popup shortcuts will be deleted from your desktop.%n%nYour popups, their links and icons and the settings are stored in:%n%1%n%nThe folder with files moved from the desktop and all your own files and programs are never deleted.%n%n"Keep" is the safe choice: after a reinstall everything comes back.
french.UninstText=Folder Popup va être supprimé et les raccourcis des popups seront retirés de votre bureau.%n%nVos popups, leurs liens et icônes ainsi que les paramètres sont stockés dans :%n%1%n%nLe dossier des fichiers déplacés depuis le bureau, ainsi que vos fichiers et programmes, ne sont jamais supprimés.%n%n« Conserver » est le choix sûr : après une réinstallation, tout revient.
german.UninstText=Folder Popup wird entfernt und die Popup-Verknüpfungen werden vom Desktop gelöscht.%n%nIhre Popups, deren Verweise und Symbole sowie die Einstellungen liegen in:%n%1%n%nDer Ordner mit den vom Desktop verschobenen Dateien sowie alle Ihre eigenen Dateien und Programme werden nie gelöscht.%n%n„Behalten“ ist die sichere Wahl: Nach einer Neuinstallation ist alles wieder da.
russian.UninstText=Folder Popup будет удалён, а ярлыки попапов исчезнут с рабочего стола.%n%nВаши попапы, их ссылки и иконки и настройки лежат здесь:%n%1%n%nПапка с файлами, перенесёнными с рабочего стола, и все ваши файлы и программы не удаляются никогда.%n%n«Сохранить» — безопасный выбор: после повторной установки всё вернётся.
chinesesimp.UninstText=将卸载 Folder Popup，并从桌面移除弹出窗口快捷方式。%n%n您的弹出窗口、链接、图标和设置保存在此处：%n%1%n%n从桌面移动过来的文件夹，以及您自己的所有文件和程序都不会被删除。%n%n选择“保留”是最安全的方式：重新安装后，所有内容都会恢复。

english.UninstKeep=Keep my data
french.UninstKeep=Conserver mes données
german.UninstKeep=Daten behalten
russian.UninstKeep=Сохранить данные
chinesesimp.UninstKeep=保留我的数据

english.UninstPurge=Delete my data
french.UninstPurge=Supprimer mes données
german.UninstPurge=Daten löschen
russian.UninstPurge=Удалить данные
chinesesimp.UninstPurge=删除我的数据

english.UninstAbort=Cancel
french.UninstAbort=Annuler
german.UninstAbort=Abbrechen
russian.UninstAbort=Отмена
chinesesimp.UninstAbort=取消

; ---- finish page ----
english.FinishPinHint=To pin the program to the taskbar: open the Start menu, right-click Folder Popup and choose "Pin to taskbar" (Windows does not allow installers to do this for you).
french.FinishPinHint=Pour épingler le programme à la barre des tâches : ouvrez le menu Démarrer, faites un clic droit sur Folder Popup et choisissez « Épingler à la barre des tâches » (Windows n’autorise pas les programmes d’installation à le faire à votre place).
german.FinishPinHint=So heften Sie das Programm an die Taskleiste: Öffnen Sie das Startmenü, klicken Sie mit der rechten Maustaste auf Folder Popup und wählen Sie „An Taskleiste anheften“ (Windows erlaubt Installationsprogrammen das nicht).
russian.FinishPinHint=Чтобы закрепить программу на панели задач: откройте меню «Пуск», нажмите правой кнопкой на Folder Popup и выберите «Закрепить на панели задач» (Windows не позволяет установщикам делать это за вас).
chinesesimp.FinishPinHint=要将程序固定到任务栏：打开“开始”菜单，右键单击 Folder Popup，然后选择“固定到任务栏”（Windows 不允许安装程序代您执行此操作）。

english.StatusConfigure=Configuring {#AppName}...
french.StatusConfigure=Configuration de {#AppName}...
german.StatusConfigure={#AppName} wird eingerichtet...
russian.StatusConfigure=Настройка {#AppName}...
chinesesimp.StatusConfigure=正在配置 {#AppName}...

english.StatusClosing=Closing {#AppName}...
french.StatusClosing=Fermeture de {#AppName}...
german.StatusClosing={#AppName} wird beendet...
russian.StatusClosing=Закрытие {#AppName}...
chinesesimp.StatusClosing=正在关闭 {#AppName}...


[Files]
; Both builds are included, only the matching one is installed
Source: "..\publish\x64\FolderPopup_x64.exe"; DestDir: "{app}"; DestName: "{#AppExe}"; Check: IsX64Compatible; Flags: ignoreversion
Source: "..\publish\x86\FolderPopup_x86.exe"; DestDir: "{app}"; DestName: "{#AppExe}"; Check: not IsX64Compatible; Flags: ignoreversion


[Tasks]
Name: "autostart";    Description: "{cm:TaskAutostart}";    GroupDescription: "{cm:GroupStartup}"
Name: "startmenuicon"; Description: "{cm:TaskStartMenu}";   GroupDescription: "{cm:GroupShortcuts}"
Name: "desktopicon";  Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:GroupShortcuts}"; Flags: unchecked
Name: "explorernew";  Description: "{cm:TaskExplorerNew}";  GroupDescription: "{cm:GroupShortcuts}"; Flags: unchecked


[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: startmenuicon
Name: "{autodesktop}\{#AppName}";  Filename: "{app}\{#AppExe}"; Tasks: desktopicon


[Run]
; Order matters: settings and data choice first (no instance is running), then repair of old shortcuts, then the program.
; runasoriginaluser: for an "all users" install the data belongs to the user who started Setup, not to the elevated account.
Filename: "{app}\{#AppExe}"; Parameters: "{code:ConfigureParams}"; StatusMsg: "{cm:StatusConfigure}"; Flags: runhidden runasoriginaluser waituntilterminated
Filename: "{app}\{#AppExe}"; Parameters: "--repair"; Flags: runhidden runasoriginaluser waituntilterminated
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent runasoriginaluser


[UninstallRun]
; Stops the program, removes the popup shortcuts and the autostart entry; with --purge also the program data
Filename: "{app}\{#AppExe}"; Parameters: "{code:CleanupParams}"; RunOnceId: "FolderPopupCleanup"; Flags: runhidden


[Code]

var
  DataPage: TInputOptionWizardPage;
  PurgeData: Boolean;


{ ---------- helpers ---------- }

function Arch: String;
begin
  if IsX64Compatible then
    Result := 'x64'
  else
    Result := 'x86';
end;

{ Value of a command line option such as /DATAMODE=backup (works in Setup and in the uninstaller) }
function CmdParam(const Name, Default: String): String;
var
  I: Integer;
  S, Prefix: String;
begin
  Result := Default;
  Prefix := '/' + Uppercase(Name) + '=';
  for I := 1 to ParamCount do
  begin
    S := ParamStr(I);
    if Pos(Prefix, Uppercase(S)) = 1 then
    begin
      Result := Copy(S, Length(Prefix) + 1, MaxInt);
      Exit;
    end;
  end;
end;

function DataDir: String;
begin
  Result := ExpandConstant('{userappdata}\FolderPopup');
end;

function HasOldData: Boolean;
begin
  Result := DirExists(DataDir);
end;

{ language of the program = language chosen for the installer }
function LangCode: String;
begin
  if ActiveLanguage = 'french' then
    Result := 'fr'
  else if ActiveLanguage = 'german' then
    Result := 'de'
  else if ActiveLanguage = 'russian' then
    Result := 'ru'
  else if ActiveLanguage = 'chinesesimp' then
    Result := 'zh'
  else
    Result := 'en';
end;

{ keep | backup | fresh }
function ChosenDataMode: String;
begin
  Result := 'keep';
  if not HasOldData then
    Exit;
  if WizardSilent then
  begin
    Result := Lowercase(CmdParam('DATAMODE', 'keep'));
    if (Result <> 'backup') and (Result <> 'fresh') then
      Result := 'keep';
  end
  else if DataPage <> nil then
  begin
    if DataPage.Values[1] then
      Result := 'backup'
    else if DataPage.Values[2] then
      Result := 'fresh';
  end;
end;

{ parameters for FolderPopup.exe --configure (see [Run]) }
function ConfigureParams(Param: String): String;
var
  Auto: String;
begin
  if WizardIsTaskSelected('autostart') then
    Auto := 'on'
  else
    Auto := 'off';
  Result := '--configure --autostart ' + Auto + ' --data ' + ChosenDataMode;
  { the Explorer item is only switched on here; an update never removes it (it is turned off in the app or on uninstall) }
  if WizardIsTaskSelected('explorernew') then
    Result := Result + ' --explorer on';
  { the language is set only on a clean install (or a fresh start): an update keeps the language chosen in the app }
  if (not HasOldData) or (ChosenDataMode = 'fresh') then
    Result := Result + ' --lang ' + LangCode;
end;

function CleanupParams(Param: String): String;
begin
  Result := '--cleanup';
  if PurgeData then
    Result := Result + ' --purge';
end;


{ ---------- .NET ---------- }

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


{ ---------- Setup events ---------- }

function InitializeSetup: Boolean;
begin
  Result := True;
  { a silent install cannot show a question: without .NET it stops with a non-zero exit code }
  if WizardSilent and (not IsDotNet10Installed) then
  begin
    Log('.NET 10 Desktop Runtime is missing, silent installation cancelled.');
    Result := False;
  end;
end;

procedure InitializeWizard;
begin
  DataPage := CreateInputOptionPage(
    wpSelectTasks,
    CustomMessage('DataTitle'),
    CustomMessage('DataDesc'),
    FmtMessage(CustomMessage('DataSub'), [DataDir]),
    True,
    False
  );
  DataPage.Add(CustomMessage('DataKeep'));
  DataPage.Add(CustomMessage('DataBackup'));
  DataPage.Add(CustomMessage('DataFresh'));
  DataPage.Values[0] := True;
end;

{ the question about old data is shown only when there is something to ask about }
function ShouldSkipPage(PageID: Integer): Boolean;
begin
  Result := False;
  if (DataPage <> nil) and (PageID = DataPage.ID) then
    Result := not HasOldData;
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
  Result := MemoDirInfo;
  if MemoTasksInfo <> '' then
    Result := Result + NewLine + NewLine + MemoTasksInfo;
  if HasOldData then
  begin
    if DataPage <> nil then
    begin
      if DataPage.Values[1] then
        Result := Result + NewLine + NewLine + FmtMessage(CustomMessage('ReadyData'), [CustomMessage('DataBackup')])
      else if DataPage.Values[2] then
        Result := Result + NewLine + NewLine + FmtMessage(CustomMessage('ReadyData'), [CustomMessage('DataFresh')])
      else
        Result := Result + NewLine + NewLine + FmtMessage(CustomMessage('ReadyData'), [CustomMessage('DataKeep')]);
    end;
  end;
  Result := Result + NewLine + NewLine + FmtMessage(CustomMessage('BuildInfo'), [Arch]);
end;

{ Closes a running copy before the files are replaced: gracefully (--quit, understood by version 1.3 and newer), then by force }
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Exe: String;
  MS, LS: Cardinal;
  RC: Integer;
begin
  Result := '';
  WizardForm.StatusLabel.Caption := CustomMessage('StatusClosing');
  Exe := ExpandConstant('{app}\{#AppExe}');

  if FileExists(Exe) then
    if GetVersionNumbers(Exe, MS, LS) then
      if ((MS shr 16) > 1) or (((MS shr 16) = 1) and ((MS and $FFFF) >= 3)) then
        Exec(Exe, '--quit', '', SW_HIDE, ewWaitUntilTerminated, RC);

  Sleep(500);
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /T /IM {#AppExe}', '', SW_HIDE, ewWaitUntilTerminated, RC);
  Sleep(500);
end;

procedure CurPageChanged(CurPageID: Integer);
begin
  if CurPageID = wpFinished then
    WizardForm.FinishedLabel.Caption :=
      WizardForm.FinishedLabel.Caption + #13#10#13#10 + CustomMessage('FinishPinHint');
end;


{ ---------- Uninstall events ---------- }

{ Asks what to do with the program data. Silent removal keeps the data unless /PURGEDATA=1 is given. }
function InitializeUninstall: Boolean;
var
  Labels: TArrayOfString;
  R: Integer;
begin
  Result := True;
  PurgeData := False;

  if UninstallSilent then
  begin
    PurgeData := (CmdParam('PURGEDATA', '0') = '1');
    Exit;
  end;

  { nothing stored: nothing to ask }
  if not DirExists(ExpandConstant('{userappdata}\FolderPopup')) then
    Exit;

  SetArrayLength(Labels, 3);
  Labels[0] := CustomMessage('UninstKeep');
  Labels[1] := CustomMessage('UninstPurge');
  Labels[2] := CustomMessage('UninstAbort');

  R := TaskDialogMsgBox(
    CustomMessage('UninstTitle'),
    FmtMessage(CustomMessage('UninstText'), [ExpandConstant('{userappdata}\FolderPopup')]),
    mbConfirmation,
    MB_YESNOCANCEL,
    Labels,
    IDYES
  );

  if R = IDCANCEL then
    Result := False
  else if R = IDNO then
    PurgeData := True;
end;
