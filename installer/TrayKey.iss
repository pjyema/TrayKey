; SPDX-FileCopyrightText: 2026 TrayKey contributors
; SPDX-License-Identifier: GPL-3.0-or-later
; With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

; TrayKey's installer: per user, no administrator rights, nothing outside the user's own profile.
;
; Built by tools/release/build-release.ps1 with Inno Setup 7.1 (https://jrsoftware.org/isinfo.php), from the same
; folder the portable ZIP is made of:
;
;   ISCC.exe /DAppVersion=1.0.0 /DSourceDir=<staged app folder> /DOutputDir=<folder> installer\TrayKey.iss
;
; It installs to %LOCALAPPDATA%\Programs\TrayKey, adds a Start menu entry, and can start the app with Windows by
; writing the same Run entry the app's own setting writes. The uninstaller removes the app and that entry, and leaves
; the settings and the log in %LOCALAPPDATA%\TrayKey, as Windows apps do. An upgrade first deletes the files the earlier install
; listed in TrayKey.files (written by tools/release/build-release.ps1), and nothing else: a folder that holds other files keeps them.
;
; Setup offers one optional part, the song analyser, as a tick box among the others: the chord model's files and the "Open with" entries for
; audio files. The code cannot be split out of the one exe, so an install without it is the same program with those left out, and the app greys
; the menu item that needs them (ModelLocator.HasChordModelFiles). Every box is ticked by default but the update checker's; an update keeps the
; choice an earlier install made.
;
; The other optional part is the update checker, a tick box that is NOT ticked by default: TrayKey.Updates.dll, the only code of the app that
; can reach the network (it asks GitHub for the latest release, and nothing else). The tray looks for the file beside the exe and has no update menu
; item, no setting and no network code without it. The portable ZIP never has it; it is staged apart from the app folder (UpdatesDll) and
; listed in TrayKey.files, so an upgrade removes an earlier install's copy before the ticked boxes put it back. An update keeps the choice.
;
; When the person asks the app to install an update, the app starts this setup with /SILENT and /UPDATEDBYAPP and quits. Only the app passes that
; switch; the wizard and a winget upgrade never do, so for them nothing below changes. With it, InitializeSetup waits up to 30 s for the app's
; mutex to be let go (the app holds it until it has quit, and AppMutex would otherwise answer a silent run with Cancel), a [Run] entry starts the
; new version once it is in, and DeinitializeSetup starts the old copy again if the update did not get that far, so a failed update never leaves
; the person without the app.
;
; Inno Setup never undoes a task: a box left unticked on an update does not remove what an earlier run made. So CurStepChanged takes the
; start-with-Windows entry and the desktop shortcut away itself when their boxes are off, and only when they point at this copy (a portable copy
; elsewhere keeps its own), and the tasks page opens with the boxes showing what is set now, since the app's own switch writes the same entry.
; A silent run that names no tasks does not remove them; on an update it takes their state from the earlier install (PrepareToInstall), since
; both boxes are ticked by default and would otherwise bring back an entry the person had taken away.
;
; On Windows 11 one more box keeps the tray icon by the clock instead of under the ^ arrow, where Windows puts a new icon. Windows has no API for
; it: the choice is Explorer's own IsPromoted value under HKCU\Control Panel\NotifyIconSettings, one entry per program path, made only once the
; icon has shown. So setup sets this copy's entry when it is already there (an update in the same folder) and otherwise leaves a one-line request
; in the settings folder that the app carries out once its icon is up (TrayIconPromoter). Explorer's entries are never created or deleted here.
;
; The wizard is in English or Spanish. The words of its pages are ours, in [Messages] and [CustomMessages]; Inno Setup's own
; translation covers the rest. /LANG=spanish forces one. This file is UTF-8 (Inno Setup 7 reads it so; the Spanish line has an accent).

#ifndef AppVersion
  #error Pass /DAppVersion=<version>
#endif
#ifndef SourceDir
  #error Pass /DSourceDir=<the staged app folder>
#endif
#ifndef OutputDir
  #define OutputDir "."
#endif
#ifndef Manifest
  #error Pass /DManifest=<the file that lists the staged app folder's files>
#endif
#ifndef UpdatesDll
  #error Pass /DUpdatesDll=<the update checker's TrayKey.Updates.dll, staged outside the app folder>
#endif

; Light or dark follows Windows. A build can force one (/DWizardMode=light or dark) so that both can be looked at without changing the
; machine's own setting; a high-contrast theme, and Setup's /NOSTYLE, switch Setup's styling off whatever this says.
#ifndef WizardMode
  #define WizardMode "dynamic"
#endif

#if WizardMode == "dark"
  #define PictureTheme "dark"
#else
  #define PictureTheme "light"
#endif

#define AppName "TrayKey"
#define AppExe "TrayKey.exe"
#define AppUrl "https://github.com/pjyema/TrayKey"
#define AppGuid "0403C814-C8B1-46AE-9B8E-3B4D5387E83F"
#define ManifestName "TrayKey.files"
; The app's single-instance mutex (Program.cs): AppMutex and the wait for an update the app started name the same one.
#define AppMutexName "Local\TrayKey.SingleInstance"

; The file-version resource takes numbers only, so a prerelease such as 1.0.0-beta.13 gives its numeric part there.
#define DashAt Pos("-", AppVersion)
#if DashAt > 0
  #define NumericVersion Copy(AppVersion, 1, DashAt - 1)
#else
  #define NumericVersion AppVersion
#endif

[Setup]
; Never change the AppId: it is how a newer installer finds the old install to upgrade it.
AppId={{{#AppGuid}}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher=TrayKey contributors
AppPublisherURL={#AppUrl}
AppSupportURL={#AppUrl}/issues
AppUpdatesURL={#AppUrl}/releases
AppCopyright=Copyright (c) 2026 TrayKey contributors
VersionInfoVersion={#NumericVersion}
VersionInfoDescription={#AppName} setup
PrivilegesRequired=lowest
DefaultDirName={autopf}\{#AppName}
DisableProgramGroupPage=yes
SetupArchitecture=x64
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19041
WizardStyle=modern {#WizardMode}
; The pictures are drawn by tools/installer/make-wizard-art.ps1, a size for each display scale, and Setup picks the nearest. The dark wizard
; swaps in Inno Setup's own pictures unless it is given its own, so each picture has a dark twin, used when the style is dynamic and Windows is
; dark. A build forced to dark is not dynamic, so there the dark pictures are the main ones.
DisableWelcomePage=no
DisableReadyPage=yes
WizardImageFile=art\large-100-{#PictureTheme}.png,art\large-150-{#PictureTheme}.png,art\large-200-{#PictureTheme}.png,art\large-250-{#PictureTheme}.png
WizardImageFileDynamicDark=art\large-100-dark.png,art\large-150-dark.png,art\large-200-dark.png,art\large-250-dark.png
WizardSmallImageFile=art\small-100.png,art\small-150.png,art\small-200.png,art\small-250.png
WizardSmallImageFileDynamicDark=art\small-100.png,art\small-150.png,art\small-200.png,art\small-250.png
SetupIconFile=..\src\TrayKey.Tray\TrayKey.ico
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName}
OutputDir={#OutputDir}
OutputBaseFilename={#AppName}-{#AppVersion}-setup
Compression=lzma2/ultra64
SolidCompression=yes
; The app holds this mutex while it runs (Program.cs): setup and uninstall ask for it to be closed first.
AppMutex={#AppMutexName}
CloseApplications=yes
RestartApplications=no
; The language follows Windows' display language, and the box that asks is shown only when it has none of the two.
ShowLanguageDialog=auto
LanguageDetectionMethod=uilanguage

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "spanish"; MessagesFile: "compiler:Languages\Spanish.isl"

[Messages]
; The wizard's words are TrayKey's own, in the app's voice: in Spanish tú and sentence case, as the app writes it. Whatever is not here is
; Inno Setup's own translation. [name], %1 and %2 are Inno Setup's placeholders. The title carries the version because the welcome page
; leaves it out of Setup's own title.
english.SetupWindowTitle=Install %1 {#AppVersion}
spanish.SetupWindowTitle=Instalar %1 {#AppVersion}
english.WelcomeLabel1=Install [name]
spanish.WelcomeLabel1=Instalar [name]
english.WelcomeLabel2=[name] shows the musical key and tempo of whatever this PC plays, live, from the notification area.%n%nIt installs for you alone: no administrator rights, no account, and nothing leaves this PC unless you add the update checker.
spanish.WelcomeLabel2=[name] muestra la tonalidad y el tempo de lo que reproduzca este equipo, en vivo, desde el área de notificación.%n%nSe instala solo para ti: sin permisos de administrador, sin cuenta, y nada sale de este equipo salvo que añadas el buscador de actualizaciones.
english.ClickNext=Click Next to continue.
spanish.ClickNext=Haz clic en Siguiente para continuar.
english.WizardSelectDir=Choose a folder
spanish.WizardSelectDir=Elige una carpeta
english.SelectDirDesc=[name] installs for you alone, so it needs no administrator rights.
spanish.SelectDirDesc=[name] se instala solo para ti, así que no necesita permisos de administrador.
english.SelectDirLabel3=Setup will put [name] in this folder:
spanish.SelectDirLabel3=El instalador pondrá [name] en esta carpeta:
english.SelectDirBrowseLabel=Click Next to use it, or Browse to choose another.
spanish.SelectDirBrowseLabel=Haz clic en Siguiente para usarla, o en Examinar para elegir otra.
english.DirExists=The folder:%n%n%1%n%nalready exists. Install there anyway?
spanish.DirExists=La carpeta%n%n%1%n%nya existe. ¿Quieres instalar ahí de todos modos?
english.WizardSelectTasks=Choose what to add
spanish.WizardSelectTasks=Elige qué añadir
english.SelectTasksDesc=You can change these later.
spanish.SelectTasksDesc=Puedes cambiarlo más adelante.
english.SelectTasksLabel2=Start with Windows can also be switched in Settings; the rest by running Setup again.
spanish.SelectTasksLabel2=El inicio con Windows también se cambia en Configuración; lo demás, volviendo a ejecutar el instalador.
english.CreateDesktopIcon=Create a &desktop shortcut
spanish.CreateDesktopIcon=Crear un acceso directo en el &escritorio
english.InstallingLabel=Installing [name] on this PC. This takes a few seconds.
spanish.InstallingLabel=Instalando [name] en este equipo. Tarda unos segundos.
english.FinishedHeadingLabel=[name] is ready
spanish.FinishedHeadingLabel=[name] está listo
english.FinishedLabel=Look for its icon by the clock. Windows 11 may keep a new icon under the ^ arrow: drag it onto the taskbar to keep it in sight.%n%nClick the icon for the panel, right-click for the menu.
spanish.FinishedLabel=Busca su icono junto al reloj. Windows 11 puede dejar un icono nuevo bajo la flecha ^: arrástralo a la barra de tareas para tenerlo a la vista.%n%nHaz clic en el icono para ver el panel y haz clic con el botón derecho para abrir el menú.
english.FinishedLabelNoIcons=Look for its icon by the clock. Windows 11 may keep a new icon under the ^ arrow: drag it onto the taskbar to keep it in sight.%n%nClick the icon for the panel, right-click for the menu.
spanish.FinishedLabelNoIcons=Busca su icono junto al reloj. Windows 11 puede dejar un icono nuevo bajo la flecha ^: arrástralo a la barra de tareas para tenerlo a la vista.%n%nHaz clic en el icono para ver el panel y haz clic con el botón derecho para abrir el menú.
english.ClickFinish=No account, no cloud: nothing leaves this PC unless you added the update checker.
spanish.ClickFinish=Sin cuenta y sin nube: nada sale de este equipo salvo que hayas añadido el buscador de actualizaciones.
english.LaunchProgram=Start %1 now
spanish.LaunchProgram=Iniciar %1 ahora
english.ExitSetupMessage=TrayKey is not installed yet. If you leave now, nothing is installed.%n%nYou can run Setup again any time.%n%nLeave Setup?
spanish.ExitSetupMessage=TrayKey aún no está instalado. Si sales ahora, no se instala nada.%n%nPuedes volver a ejecutar el instalador cuando quieras.%n%n¿Salir del instalador?
english.ConfirmUninstall=Remove %1 from this PC?
spanish.ConfirmUninstall=¿Quitar %1 de este equipo?
english.UninstalledAll=%1 was removed from this PC.
spanish.UninstalledAll=%1 se quitó de este equipo.

[CustomMessages]
english.StartupTask=Start {#AppName} when I sign in to Windows
spanish.StartupTask=Iniciar {#AppName} al iniciar sesión en Windows
english.TaskAnalyser=Song analyser: "Analyse a song…", with experimental chords, and "Open with" for audio files
spanish.TaskAnalyser=Analizador de canciones: «Analizar una canción…», con acordes experimentales, y «Abrir con» para archivos de audio
english.TaskTrayIcon=Show the {#AppName} icon on the taskbar, by the clock (not hidden under ^)
spanish.TaskTrayIcon=Mostrar el icono de {#AppName} en la barra de tareas, junto al reloj (no oculto bajo ^)
english.FinishedTrayIcon=Its icon shows by the clock once {#AppName} starts.%n%nClick the icon for the panel, right-click for the menu.
spanish.FinishedTrayIcon=Su icono aparece junto al reloj en cuanto se inicia {#AppName}.%n%nHaz clic en el icono para ver el panel y haz clic con el botón derecho para abrir el menú.
english.TaskUpdates=Update checker: contacts GitHub to look for newer versions, and installs one when you ask
spanish.TaskUpdates=Buscador de actualizaciones: se conecta a GitHub para buscar versiones nuevas e instala una cuando se lo pides
english.UpdateTitle=Update {#AppName}
spanish.UpdateTitle=Actualizar {#AppName}
english.UpdateBody=This replaces {#AppName} %1 with %2. Your settings, hotkeys and key notation stay as they are.
spanish.UpdateBody=Esto sustituye {#AppName} %1 por %2. Tu configuración, tus atajos y la notación de las tonalidades se mantienen.
english.ReinstallBody={#AppName} %1 is already installed here. Installing it again puts back any missing file; your settings stay.
spanish.ReinstallBody={#AppName} %1 ya está instalado aquí. Instalarlo de nuevo repone cualquier archivo que falte; tu configuración se mantiene.
english.OlderBody=This is {#AppName} %2, older than the %1 installed here. Continue only if you mean to go back.
spanish.OlderBody=Esto es {#AppName} %2, anterior a la %1 instalada aquí. Continúa solo si quieres volver atrás.
english.KeepSettingsTitle=Keep your settings?
spanish.KeepSettingsTitle=¿Conservar tu configuración?
english.KeepSettingsBody={#AppName}'s settings and its small log are in %1. Keep them for a later install, or delete them now?
spanish.KeepSettingsBody=La configuración de {#AppName} y su pequeño registro están en %1. ¿Los conservas para una instalación futura o los borras ahora?
english.KeepSettingsKeep=Keep
spanish.KeepSettingsKeep=Conservar
english.KeepSettingsDelete=Delete
spanish.KeepSettingsDelete=Borrar
english.ShortcutComment=Live musical key and BPM of whatever this PC is playing
spanish.ShortcutComment=Tonalidad musical y BPM en vivo de lo que reproduce este equipo

[Tasks]
; No group heading: five boxes on one page (four before Windows 11, which has no per-icon setting to set). Every box is ticked except the
; update checker, which comes last: it is the one part that contacts anything.
Name: "analyser"; Description: "{cm:TaskAnalyser}"
Name: "startup"; Description: "{cm:StartupTask}"
Name: "trayicon"; Description: "{cm:TaskTrayIcon}"; MinVersion: 10.0.22000
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"
Name: "updates"; Description: "{cm:TaskUpdates}"; Flags: unchecked

[Files]
; The chord model (madmom-chords*: the front end, the network, the CRF's weights and the export's manifest) is the analyser's, so the core leaves it out.
Source: "{#SourceDir}\*"; DestDir: "{app}"; Excludes: "models\madmom-chords*"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "{#SourceDir}\models\madmom-chords*"; DestDir: "{app}\models"; Flags: ignoreversion skipifsourcedoesntexist; Tasks: analyser
; The update checker: an optional DLL the tray loads by path if it is there. Staged outside the app folder, so the portable ZIP never holds it.
Source: "{#UpdatesDll}"; DestDir: "{app}"; Flags: ignoreversion; Tasks: updates
; The list of what this install puts in the folder, so that the next one can remove exactly that and nothing else (see CurStepChanged).
Source: "{#Manifest}"; DestDir: "{app}"; DestName: "{#ManifestName}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"; Comment: "{cm:ShortcutComment}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Registry]
; The same entry the app's "Start with Windows" writes (StartupRules.CommandFor), so the app sees it as its own and
; Task Manager's Startup tab can switch it off.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "{#AppName}"; ValueData: """{app}\{#AppExe}"""; Tasks: startup
; Asking for it here clears a switch-off made in Task Manager, as turning it on in the app does.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run"; ValueType: none; ValueName: "{#AppName}"; Flags: deletevalue dontcreatekey; Tasks: startup

; "Open with" (part of the song analyser component): Explorer lists the app for a song file. Nothing here makes it the default for any type. The uninstall flags are chosen with care:
; only the app's own keys are deleted, and from an extension only the one value that is ours (its key belongs to Windows and to other programs).
Root: HKCU; Subkey: "Software\Classes\TrayKey.AudioFile"; ValueType: string; ValueName: ""; ValueData: "{#AppName} audio file"; Flags: uninsdeletekey; Tasks: analyser
Root: HKCU; Subkey: "Software\Classes\TrayKey.AudioFile"; ValueType: string; ValueName: "FriendlyTypeName"; ValueData: "{#AppName} audio file"; Tasks: analyser
Root: HKCU; Subkey: "Software\Classes\TrayKey.AudioFile\DefaultIcon"; ValueType: string; ValueName: ""; ValueData: """{app}\{#AppExe}"",0"; Tasks: analyser
Root: HKCU; Subkey: "Software\Classes\TrayKey.AudioFile\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\{#AppExe}"" ""%1"""; Tasks: analyser
Root: HKCU; Subkey: "Software\Classes\Applications\TrayKey.exe"; ValueType: string; ValueName: "FriendlyAppName"; ValueData: "{#AppName}"; Flags: uninsdeletekey; Tasks: analyser
Root: HKCU; Subkey: "Software\Classes\Applications\TrayKey.exe\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\{#AppExe}"" ""%1"""; Tasks: analyser
Root: HKCU; Subkey: "Software\Classes\Applications\TrayKey.exe\SupportedTypes"; ValueType: string; ValueName: ".wav"; ValueData: ""; Tasks: analyser
Root: HKCU; Subkey: "Software\Classes\Applications\TrayKey.exe\SupportedTypes"; ValueType: string; ValueName: ".mp3"; ValueData: ""; Tasks: analyser
Root: HKCU; Subkey: "Software\Classes\Applications\TrayKey.exe\SupportedTypes"; ValueType: string; ValueName: ".m4a"; ValueData: ""; Tasks: analyser
Root: HKCU; Subkey: "Software\Classes\Applications\TrayKey.exe\SupportedTypes"; ValueType: string; ValueName: ".aac"; ValueData: ""; Tasks: analyser
Root: HKCU; Subkey: "Software\Classes\Applications\TrayKey.exe\SupportedTypes"; ValueType: string; ValueName: ".mp4"; ValueData: ""; Tasks: analyser
Root: HKCU; Subkey: "Software\Classes\Applications\TrayKey.exe\SupportedTypes"; ValueType: string; ValueName: ".flac"; ValueData: ""; Tasks: analyser
Root: HKCU; Subkey: "Software\Classes\Applications\TrayKey.exe\SupportedTypes"; ValueType: string; ValueName: ".wma"; ValueData: ""; Tasks: analyser
Root: HKCU; Subkey: "Software\Classes\Applications\TrayKey.exe\SupportedTypes"; ValueType: string; ValueName: ".aiff"; ValueData: ""; Tasks: analyser
Root: HKCU; Subkey: "Software\Classes\Applications\TrayKey.exe\SupportedTypes"; ValueType: string; ValueName: ".aif"; ValueData: ""; Tasks: analyser
Root: HKCU; Subkey: "Software\Classes\Applications\TrayKey.exe\SupportedTypes"; ValueType: string; ValueName: ".ogg"; ValueData: ""; Tasks: analyser
Root: HKCU; Subkey: "Software\Classes\Applications\TrayKey.exe\SupportedTypes"; ValueType: string; ValueName: ".opus"; ValueData: ""; Tasks: analyser
Root: HKCU; Subkey: "Software\Classes\.wav\OpenWithProgids"; ValueType: string; ValueName: "TrayKey.AudioFile"; ValueData: ""; Flags: uninsdeletevalue; Tasks: analyser
Root: HKCU; Subkey: "Software\Classes\.mp3\OpenWithProgids"; ValueType: string; ValueName: "TrayKey.AudioFile"; ValueData: ""; Flags: uninsdeletevalue; Tasks: analyser
Root: HKCU; Subkey: "Software\Classes\.m4a\OpenWithProgids"; ValueType: string; ValueName: "TrayKey.AudioFile"; ValueData: ""; Flags: uninsdeletevalue; Tasks: analyser
Root: HKCU; Subkey: "Software\Classes\.aac\OpenWithProgids"; ValueType: string; ValueName: "TrayKey.AudioFile"; ValueData: ""; Flags: uninsdeletevalue; Tasks: analyser
Root: HKCU; Subkey: "Software\Classes\.mp4\OpenWithProgids"; ValueType: string; ValueName: "TrayKey.AudioFile"; ValueData: ""; Flags: uninsdeletevalue; Tasks: analyser
Root: HKCU; Subkey: "Software\Classes\.flac\OpenWithProgids"; ValueType: string; ValueName: "TrayKey.AudioFile"; ValueData: ""; Flags: uninsdeletevalue; Tasks: analyser
Root: HKCU; Subkey: "Software\Classes\.wma\OpenWithProgids"; ValueType: string; ValueName: "TrayKey.AudioFile"; ValueData: ""; Flags: uninsdeletevalue; Tasks: analyser
Root: HKCU; Subkey: "Software\Classes\.aiff\OpenWithProgids"; ValueType: string; ValueName: "TrayKey.AudioFile"; ValueData: ""; Flags: uninsdeletevalue; Tasks: analyser
Root: HKCU; Subkey: "Software\Classes\.aif\OpenWithProgids"; ValueType: string; ValueName: "TrayKey.AudioFile"; ValueData: ""; Flags: uninsdeletevalue; Tasks: analyser
Root: HKCU; Subkey: "Software\Classes\.ogg\OpenWithProgids"; ValueType: string; ValueName: "TrayKey.AudioFile"; ValueData: ""; Flags: uninsdeletevalue; Tasks: analyser
Root: HKCU; Subkey: "Software\Classes\.opus\OpenWithProgids"; ValueType: string; ValueName: "TrayKey.AudioFile"; ValueData: ""; Flags: uninsdeletevalue; Tasks: analyser

[Run]
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent
; An update the app started is silent and the app has quit for it, so the new version is started here; no other run starts it unasked.
Filename: "{app}\{#AppExe}"; Flags: nowait; Check: UpdatedByApp

[Code]
const
  RunKey = 'Software\Microsoft\Windows\CurrentVersion\Run';
  ApprovedKey = 'Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run';
  UninstallKey = 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{{#AppGuid}}_is1';
  IconKey = 'Control Panel\NotifyIconSettings';
  IconRequest = '{localappdata}\{#AppName}\show-tray-icon.request';
  // The app's own wait for its mutex after a crash (Program.RestartWait): a process that has quit has let go well within it.
  UpdateWaitMs = 30000;
  UpdateWaitStepMs = 250;

var
  TasksPageShown: Boolean;
  InstallIsUpgrade: Boolean;
  ReachedPostInstall: Boolean;

// The start-with-Windows entry starts this copy (the app's own switch and Setup write the same value): a portable copy elsewhere keeps its own.
function RunEntryIsOurs: Boolean;
var
  Command: String;
begin
  Result := RegQueryStringValue(HKCU, RunKey, '{#AppName}', Command)
    and (Pos(Lowercase(ExpandConstant('{app}\{#AppExe}')), Lowercase(Command)) > 0);
end;

// Task Manager's Startup tab switches an entry off with the first byte of its StartupApproved value odd (StartupRules.IsDisabledByUser).
function RunEntryIsSwitchedOff: Boolean;
var
  Approval: AnsiString;
begin
  Result := RegQueryBinaryValue(HKCU, ApprovedKey, '{#AppName}', Approval) and (Length(Approval) > 0) and ((Ord(Approval[1]) mod 2) = 1);
end;

// The desktop shortcut is a link to this copy's program: another copy's link, or a file of the person's, is not ours to touch.
function DesktopLinkIsOurs: Boolean;
var
  Link: String;
  Shell, Shortcut: Variant;
begin
  Result := False;
  Link := ExpandConstant('{autodesktop}\{#AppName}.lnk');
  if not FileExists(Link) then
    Exit;
  try
    Shell := CreateOleObject('WScript.Shell');
    Shortcut := Shell.CreateShortcut(Link);
    Result := CompareText(Shortcut.TargetPath, ExpandConstant('{app}\{#AppExe}')) = 0;
  except
    Result := False;
  end;
end;

// Windows 11 keeps a show-or-hide choice per tray icon (NotifyIconSettings); Windows 10 keeps them another way, and the box is not offered there.
function IsWindows11: Boolean;
var
  Version: TWindowsVersion;
begin
  GetWindowsVersionEx(Version);
  Result := (Version.Major > 10) or ((Version.Major = 10) and (Version.Build >= 22000));
end;

// Explorer's entries for this copy's tray icon: one per icon it has shown, found by the program's path (a per-user install is stored as the path
// itself), never by the entry's name, which is Explorer's own hash. Empty until the icon has shown once.
function OurIconEntries: TArrayOfString;
var
  Names: TArrayOfString;
  I, Count: Integer;
  Path: String;
begin
  Count := 0;
  SetArrayLength(Result, 0);
  if not RegGetSubkeyNames(HKCU, IconKey, Names) then
    Exit;
  for I := 0 to GetArrayLength(Names) - 1 do
    if RegQueryStringValue(HKCU, IconKey + '\' + Names[I], 'ExecutablePath', Path)
      and (CompareText(Path, ExpandConstant('{app}\{#AppExe}')) = 0) then
    begin
      SetArrayLength(Result, Count + 1);
      Result[Count] := IconKey + '\' + Names[I];
      Count := Count + 1;
    end;
end;

// Whether this copy's icon is set to show by the clock.
function OurIconIsShown: Boolean;
var
  Entries: TArrayOfString;
  I: Integer;
  Promoted: Cardinal;
begin
  Result := False;
  Entries := OurIconEntries;
  for I := 0 to GetArrayLength(Entries) - 1 do
    if RegQueryDWordValue(HKCU, Entries[I], 'IsPromoted', Promoted) and (Promoted = 1) then
      Result := True;
end;

// Shows this copy's icon by the clock, or puts it back under the ^ if it was shown. Only IsPromoted, on this copy's own entries, is written.
procedure SetOurIconShown(Shown: Boolean);
var
  Entries: TArrayOfString;
  I: Integer;
  Promoted: Cardinal;
begin
  Entries := OurIconEntries;
  for I := 0 to GetArrayLength(Entries) - 1 do
    if Shown then
      RegWriteDWordValue(HKCU, Entries[I], 'IsPromoted', 1)
    else if RegQueryDWordValue(HKCU, Entries[I], 'IsPromoted', Promoted) and (Promoted = 1) then
      RegWriteDWordValue(HKCU, Entries[I], 'IsPromoted', 0);
end;

// The box ticked: this copy's entry is set now if Explorer has one (an update in the same folder), and the request names this copy's exe so the
// app sets it at its next start if not (a first install, a new folder). A portable copy elsewhere leaves the request alone.
procedure AskForTheIconByTheClock;
var
  Request: TArrayOfString;
begin
  SetOurIconShown(True);
  ForceDirectories(ExtractFileDir(ExpandConstant(IconRequest)));
  Request := [ExpandConstant('{app}\{#AppExe}')];
  SaveStringsToUTF8File(ExpandConstant(IconRequest), Request, False);
end;

// True when /TASKS= or /MERGETASKS= is on the command line, even empty ({param:} cannot tell an empty one from none): then the tasks are
// whatever the caller said, and the boxes are not set from what is installed.
function CommandLineNamesTasks: Boolean;
var
  I: Integer;
  Argument: String;
begin
  Result := False;
  for I := 1 to ParamCount do
  begin
    Argument := Uppercase(ParamStr(I));
    if (Pos('/TASKS=', Argument) = 1) or (Pos('/MERGETASKS=', Argument) = 1) then
      Result := True;
  end;
end;

// True only when the app started this setup to install an update (it passes /UPDATEDBYAPP and then quits). Inno Setup accepts a switch it
// does not know, so the wizard, a person's silent run and winget, which never pass it, keep every behaviour they had.
function UpdatedByApp: Boolean;
var
  I: Integer;
begin
  Result := False;
  for I := 1 to ParamCount do
    if CompareText(ParamStr(I), '/UPDATEDBYAPP') = 0 then
      Result := True;
end;

// Where an earlier install of this AppId recorded its folder: the uninstall entry Inno Setup writes.
function PreviousAppPath(var Path: String): Boolean;
begin
  Result := RegQueryStringValue(HKCU, UninstallKey, 'Inno Setup: App Path', Path);
end;

// The version an earlier install of this AppId recorded (Inno Setup writes AppVersion as DisplayVersion).
function PreviousVersion(var Version: String): Boolean;
begin
  Result := RegQueryStringValue(HKCU, UninstallKey, 'DisplayVersion', Version);
end;

// The first part of a dotted string, which is taken off it.
function TakePart(var Text: String): String;
var
  Dot: Integer;
begin
  Dot := Pos('.', Text);
  if Dot = 0 then
  begin
    Result := Text;
    Text := '';
  end
  else
  begin
    Result := Copy(Text, 1, Dot - 1);
    Text := Copy(Text, Dot + 1, Length(Text));
  end;
end;

// One part against another: numbers by value, and a number before a word (semantic versioning's rule for a prerelease's parts).
function ComparePart(const A, B: String): Integer;
var
  NumberA, NumberB: Integer;
begin
  NumberA := StrToIntDef(A, -1);
  NumberB := StrToIntDef(B, -1);
  if (NumberA >= 0) and (NumberB >= 0) then
    Result := NumberA - NumberB
  else if NumberA >= 0 then
    Result := -1
  else if NumberB >= 0 then
    Result := 1
  else
    Result := CompareStr(A, B);
end;

// Two dotted strings part by part; a part one of them lacks counts as Missing (0 for 1.0 against 1.0.0, empty, so lowest, for a prerelease).
function CompareDotted(A, B, Missing: String): Integer;
var
  PartA, PartB: String;
begin
  Result := 0;
  while (Result = 0) and ((A <> '') or (B <> '')) do
  begin
    PartA := TakePart(A);
    PartB := TakePart(B);
    if PartA = '' then PartA := Missing;
    if PartB = '' then PartB := Missing;
    if (Missing = '') and (PartA <> PartB) and ((PartA = '') or (PartB = '')) then
      Result := Length(PartA) - Length(PartB)
    else
      Result := ComparePart(PartA, PartB);
  end;
end;

// Negative when A is the older version, 0 when they are the same, positive when A is newer; 1.0.0-beta.9 is older than 1.0.0-beta.13, which is
// older than 1.0.0.
function CompareVersions(A, B: String): Integer;
var
  DashA, DashB: Integer;
  NumbersA, NumbersB, PrereleaseA, PrereleaseB: String;
begin
  DashA := Pos('-', A);
  DashB := Pos('-', B);
  NumbersA := A;
  NumbersB := B;
  PrereleaseA := '';
  PrereleaseB := '';
  if DashA > 0 then
  begin
    NumbersA := Copy(A, 1, DashA - 1);
    PrereleaseA := Copy(A, DashA + 1, Length(A));
  end;
  if DashB > 0 then
  begin
    NumbersB := Copy(B, 1, DashB - 1);
    PrereleaseB := Copy(B, DashB + 1, Length(B));
  end;
  Result := CompareDotted(NumbersA, NumbersB, '0');
  if Result <> 0 then
    Exit;
  if (PrereleaseA = '') and (PrereleaseB = '') then
    Result := 0
  else if PrereleaseA = '' then
    Result := 1
  else if PrereleaseB = '' then
    Result := -1
  else
    Result := CompareDotted(PrereleaseA, PrereleaseB, '');
end;

// An install made when the analyser was a component, without it: that choice carries over to the task that replaced the component. (An install
// made since then records the task, which Setup restores by itself.)
function PreviousInstallLeftOutTheAnalyser: Boolean;
var
  Chosen: String;
begin
  Result := RegQueryStringValue(HKCU, UninstallKey, 'Inno Setup: Selected Components', Chosen) and (Pos('analyser', Chosen) = 0);
end;

// An earlier install that ticked the update checker records it among its tasks. A silent update that names no tasks keeps it: no page shows the
// box, and an update that quietly dropped the checker (or added it) would be a choice nobody made.
function PreviousInstallHadTheUpdateChecker: Boolean;
var
  Chosen: String;
begin
  Result := RegQueryStringValue(HKCU, UninstallKey, 'Inno Setup: Selected Tasks', Chosen) and (Pos('updates', Chosen) > 0);
end;

// True only when an earlier install of this app is in the folder being installed to. A folder that merely exists, whoever's it is, is not an upgrade.
function IsUpgrade: Boolean;
var
  Previous: String;
begin
  Result := PreviousAppPath(Previous) and (CompareText(RemoveBackslash(Previous), RemoveBackslash(ExpandConstant('{app}'))) = 0);
end;

// A line of the list is a path below the folder, never one that leaves it.
function IsBelowTheFolder(const Relative: String): Boolean;
begin
  Result := (Relative <> '') and (Pos('..', Relative) = 0) and (Pos(':', Relative) = 0) and (Relative[1] <> '\') and (Relative[1] <> '/');
end;

// An upgrade replaces the app whole, so no file an older version shipped is left behind: the files the earlier install listed are deleted,
// then the folders they were in if nothing else is in them. Nothing that install did not put there is touched, so a folder that holds
// other files, a shared one say, keeps them. An install from before the list existed deletes nothing; the files that share a name are replaced.
procedure RemoveListedFiles(const ManifestFile: String);
var
  Folder, Relative: String;
  Lines: TArrayOfString;
  I: Integer;
begin
  Folder := AddBackslash(ExpandConstant('{app}'));
  if not LoadStringsFromFile(Folder + ManifestFile, Lines) then
    Exit;
  for I := 0 to GetArrayLength(Lines) - 1 do
  begin
    Relative := Trim(Lines[I]);
    if IsBelowTheFolder(Relative) then
      DeleteFile(Folder + Relative);
  end;
  for I := 0 to GetArrayLength(Lines) - 1 do
  begin
    Relative := Trim(Lines[I]);
    if IsBelowTheFolder(Relative) then
    begin
      Relative := ExtractFileDir(Folder + Relative);
      while Length(Relative) > Length(RemoveBackslash(Folder)) do
      begin
        RemoveDir(Relative);
        Relative := ExtractFileDir(Relative);
      end;
    end;
  end;
end;

// An upgrade replaces the app whole: the files the earlier install listed, and the list itself, go.
procedure RemovePreviousFiles;
begin
  RemoveListedFiles('{#ManifestName}');
end;

// The "Open with" entries, removed as the uninstaller removes them (the same keys and values, nothing else), for an install that does not
// have the song analyser. Inno Setup removes nothing when a later run leaves a component unticked, so an earlier full install's entries
// would still offer the app for a song it can no longer open. Deleting what is not there does nothing.
procedure RemoveOpenWithEntries;
var
  Extensions: TArrayOfString;
  I: Integer;
begin
  RegDeleteKeyIncludingSubkeys(HKCU, 'Software\Classes\TrayKey.AudioFile');
  RegDeleteKeyIncludingSubkeys(HKCU, 'Software\Classes\Applications\TrayKey.exe');
  Extensions := ['.wav', '.mp3', '.m4a', '.aac', '.mp4', '.flac', '.wma', '.aiff', '.aif', '.ogg', '.opus'];
  for I := 0 to GetArrayLength(Extensions) - 1 do
    RegDeleteValue(HKCU, 'Software\Classes\' + Extensions[I] + '\OpenWithProgids', 'TrayKey.AudioFile');
end;

// A silent update that names no tasks takes the earlier install's choice about the analyser too, since no page shows it. This runs before the
// tasks are read for the files, which a step event does not.
function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  if WizardSilent and not CommandLineNamesTasks and PreviousInstallLeftOutTheAnalyser then
    WizardSelectTasks('!analyser');
  if WizardSilent and not CommandLineNamesTasks and PreviousInstallHadTheUpdateChecker then
    WizardSelectTasks('updates');
  // These two boxes are ticked by default, so a silent update would re-create an entry the person has since removed (or switched off in Task
  // Manager). A first silent install keeps the defaults.
  if WizardSilent and not CommandLineNamesTasks and IsUpgrade then
  begin
    if RunEntryIsOurs and not RunEntryIsSwitchedOff then
      WizardSelectTasks('startup')
    else
      WizardSelectTasks('!startup');
    if DesktopLinkIsOurs then
      WizardSelectTasks('desktopicon')
    else
      WizardSelectTasks('!desktopicon');
  end;
  Result := '';
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssPostInstall then
    ReachedPostInstall := True;
  if CurStep = ssInstall then
  begin
    // Read here: once the files are in, the uninstall entry names this folder and every install looks like an update.
    InstallIsUpgrade := IsUpgrade;
    if InstallIsUpgrade then
      RemovePreviousFiles;
    if not WizardIsTaskSelected('analyser') then
      RemoveOpenWithEntries;
  end;
  // After [Registry] and [Icons] have run, so a ticked box has made its entry and an unticked one is undone only here.
  if (CurStep = ssPostInstall) and (not WizardSilent or CommandLineNamesTasks) then
  begin
    if not WizardIsTaskSelected('startup') and RunEntryIsOurs then
    begin
      RegDeleteValue(HKCU, RunKey, '{#AppName}');
      RegDeleteValue(HKCU, ApprovedKey, '{#AppName}');
    end;
    if not WizardIsTaskSelected('desktopicon') and DesktopLinkIsOurs then
      DeleteFile(ExpandConstant('{autodesktop}\{#AppName}.lnk'));
    if IsWindows11 and not WizardIsTaskSelected('trayicon') then
    begin
      DeleteFile(ExpandConstant(IconRequest));
      SetOurIconShown(False);
    end;
  end;
  // A ticked box is carried out on a first install even when silent (its default is the person's choice then), but a silent update that names
  // no tasks keeps whatever the person has since chosen in Windows' own settings.
  if (CurStep = ssPostInstall) and IsWindows11 and WizardIsTaskSelected('trayicon')
    and (not WizardSilent or CommandLineNamesTasks or not InstallIsUpgrade) then
    AskForTheIconByTheClock;
end;

// The tasks page shows what is set now, once, before the person sees it (they may then change it and come back to it). A person's own choice
// on the command line, and a silent run, are left as they are.
procedure CurPageChanged(CurPageID: Integer);
var
  Previous: String;
  Order: Integer;
begin
  // An update says so, and which version it replaces; installing the same one again, or an older one, says that instead.
  if (CurPageID = wpWelcome) and PreviousVersion(Previous) then
  begin
    Order := CompareVersions('{#AppVersion}', Previous);
    if Order > 0 then
    begin
      WizardForm.WelcomeLabel1.Caption := CustomMessage('UpdateTitle');
      WizardForm.WelcomeLabel2.Caption := FmtMessage(CustomMessage('UpdateBody'), [Previous, '{#AppVersion}']);
    end
    else if Order = 0 then
      WizardForm.WelcomeLabel2.Caption := FmtMessage(CustomMessage('ReinstallBody'), [Previous, '{#AppVersion}'])
    else
      WizardForm.WelcomeLabel2.Caption := FmtMessage(CustomMessage('OlderBody'), [Previous, '{#AppVersion}']);
  end;
  // With no Ready page this is the last one before the files are copied, so its button says so.
  if CurPageID = wpSelectTasks then
    WizardForm.NextButton.Caption := SetupMessage(msgButtonInstall);
  if (CurPageID = wpSelectTasks) and not TasksPageShown then
  begin
    TasksPageShown := True;
    if not WizardSilent and not CommandLineNamesTasks then
    begin
      if PreviousInstallLeftOutTheAnalyser then
        WizardSelectTasks('!analyser');
      // Only an update shows what is set now; a first install keeps the ticked defaults. A switch-off in Task Manager keeps the box
      // unticked: ticking it would clear that switch.
      if IsUpgrade then
      begin
        if RunEntryIsOurs and not RunEntryIsSwitchedOff then
          WizardSelectTasks('startup')
        else
          WizardSelectTasks('!startup');
        if DesktopLinkIsOurs then
          WizardSelectTasks('desktopicon')
        else
          WizardSelectTasks('!desktopicon');
      end;
      // An icon Windows already knows shows its real place; one it has never shown keeps the box's default.
      if IsWindows11 and (GetArrayLength(OurIconEntries) > 0) then
      begin
        if OurIconIsShown then
          WizardSelectTasks('trayicon')
        else
          WizardSelectTasks('!trayicon');
      end;
    end;
  end;
  if (CurPageID = wpFinished) and IsWindows11 and WizardIsTaskSelected('trayicon') then
    WizardForm.FinishedLabel.Caption := CustomMessage('FinishedTrayIcon');
end;

// Runs before the AppMutex check, which in a silent run answers its own "is running" box with Cancel at once. The app that started this update
// is still closing, so it is given time to let go of its mutex; if it has not, Setup ends here (exit code 1) with nothing changed and the old
// copy still running.
function InitializeSetup: Boolean;
var
  Waited: Integer;
begin
  Result := True;
  if not UpdatedByApp then
    Exit;
  Waited := 0;
  while CheckForMutexes('{#AppMutexName}') and (Waited < UpdateWaitMs) do
  begin
    Sleep(UpdateWaitStepMs);
    Waited := Waited + UpdateWaitStepMs;
  end;
  Result := not CheckForMutexes('{#AppMutexName}');
  if not Result then
    Log('The app still holds its mutex after waiting: the update is not installed.');
end;

// Called however Setup ends, also after InitializeSetup said no. An update the app started that did not finish would
// leave the person with no app running, so the copy that was there is started again; it reads the version it is and says the update did not
// install. A copy that still holds the mutex is running already, and an exe the failed update removed cannot be started.
procedure DeinitializeSetup;
var
  Previous, OldExe: String;
  ResultCode: Integer;
begin
  if not UpdatedByApp or ReachedPostInstall then
    Exit;
  if CheckForMutexes('{#AppMutexName}') or not PreviousAppPath(Previous) then
    Exit;
  OldExe := AddBackslash(Previous) + '{#AppExe}';
  if not FileExists(OldExe) then
    Exit;
  Log('The update did not install: starting the copy that was there.');
  ExecAsOriginalUser(OldExe, '', Previous, SW_SHOWNORMAL, ewNoWait, ResultCode);
end;

// The start-with-Windows entry goes with this copy, whoever set it (this installer or the app), but only if it
// starts this copy: a portable copy elsewhere keeps its own.
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Settings: String;
  Buttons: TArrayOfString;
begin
  if (CurUninstallStep = usUninstall) and RunEntryIsOurs then
  begin
    RegDeleteValue(HKCU, RunKey, '{#AppName}');
    RegDeleteValue(HKCU, ApprovedKey, '{#AppName}');
  end;
  // A request the app never carried out goes with it. Explorer's entry for the icon is Windows', and stays, as it does for every program.
  if CurUninstallStep = usUninstall then
    DeleteFile(ExpandConstant(IconRequest));
  // The settings and the log are the person's, so they are kept unless asked otherwise, and a silent uninstall never asks and never deletes.
  // An update does not run the uninstaller, so it never gets here.
  if (CurUninstallStep = usPostUninstall) and not UninstallSilent then
  begin
    Settings := ExpandConstant('{localappdata}\{#AppName}');
    if DirExists(Settings) then
    begin
      Buttons := [CustomMessage('KeepSettingsKeep'), CustomMessage('KeepSettingsDelete')];
      // Keep is the first button, so the default; Delete answers No.
      if TaskDialogMsgBox(CustomMessage('KeepSettingsTitle'), FmtMessage(CustomMessage('KeepSettingsBody'), [Settings]),
        mbConfirmation, MB_YESNO, Buttons, 0) = IDNO then
      begin
        // Only this one folder, and only if it is what it is meant to be.
        if CompareText(ExtractFileName(RemoveBackslash(Settings)), '{#AppName}') = 0 then
          DelTree(Settings, True, True, True);
      end;
    end;
  end;
end;
