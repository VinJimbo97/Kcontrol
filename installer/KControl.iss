; Instalador de KControl (Inno Setup 6). No se compila a mano: lo hace build\package.ps1, que pasa:
;   /DAppVersion=1.0.0  /DRoot=<repo>  /DStage=<carpeta con los archivos>  /DOut=<salida>
;   /DViGEmInstaller=ViGEmBus_x.y.z_x64_x86_arm64.exe

#ifndef AppVersion
  #error Compila con build\package.ps1
#endif

#define AppName "KControl"

[Setup]
; AppId identifica la app para actualizaciones/desinstalación: NO cambiarlo entre versiones.
AppId={{8C1E5B2A-4F0D-4E7B-9A51-6B3C2D7E9F10}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher=KControl
AppPublisherURL=https://github.com/VinJimbo97/Kcontrol
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
; Administrador: los drivers solo se pueden instalar con permisos de administrador.
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
OutputDir={#Out}
OutputBaseFilename=KControl-{#AppVersion}-setup
SetupIconFile={#Root}\assets\KControl.ico
UninstallDisplayIcon={app}\KControl.exe
UninstallDisplayName={#AppName} {#AppVersion}
InfoBeforeFile={#Root}\installer\antes-de-instalar.txt
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
; Si KControl está abierto, el instalador lo detecta (por su mutex de instancia única) y pide cerrarlo.
AppMutex=Local\KControl.SingleInstance

[Languages]
Name: "es"; MessagesFile: "compiler:Languages\Spanish.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"
Name: "startup"; Description: "Iniciar KControl con Windows (escondido en la bandeja)"; GroupDescription: "Opciones:"; Flags: unchecked

[Files]
Source: "{#Stage}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\KControl"; Filename: "{app}\KControl.exe"
Name: "{group}\Léeme"; Filename: "{app}\LEEME.txt"
Name: "{group}\Desinstalar KControl"; Filename: "{uninstallexe}"
Name: "{autodesktop}\KControl"; Filename: "{app}\KControl.exe"; Tasks: desktopicon

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "KControl"; \
  ValueData: """{app}\KControl.exe"" --tray"; Flags: uninsdeletevalue; Tasks: startup

[Run]
; Drivers que falten (se comprueba ANTES de instalar, en InitializeSetup).
Filename: "{app}\Drivers\ViGEmBus\{#ViGEmInstaller}"; StatusMsg: "Instalando ViGEmBus (mandos virtuales)… sigue su asistente."; \
  Flags: waituntilterminated; Check: NeedsViGEm
Filename: "{app}\Drivers\Interception\install-interception.exe"; Parameters: "/install"; \
  StatusMsg: "Instalando Interception (teclados)…"; Flags: runhidden waituntilterminated; Check: NeedsInterception
; Abrir KControl al terminar (no si hay que reiniciar: Interception aún no funcionaría).
Filename: "{app}\KControl.exe"; Description: "Abrir KControl"; Flags: nowait postinstall skipifsilent; Check: not NeedsInterception

[Code]
var
  InterceptionMissing: Boolean;
  ViGEmMissing: Boolean;

{ Un driver instalado aparece como servicio en el registro: Interception crea "keyboard", ViGEmBus crea "ViGEmBus". }
function InitializeSetup(): Boolean;
begin
  InterceptionMissing := not RegKeyExists(HKLM, 'SYSTEM\CurrentControlSet\Services\keyboard');
  ViGEmMissing := not RegKeyExists(HKLM, 'SYSTEM\CurrentControlSet\Services\ViGEmBus');
  Result := True;
end;

function NeedsInterception(): Boolean;
begin
  Result := InterceptionMissing;
end;

function NeedsViGEm(): Boolean;
begin
  Result := ViGEmMissing;
end;

{ Interception solo se activa tras reiniciar: Inno Setup ofrecerá reiniciar al terminar. }
function NeedRestart(): Boolean;
begin
  Result := InterceptionMissing;
end;

{ Página "Listo para instalar": decir qué drivers se van a instalar. }
function UpdateReadyMemo(Space, NewLine, MemoUserInfoInfo, MemoDirInfo, MemoTypeInfo,
  MemoComponentsInfo, MemoGroupInfo, MemoTasksInfo: String): String;
var
  Drivers: String;
begin
  Drivers := '';
  if ViGEmMissing then
    Drivers := Drivers + Space + 'ViGEmBus (mandos virtuales): se instalará' + NewLine
  else
    Drivers := Drivers + Space + 'ViGEmBus: ya instalado' + NewLine;
  if InterceptionMissing then
    Drivers := Drivers + Space + 'Interception (teclados): se instalará — HABRÁ QUE REINICIAR' + NewLine
  else
    Drivers := Drivers + Space + 'Interception: ya instalado' + NewLine;

  Result := MemoDirInfo + NewLine + NewLine;
  if MemoGroupInfo <> '' then Result := Result + MemoGroupInfo + NewLine + NewLine;
  if MemoTasksInfo <> '' then Result := Result + MemoTasksInfo + NewLine + NewLine;
  Result := Result + 'Drivers:' + NewLine + Drivers;
end;
