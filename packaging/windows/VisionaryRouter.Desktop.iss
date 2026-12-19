#ifndef SourceDir
#define SourceDir "..\..\artifacts\desktop"
#endif
#ifndef OutputDir
#define OutputDir "..\..\artifacts"
#endif
#ifndef AppVersion
#define AppVersion "1.2.0"
#endif
[Setup]
AppId={{48BD5D52-8B29-4735-8BB1-D7F1243AE63F}
AppName=RouteDeck
AppVersion={#AppVersion}
AppPublisher=ND Tech
DefaultDirName={localappdata}\Programs\RouteDeck
DefaultGroupName=RouteDeck
; The app was called Visionary Router up to 1.2.0-beta.5. An update stays in its old folder, but takes the new name.
UsePreviousGroup=no
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir={#OutputDir}
OutputBaseFilename=VisionaryRouter-Setup-win-x64-unsigned
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
SetupIconFile=..\..\src\VisionaryRouter.Desktop\app.ico
UninstallDisplayIcon={app}\VisionaryRouter.Desktop.exe
; The second name is the one 1.2.0-beta.3 and earlier created by mistake; it lets an update notice them running.
AppMutex=Local\VisionaryRouterDesktop,LocalVisionaryRouterDesktop
CloseApplications=yes
RestartApplications=no
UsePreviousAppDir=yes
SetupLogging=yes
[Tasks]
Name: "desktopicon"; Description: "Create a Desktop shortcut"; Flags: checkedonce
[InstallDelete]
Type: files; Name: "{userprograms}\Visionary Router\Visionary Router.lnk"
Type: dirifempty; Name: "{userprograms}\Visionary Router"
Type: files; Name: "{userdesktop}\Visionary Router.lnk"
[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
[Icons]
Name: "{group}\RouteDeck"; Filename: "{app}\VisionaryRouter.Desktop.exe"; WorkingDir: "{app}"
Name: "{autodesktop}\RouteDeck"; Filename: "{app}\VisionaryRouter.Desktop.exe"; WorkingDir: "{app}"; Tasks: desktopicon
; An update leaves the desktop task alone, so a shortcut with the old name is replaced here.
Name: "{autodesktop}\RouteDeck"; Filename: "{app}\VisionaryRouter.Desktop.exe"; WorkingDir: "{app}"; Check: HadOldDesktopIcon
[Run]
Filename: "{app}\VisionaryRouter.Desktop.exe"; Description: "Launch RouteDeck"; Flags: nowait postinstall skipifsilent
; User data is outside the application folder and intentionally preserved on uninstall.

[Code]
var
  OldDesktopIcon: Boolean;

function InitializeSetup(): Boolean;
begin
  { Asked now, because InstallDelete removes it before the icons are made. }
  OldDesktopIcon := FileExists(ExpandConstant('{userdesktop}\Visionary Router.lnk'));
  Result := True;
end;

function HadOldDesktopIcon(): Boolean;
begin
  Result := OldDesktopIcon;
end;
