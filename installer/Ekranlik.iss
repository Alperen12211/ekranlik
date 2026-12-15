#define ProductName "Ekranlık"
#define ProductVersion "1.0.3"
#define ProductExe "EkranArsivi.exe"

[Setup]
AppId={{7D79200E-23B4-4B3E-9F01-70DC2032A06F}
AppName={#ProductName}
AppVersion={#ProductVersion}
AppPublisher=Ekranlık
DefaultDirName={autopf}\Ekranlık
DefaultGroupName=Ekranlık
DisableProgramGroupPage=yes
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=..\release
OutputBaseFilename=Ekranlik-Kurulum-{#ProductVersion}-x64
SetupIconFile=..\Assets\Ekranlik.ico
UninstallDisplayIcon={app}\{#ProductExe}
WizardStyle=modern
Compression=lzma2/fast
SolidCompression=yes
LZMANumBlockThreads=4
CloseApplications=yes
CloseApplicationsFilter={#ProductExe}
VersionInfoVersion=1.0.3.0
VersionInfoCompany=Ekranlık
VersionInfoDescription=Ekranlık Windows kurulumu
VersionInfoProductName=Ekranlık
VersionInfoProductVersion={#ProductVersion}
UninstallDisplayName=Ekranlık {#ProductVersion}
Uninstallable=yes

[Languages]
Name: "turkish"; MessagesFile: "compiler:Languages\Turkish.isl"

[Tasks]
Name: "desktopicon"; Description: "Masaüstüne kısayol oluştur"; GroupDescription: "Ek kısayollar:"; Flags: checkedonce

[Files]
Source: "..\publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "dependencies\vc_redist.x64.exe"; DestDir: "{tmp}"; Flags: deleteafterinstall

[Icons]
Name: "{group}\Ekranlık"; Filename: "{app}\{#ProductExe}"; WorkingDir: "{app}"
Name: "{autodesktop}\Ekranlık"; Filename: "{app}\{#ProductExe}"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
Filename: "{tmp}\vc_redist.x64.exe"; Parameters: "/install /quiet /norestart"; StatusMsg: "Gerekli Microsoft çalışma bileşenleri yükleniyor..."; Flags: waituntilterminated; Check: not IsVCRuntimeInstalled
Filename: "{app}\{#ProductExe}"; Description: "Ekranlık'ı başlat"; WorkingDir: "{app}"; Flags: postinstall nowait skipifsilent

[Code]
function IsVCRuntimeInstalled: Boolean;
var
  Installed: Cardinal;
begin
  Result := RegQueryDWordValue(HKLM64,
    'SOFTWARE\Microsoft\VisualStudio\14.0\VC\Runtimes\x64',
    'Installed', Installed) and (Installed = 1);
end;
