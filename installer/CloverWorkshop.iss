; 四叶工坊 · Clover Workshop — Inno Setup 6.5+ Windows 安装脚本
; 支持中英双语向导、当前用户免 UAC 安装（同时兼容 /ALLUSERS）、平滑覆盖升级与个人数据保留。

#ifndef MyAppVersion
  #define MyAppVersion "0.6.0"
#endif

#ifndef MyAppFileVersion
  #define MyAppFileVersion "0.6.0.0"
#endif

#ifndef PublishDir
  #define PublishDir "..\artifacts\v0.6.0\CloverWorkshop-win-x64"
#endif

#ifndef OutputDir
  #define OutputDir "..\artifacts\v0.6.0"
#endif

[Setup]
; 固定 AppId：确保后续版本（v0.6.x / v0.7.x）自动检测旧安装目录并平滑覆盖升级
AppId={{7D8E5F2A-4B3C-4E91-9A6D-2C8F1E4B7A30}
AppName={cm:AppDisplayName}
AppVersion={#MyAppVersion}
AppVerName={cm:AppDisplayName} v{#MyAppVersion}
AppPublisher=Clover Workshop Contributors (Shuang-Sec)
AppPublisherURL=https://github.com/Shuang-Sec/CloverWorkshop
AppSupportURL=https://github.com/Shuang-Sec/CloverWorkshop/issues
AppUpdatesURL=https://github.com/Shuang-Sec/CloverWorkshop/releases
VersionInfoVersion={#MyAppFileVersion}
VersionInfoCompany=Clover Workshop Contributors (Shuang-Sec)
VersionInfoProductName=四叶工坊 · Clover Workshop
VersionInfoProductTextVersion={#MyAppVersion}
VersionInfoDescription=四叶工坊 · Clover Workshop Windows 安装向导
VersionInfoCopyright=Copyright (C) 2026 Clover Workshop (DeltaCrafter) contributors
DefaultDirName={autopf}\CloverWorkshop
DefaultGroupName={cm:StartMenuGroupName}
AllowNoIcons=yes
DisableWelcomePage=no
DisableProgramGroupPage=yes
; 现代桌面应用最佳实践：默认当前用户安装到 %LocalAppData%\Programs\CloverWorkshop，免安装期 UAC 干扰；
; 需要机器级安装时仍支持通过 /ALLUSERS 安装到 Program Files。
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=commandline
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19041
OutputDir={#OutputDir}
OutputBaseFilename=CloverWorkshop-{#MyAppVersion}-win-x64-Setup
SetupIconFile=..\src\DeltaCrafter.App\Assets\AppIcon.ico
UninstallDisplayIcon={app}\Assets\AppIcon.ico
UninstallDisplayName={cm:AppDisplayName}
WizardStyle=modern
WizardImageFile=wizard-banner.bmp
WizardSmallImageFile=wizard-small.bmp
WizardImageStretch=yes
LicenseFile=..\LICENSE
Compression=lzma2/max
SolidCompression=yes
CloseApplications=yes
CloseApplicationsFilter=*.exe,*.dll
RestartApplications=no
ShowLanguageDialog=auto
LanguageDetectionMethod=uilanguage

[Languages]
Name: "chinesesimplified"; MessagesFile: "ChineseSimplified.isl"; InfoBeforeFile: "info-before-zh.txt"
Name: "english"; MessagesFile: "compiler:Default.isl"; InfoBeforeFile: "info-before-en.txt"

[CustomMessages]
english.AppDisplayName=Clover Workshop
english.StartMenuGroupName=Clover Workshop
english.ShortcutAppName=Clover Workshop
english.ShortcutAppComment=24/7 Local Offline Black Site Crafting, 3h Profit Advisor & Safe Auction House Listing Assistant for Delta Force

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\{cm:ShortcutAppName}"; Filename: "{app}\DeltaCrafter.Fixed.exe"; IconFilename: "{app}\Assets\AppIcon.ico"; Comment: "{cm:ShortcutAppComment}"
Name: "{group}\{cm:ProgramOnTheWeb,{cm:AppDisplayName}}"; Filename: "https://github.com/Shuang-Sec/CloverWorkshop"
Name: "{group}\{cm:UninstallProgram,{cm:ShortcutAppName}}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{cm:ShortcutAppName}"; Filename: "{app}\DeltaCrafter.Fixed.exe"; IconFilename: "{app}\Assets\AppIcon.ico"; Comment: "{cm:ShortcutAppComment}"; Tasks: desktopicon

[Run]
; DeltaCrafter.Fixed.exe 清单声明了 requireAdministrator，必须带 shellexec 通过 ShellExecute 触发 UAC 提权启动
Filename: "{app}\DeltaCrafter.Fixed.exe"; Description: "{cm:LaunchProgram,{cm:ShortcutAppName}}"; Flags: nowait postinstall skipifsilent shellexec
