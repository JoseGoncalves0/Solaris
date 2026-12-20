#define AppVersion GetEnv("SOLARIS_BUILD_VERSION")
#define SourceDir GetEnv("SOLARIS_BUILD_SOURCE")
#define OutputDir GetEnv("SOLARIS_BUILD_OUTPUT")

[Setup]
AppId=SOLARIS.Desktop
AppName=SOLARIS
AppVersion={#AppVersion}
AppPublisher=SOLARIS
DefaultDirName={autopf}\SOLARIS
DefaultGroupName=SOLARIS
UninstallDisplayIcon={app}\Solaris.exe
OutputDir={#OutputDir}
OutputBaseFilename=SOLARIS-{#AppVersion}-win-x64
Compression=lzma2
SolidCompression=yes
WizardStyle=modern

[Tasks]
Name: "desktopicon"; Description: "Criar atalho na área de trabalho"; GroupDescription: "Atalhos:"; Flags: unchecked

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\SOLARIS"; Filename: "{app}\Solaris.exe"
Name: "{autodesktop}\SOLARIS"; Filename: "{app}\Solaris.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\Solaris.exe"; Description: "Abrir SOLARIS"; Flags: nowait postinstall skipifsilent

[Code]
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  DataDir: String;
begin
  if CurUninstallStep = usPostUninstall then begin
    DataDir := ExpandConstant('{localappdata}\SOLARIS');
    if DirExists(DataDir) then begin
      if MsgBox('Deseja remover também as configurações, históricos e backups locais deste usuário em ' + DataDir + '?', mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES then
        DelTree(DataDir, True, True, True);
    end;
  end;
end;
