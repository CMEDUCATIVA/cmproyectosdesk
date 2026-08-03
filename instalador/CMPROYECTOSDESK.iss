; Instalador de CMPROYECTOSDESK para Inno Setup 6.
;
; Instala por usuario y no por equipo: CMPROYECTOSDESK es una herramienta personal que guarda su
; jerarquia en el perfil del usuario, y instalarla asi evita pedir permisos de
; administrador. Quien quiera instalarla para todos puede cambiar PrivilegesRequired.
;
; Se compila desde publicar.cmd, que antes genera la publicacion autonoma.

; El nombre comercial es CMPROYECTOSDESK; el ejecutable y la carpeta de datos siguen
; llamandose CMPROYECTOSDESK para no dejar atras la jerarquia de quien ya lo tenga instalado.
#define AppName        "CMPROYECTOSDESK"
#define AppPublisher   "CMproyectos"
#define AppExeName     "CMPROYECTOSDESK.exe"
#define AppVersion     "1.0.0"

[Setup]
AppId={{8F2C4A16-3B7E-4D51-9C0A-6E2B5D7F1A93}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher={#AppPublisher}
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
OutputDir=..\artifacts
OutputBaseFilename=CMPROYECTOSDESK-{#AppVersion}-instalador
SetupIconFile=..\src\CMPROYECTOSDESK.App\Assets\cmproyectosdesk.ico
UninstallDisplayIcon={app}\{#AppExeName}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern

; Sin elevacion: se instala en la carpeta del usuario
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog

; La publicacion es de 64 bits
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible

; Windows 10 1809 en adelante
MinVersion=10.0.17763

[Languages]
Name: "spanish"; MessagesFile: "compiler:Languages\Spanish.isl"

[Tasks]
Name: "desktopicon"; Description: "Crear un acceso directo en el escritorio"; GroupDescription: "Accesos directos:"
Name: "startup";     Description: "Iniciar CMPROYECTOSDESK con Windows";              GroupDescription: "Arranque:"; Flags: unchecked

[Files]
; La publicacion autonoma es un unico ejecutable con todo dentro
Source: "..\artifacts\portable\{#AppExeName}"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\README.md";                       DestDir: "{app}"; Flags: ignoreversion isreadme
Source: "..\docs\*";                          DestDir: "{app}\docs"; Flags: ignoreversion recursesubdirs

[Icons]
Name: "{group}\{#AppName}";        Filename: "{app}\{#AppExeName}"
Name: "{autodesktop}\{#AppName}";  Filename: "{app}\{#AppExeName}"; Tasks: desktopicon

[Registry]
; El arranque automatico se escribe en la clave del usuario, la misma que gestiona el
; panel de ajustes de CMPROYECTOSDESK. Asi las dos vias no se pisan.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; \
    ValueName: "CMPROYECTOSDESK"; ValueData: """{app}\{#AppExeName}"""; Flags: uninsdeletevalue; Tasks: startup
; El nombre del valor sigue siendo CMPROYECTOSDESK porque es el que escribe y borra el propio
; panel de ajustes: si aqui pusiera otro, las dos vias dejarian de verse entre si.

[Run]
Filename: "{app}\{#AppExeName}"; Description: "Iniciar CMPROYECTOSDESK ahora"; Flags: nowait postinstall skipifsilent

[UninstallRun]
; Se cierra antes de desinstalar para que el ejecutable no quede bloqueado
Filename: "{cmd}"; Parameters: "/C taskkill /IM {#AppExeName} /F"; Flags: runhidden; RunOnceId: "CerrarCMPROYECTOSDESK"

[UninstallDelete]
Type: filesandordirs; Name: "{app}\docs"

[Messages]
spanish.WelcomeLabel2=Se instalara [name/ver] en tu equipo.%n%nCMPROYECTOSDESK es un panel lateral que organiza ventanas, archivos, carpetas y paginas web en ramas. No necesita permisos de administrador ni conexion a internet.

[Code]
// Los datos del usuario (jerarquia y ajustes) viven en %LOCALAPPDATA%\CMPROYECTOSDESK y NO se
// borran al desinstalar sin preguntar: son suyos, no del programa.
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  DataDir: String;
begin
  if CurUninstallStep = usPostUninstall then
  begin
    DataDir := ExpandConstant('{localappdata}\CMPROYECTOSDESK');

    if DirExists(DataDir) then
    begin
      if MsgBox('¿Quieres borrar tambien tus espacios de trabajo y ajustes?' + #13#10 + #13#10 +
                DataDir + #13#10 + #13#10 +
                'Si eliges No, se conservaran por si vuelves a instalar CMPROYECTOSDESK.',
                mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES then
      begin
        DelTree(DataDir, True, True, True);
      end;
    end;
  end;
end;
