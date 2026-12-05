; ETHERION 윈도우 설치 파일 (7단계 Task 3 출시 포장) — Inno Setup 6 (https://jrsoftware.org/isinfo.php, 윈도우에서)
;   1) 맥에서: python3 tools/unity/build.py release windows  → unity/Builds/Release/<버전>/ETHERION-<버전>-windows.zip
;   2) 윈도우에서 그 zip을 이 파일 옆 ETHERION\ 폴더로 풀고(ETHERION\ETHERION.exe가 있게), 버전을 맞춰
;        "C:\Program Files (x86)\Inno Setup 6\ISCC.exe" /DAppVersion=4.0.0 windows_installer.iss
;      → Output\ETHERION-4.0.0-setup.exe
;   코드 서명 인증서가 없으면 처음 켤 때 SmartScreen "알 수 없는 게시자" 경고가 뜬다(추가 정보 → 실행). 인증서를 사면 SignTool 줄을 켠다.
;   저장(로그인 토큰 · 설정)은 사용자 폴더(AppData\LocalLow\ETHERION)에 있어 지우거나 다시 깔아도 남는다. 계정 · 카드는 서버에.

#ifndef AppVersion
  #define AppVersion "4.0.0"
#endif

[Setup]
AppId={{E73C1100-C310-4659-B29B-FB93327B33BF}
AppName=ETHERION
AppVersion={#AppVersion}
AppPublisher=ETHERION
DefaultDirName={autopf}\ETHERION
DefaultGroupName=ETHERION
DisableProgramGroupPage=yes
OutputDir=Output
OutputBaseFilename=ETHERION-{#AppVersion}-setup
SetupIconFile=etherion.ico
UninstallDisplayIcon={app}\ETHERION.exe
Compression=lzma2/max
SolidCompression=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequiredOverridesAllowed=dialog
WizardStyle=modern
; SignTool=etherion $f

[Languages]
Name: "korean"; MessagesFile: "compiler:Languages\Korean.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "japanese"; MessagesFile: "compiler:Languages\Japanese.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Files]
Source: "ETHERION\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\ETHERION"; Filename: "{app}\ETHERION.exe"
Name: "{group}\{cm:UninstallProgram,ETHERION}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\ETHERION"; Filename: "{app}\ETHERION.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\ETHERION.exe"; Description: "{cm:LaunchProgram,ETHERION}"; Flags: nowait postinstall skipifsilent
