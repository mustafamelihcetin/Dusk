; Dusk installer (Inno Setup 6). Build: tools\build-setup.ps1
; Installs just for the current user, no admin prompt.

#ifndef AppVersion
  #define AppVersion "1.3.0"
#endif
#ifndef SourceDir
  #define SourceDir "..\artifacts\publish"
#endif

[Setup]
AppId={{432B7DD3-482E-5B48-867A-48F06596FB04}
AppName=Dusk
AppVersion={#AppVersion}
AppVerName=Dusk {#AppVersion}
AppPublisher=Malthen
AppPublisherURL=https://github.com/mustafamelihcetin/Dusk
DefaultDirName={autopf}\Dusk
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
OutputDir=..\artifacts
OutputBaseFilename=Dusk-Setup-{#AppVersion}
SetupIconFile=..\src\Dusk\Assets\dusk.ico
UninstallDisplayIcon={app}\Dusk.exe
UninstallDisplayName=Dusk
WizardStyle=modern dynamic
WizardSmallImageFile=small-light-55.bmp,small-light-110.bmp
WizardSmallImageFileDynamicDark=small-dark-55.bmp,small-dark-110.bmp
DisableWelcomePage=yes
DisableReadyPage=yes
DisableFinishedPage=yes
DisableDirPage=yes
DisableProgramGroupPage=yes
ShowLanguageDialog=auto
Compression=lzma2/ultra64
SolidCompression=yes
CloseApplications=force
RestartApplications=no

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "tr"; MessagesFile: "compiler:Languages\Turkish.isl"

[Messages]
en.ReadyLabel2b=Click Install. It takes a few seconds, then Dusk opens by itself.
tr.ReadyLabel2b=Kur'a tıkla. Birkaç saniye sürer, sonra Dusk kendiliğinden açılır.

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\Dusk"; Filename: "{app}\Dusk.exe"
Name: "{autodesktop}\Dusk"; Filename: "{app}\Dusk.exe"

[Run]
Filename: "{app}\Dusk.exe"; Flags: nowait skipifsilent

[UninstallDelete]
Type: filesandordirs; Name: "{app}"
