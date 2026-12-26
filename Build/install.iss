#define MyAppName "PicView"
#define MyAppExeName "PicView.exe"

[Setup]
AppId={{F102E394-0FA6-4AEA-826D-9FE699115BAB}
AppName=PicView
AppVersion={#MyAppVersion}
AppPublisher=Ruben2776
AppPublisherURL=https://picview.org/
AppSupportURL=https://github.com/Ruben2776/PicView/issues
AppUpdatesURL=https://picview.org/download
DefaultDirName={pf64}\PicView
DisableProgramGroupPage=yes
LicenseFile={#LicenseFile}
OutputDir={#MyAppOutputDir}
OutputBaseFilename={#MyAppOutputName}
SetupIconFile={#AppIcon}
Compression=lzma
SolidCompression=yes
WizardStyle=modern
UninstallDisplayIcon={app}\{#MyAppExeName}
UninstallDisplayName={#MyAppExeName}
ChangesAssociations=yes
VersionInfoVersion={#MyAppVersion}

[Messages]
SetupWindowTitle=Setup - {#MyAppName} v{#MyAppVersion}
SetupAppTitle=Setup - {#MyAppName} v{#MyAppVersion}

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "de"; MessagesFile: "compiler:Languages\German.isl"
Name: "da"; MessagesFile: "compiler:Languages\Danish.isl"
Name: "es"; MessagesFile: "compiler:Languages\Spanish.isl"
Name: "fr"; MessagesFile: "compiler:Languages\French.isl"
Name: "ru"; MessagesFile: "compiler:Languages\Russian.isl"
Name: "ko"; MessagesFile: "compiler:Languages\Korean.isl"
Name: "pl"; MessagesFile: "compiler:Languages\Polish.isl"

Name: "ro"; MessagesFile: "Romanian.isl"
Name: "zh_CN"; MessagesFile: "ChineseSimplified.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked
Name: "openwith"; Description: "{cm:OpenWithApp,{#MyAppName}}"; GroupDescription: "{cm:ContextMenuGroup}"; Flags: unchecked
Name: "browsefolder"; Description: "{cm:BrowseFolderWithApp,{#MyAppName}}"; GroupDescription: "{cm:ContextMenuGroup}"; Flags: unchecked

[CustomMessages]
; Messages without a language prefix are the fallback for every language.
ContextMenuGroup=Context menu:
OpenWithApp=Open with %1
BrowseFolderWithApp=Browse folder with %1

de.ContextMenuGroup=Kontextmenü:
de.OpenWithApp=Mit %1 öffnen
de.BrowseFolderWithApp=Ordner mit %1 durchsuchen

da.ContextMenuGroup=Genvejsmenu:
da.OpenWithApp=Åbn med %1
da.BrowseFolderWithApp=Gennemse mappe med %1

es.ContextMenuGroup=Menú contextual:
es.OpenWithApp=Abrir con %1
es.BrowseFolderWithApp=Explorar carpeta con %1

fr.ContextMenuGroup=Menu contextuel :
fr.OpenWithApp=Ouvrir avec %1
fr.BrowseFolderWithApp=Parcourir le dossier avec %1

ru.ContextMenuGroup=Контекстное меню:
ru.OpenWithApp=Открыть с помощью %1
ru.BrowseFolderWithApp=Просмотреть папку в %1

ko.ContextMenuGroup=컨텍스트 메뉴:
ko.OpenWithApp=%1로 열기
ko.BrowseFolderWithApp=%1로 폴더 탐색

pl.ContextMenuGroup=Menu kontekstowe:
pl.OpenWithApp=Otwórz za pomocą %1
pl.BrowseFolderWithApp=Przeglądaj folder za pomocą %1

ro.ContextMenuGroup=Meniu contextual:
ro.OpenWithApp=Deschide cu %1
ro.BrowseFolderWithApp=Răsfoiește dosarul cu %1

zh_CN.ContextMenuGroup=右键菜单：
zh_CN.OpenWithApp=使用 %1 打开
zh_CN.BrowseFolderWithApp=使用 %1 浏览文件夹

[Files]
Source: "{#MyFileSource}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\PicView"; Filename: "{app}\PicView.exe"
Name: "{autodesktop}\PicView"; Filename: "{app}\PicView.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\PicView.exe"; Description: "{cm:LaunchProgram,PicView}"; Flags: nowait postinstall skipifsilent

#include 'uninstallPrev.iss'
#include 'registry.iss'
