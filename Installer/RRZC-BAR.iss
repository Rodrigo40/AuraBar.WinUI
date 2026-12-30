; Script opcional do Inno Setup 6 para RRZC BAR
; Para compilar com Inno Setup:
; 1. Execute primeiro: dotnet publish AuraBar.WinUI.csproj -c Release -r win-x64 -p:Platform=x64 -o Installer\staging\app
; 2. Compile este arquivo com ISCC.exe

#define MyAppName "RRZC BAR"
#define MyAppVersion "1.0.0"
#define MyAppPublisher "RRZC"
#define MyAppExeName "AuraBar.WinUI.exe"

[Setup]
AppId={{8E9B7F5C-4D2B-4E12-A84E-9A7C5B3E1D01}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={localappdata}\{#MyAppName}
DefaultGroupName={#MyAppName}
PrivilegesRequired=lowest
OutputDir=Output
OutputBaseFilename=RRZC-BAR-InnoSetup
SetupIconFile=..\Assets\rrzc-bar.ico
UninstallDisplayIcon={app}\Assets\rrzc-bar.ico
Compression=lzma2/normal
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible

[Languages]
Name: "brazilianportuguese"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"

[Tasks]
Name: "desktopicon"; Description: "Criar atalho na Área de Trabalho"; GroupDescription: "Atalhos adicionais:"
Name: "autostart"; Description: "Iniciar RRZC BAR com o Windows"; GroupDescription: "Inicialização:"; Flags: unchecked

[Files]
Source: "staging\app\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\Assets\rrzc-bar.ico"
Name: "{group}\Desinstalar {#MyAppName}"; Filename: "{uninstallexe}"; IconFilename: "{app}\Assets\rrzc-bar.ico"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\Assets\rrzc-bar.ico"; Tasks: desktopicon

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "RRZC BAR"; ValueData: """{app}\{#MyAppExeName}"""; Flags: uninsdeletevalue; Tasks: autostart

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "Executar {#MyAppName}"; Flags: nowait postinstall skipifsilent

