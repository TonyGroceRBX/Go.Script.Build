; GoScriptBuild Windows Installer (Inno Setup 6)
; Parameterized via /DAppName, /DAppExe, /DSourceDir, /DOutputBase
; Example:
;   iscc /DAppName="GoScriptBuild Client" /DAppExe="GoScriptBuildClient" /DSourceDir="builds/linux/Client" /DOutputBase="builds/releases/GSB-Client-windows" scripts/windows_installer.iss

#ifndef AppName
  #define AppName "GoScriptBuild"
#endif
#ifndef AppExe
  #define AppExe "GoScriptBuild"
#endif
#ifndef SourceDir
  #define SourceDir "."
#endif
#ifndef OutputBase
  #define OutputBase "builds/releases/GSB"
#endif
#ifndef AppPublisher
  #define AppPublisher "Tony Groce"
#endif
#ifndef AppURL
  #define AppURL "https://goscriptbuild.com/"
#endif
#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif
#ifndef AppCopyright
  #define AppCopyright "Copyright © 2026 Tony Groce / Go.Script.Build(). All rights reserved."
#endif

[Setup]
AppId={{{{GSB-APP-ID-{#AppName}}}}}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher={#AppPublisher}
AppPublisherURL={#AppURL}
AppSupportURL={#AppURL}
AppUpdatesURL={#AppURL}
AppCopyright={#AppCopyright}
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
AllowNoIcons=yes
LicenseFile=*
OutputBaseFile={#OutputBase}-windows
OutputDir=builds/releases
Compression=lzma
SolidCompression=yes
WizardImageFile=common\setupimage.bmp
WizardSmallImageFile=common\setupsmall.bmp
ArchitecturesAllowed=x64
ArchitecturesInstallIn64BitMode=x64

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[CustomMessages]
Launch=Launch %1

[Files]
Source: "{#SourceDir}\{#AppExe}"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceDir}\{#AppExe}.pck"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceDir}\data_*\*"; DestDir: "{app}\data_*"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{group}\Uninstall {#AppName}"; Filename: "{uninstallexe}"
Name: "{commondesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Run]
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent
