#ifndef Stage
  #error Run scripts/package-windows.py --installer
#endif
#ifndef BuildVersion
  #error Missing build version
#endif

[Setup]
AppId={{902EB963-35CA-4B38-A27C-F17149C91EB0}
AppName=Interaction Platform
AppVersion={#BuildVersion}
VersionInfoVersion={#BuildVersion}.0
VersionInfoTextVersion={#BuildVersion}.0
VersionInfoProductVersion={#BuildVersion}.0
VersionInfoProductTextVersion={#BuildVersion}
DefaultDirName={localappdata}\Programs\Interaction Platform
DefaultGroupName=Interaction Platform
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19041
DisableProgramGroupPage=yes
DisableDirPage=auto
UsePreviousTasks=no
UninstallDisplayIcon={app}\Interaction.Desktop.exe
SetupIconFile=..\..\desktop\Interaction.Desktop\Assets\app.ico
OutputDir={#Output}
OutputBaseFilename={#BaseName}-setup
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
RestartApplications=no
AllowCancelDuringInstall=yes

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "polish"; MessagesFile: "compiler:Languages\Polish.isl"

[CustomMessages]
english.StartupGroup=When I sign in to Windows
polish.StartupGroup=Po zalogowaniu do systemu Windows
english.Startup=Start Interaction Platform in the system tray (recommended)
polish.Startup=Uruchom Interaction Platform w zasobniku systemowym (zalecane)

[Tasks]
Name: "startup"; Description: "{cm:Startup}"; GroupDescription: "{cm:StartupGroup}"; Check: OfferStartup

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "InteractionPlatform"; ValueData: """{app}\Interaction.Desktop.exe"" --startup"; Check: EnableStartup

[Files]
Source: "{#Stage}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\Interaction Platform"; Filename: "{app}\Interaction.Desktop.exe"; WorkingDir: "{app}"
Name: "{group}\{cm:UninstallProgram,Interaction Platform}"; Filename: "{uninstallexe}"

[UninstallDelete]
Type: files; Name: "{localappdata}\InteractionPlatform\preferences.json"
Type: files; Name: "{localappdata}\InteractionPlatform\preferences.json.new"
Type: dirifempty; Name: "{localappdata}\InteractionPlatform"

[Code]
const
  RunKey = 'Software\Microsoft\Windows\CurrentVersion\Run';
  UninstallKey = 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{902EB963-35CA-4B38-A27C-F17149C91EB0}_is1';
var
  Upgrading: Boolean;
  OldDirectory: String;

function InitializeSetup(): Boolean;
begin
  Upgrading := RegKeyExists(HKCU, UninstallKey);
  if Upgrading then
    RegQueryStringValue(HKCU, UninstallKey, 'Inno Setup: App Path', OldDirectory);
  Result := True;
end;

function OwnStartup(const Command, Directory: String): Boolean;
var
  Target: String;
begin
  Target := '"' + AddBackslash(Directory) + 'Interaction.Desktop.exe"';
  Result := (Directory <> '') and ((CompareText(Command, Target + ' --startup') = 0) or
    (CompareText(Command, Target) = 0));
end;

function OfferStartup(): Boolean;
begin
  Result := not Upgrading and not RegValueExists(HKCU, RunKey, 'InteractionPlatform');
end;

function EnableStartup(): Boolean;
var
  Existing: String;
begin
  { Read the current Windows setting on upgrade. An unchecked or removed entry stays off. }
  if Upgrading then
    Result := RegQueryStringValue(HKCU, RunKey, 'InteractionPlatform', Existing) and
      (OwnStartup(Existing, OldDirectory) or OwnStartup(Existing, ExpandConstant('{app}')))
  else
    Result := OfferStartup() and WizardIsTaskSelected('startup');
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Startup: String;
begin
  if CurUninstallStep = usPostUninstall then begin
    if RegQueryStringValue(HKCU, RunKey, 'InteractionPlatform', Startup) then
      if OwnStartup(Startup, ExpandConstant('{app}')) then
        RegDeleteValue(HKCU, RunKey, 'InteractionPlatform');
  end;
end;
