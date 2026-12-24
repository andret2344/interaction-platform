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
DefaultDirName={localappdata}\Programs\Interaction Platform
DefaultGroupName=Interaction Platform
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19041
DisableProgramGroupPage=yes
DisableDirPage=auto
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
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Startup: String;
  Key: String;
begin
  if CurUninstallStep = usPostUninstall then begin
    Key := 'Software\Microsoft\Windows\CurrentVersion\Run';
    if RegQueryStringValue(HKCU, Key, 'InteractionPlatform', Startup) then
      if CompareText(Startup, '"' + ExpandConstant('{app}\Interaction.Desktop.exe') + '"') = 0 then
        RegDeleteValue(HKCU, Key, 'InteractionPlatform');
  end;
end;
