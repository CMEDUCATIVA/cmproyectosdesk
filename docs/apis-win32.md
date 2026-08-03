# APIs de Windows utilizadas

Todas las declaraciones están en un único archivo:
`src/CMPROYECTOSDESK.WindowsIntegration/Native/NativeMethods.cs`. **Ningún otro archivo del
proyecto declara `DllImport`**, de modo que esta lista es exactamente el contenido de esa
clase y no puede quedarse desactualizada sin que se note.

## user32.dll

### Monitores

| Función | Para qué |
|---|---|
| `EnumDisplayMonitors` | Enumerar los monitores conectados |
| `GetMonitorInfo` | Límites, área de trabajo y nombre de dispositivo |
| `MonitorFromPoint` | Saber en qué monitor está un punto |
| `MonitorFromWindow` | Saber en qué monitor está una ventana |

### Ventana del panel

| Función | Para qué |
|---|---|
| `SetWindowPos` | Colocar el panel en píxeles físicos, sin activarlo |
| `GetWindowLongPtr` / `SetWindowLongPtr` | Marcarlo como ventana de herramientas (`WS_EX_TOOLWINDOW`) |
| `SetWindowRgn` | Recortar las esquinas redondeadas |
| `SetWindowCompositionAttribute` | Fondo acrílico. **No documentada**, pero estable desde Windows 10 1803. Si falla, se usa fondo sólido |

### Enumeración de ventanas

| Función | Para qué |
|---|---|
| `EnumWindows` | Recorrer las ventanas de nivel superior, en orden Z |
| `GetWindowTextW` / `GetWindowTextLengthW` | Título |
| `GetClassNameW` | Clase, para filtrar las del shell |
| `GetWindowRect` | Rectángulo |
| `GetAncestor` | Descartar diálogos y ventanas propiedad de otra |
| `GetWindowPlacement` / `SetWindowPlacement` | Posición «normal» aunque esté maximizada, para restaurarla |

### Control de ventanas

| Función | Para qué |
|---|---|
| `ShowWindow` | Restaurar, minimizar, mostrar |
| `SetForegroundWindow` | Traer al frente |
| `GetForegroundWindow` | Saber quién tiene el foco |
| `GetWindowThreadProcessId` | Hilo y proceso de una ventana |
| `AttachThreadInput` | Vía admitida para poder ceder el primer plano. Se desengancha siempre |
| `IsIconic` | ¿Minimizada? |
| `IsWindow` | ¿Sigue existiendo? |
| `IsWindowVisible` | ¿Visible? |
| `PostMessage(WM_CLOSE)` | Cierre normal. **No `SendMessage`**: bloquearía si aparece un diálogo de guardado |

### Entrada y eventos

| Función | Para qué |
|---|---|
| `SetWindowsHookEx(WH_MOUSE_LL)` | Detectar el cursor en el borde **sin bloquear los clics** |
| `UnhookWindowsHookEx` / `CallNextHookEx` | Retirar el hook y ceder el paso |
| `GetCursorPos` | Posición del cursor: confirmar el borde y calcular el ancho al arrastrar |
| `RegisterHotKey` / `UnregisterHotKey` | Atajo global |
| `SetWinEventHook` / `UnhookWinEvent` | Cambios de ventana del sistema, declarado para el refresco en vivo |
| `SystemParametersInfo(SPI_GETCLIENTAREAANIMATION)` | Si el usuario tiene las animaciones activadas |
| `DestroyIcon` | Liberar los iconos que devuelve el shell |

## gdi32.dll

| Función | Para qué |
|---|---|
| `CreateRoundRectRgn` | Región de esquinas redondeadas (Windows 10 no tiene la de DWM) |
| `DeleteObject` | Liberar la región si `SetWindowRgn` falla |

## shcore.dll

| Función | Para qué |
|---|---|
| `GetDpiForMonitor` | Escala real de cada monitor. Si falla, se asume 100 % |

## kernel32.dll

| Función | Para qué |
|---|---|
| `GetModuleHandle` | Módulo para instalar el hook |
| `GetCurrentThreadId` | Hilo propio, para `AttachThreadInput` |
| `OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION)` | Acceso mínimo, no exige elevación |
| `QueryFullProcessImageNameW` | Ruta del ejecutable de un proceso |
| `CloseHandle` | Liberar el handle del proceso |

## dwmapi.dll

| Función | Para qué |
|---|---|
| `DwmGetWindowAttribute(DWMWA_CLOAKED)` | Detectar aplicaciones de la Tienda suspendidas: «visibles» para Win32 pero invisibles en pantalla |

## shell32.dll

| Función | Para qué |
|---|---|
| `SHGetFileInfo` | Icono real de archivos, carpetas y programas. Con `SHGFI_USEFILEATTRIBUTES` también da icono a rutas que ya no existen |

## COM por enlace tardío

| Interfaz | Para qué |
|---|---|
| `Shell.Application` → `Windows()` | Qué carpetas tiene abiertas el Explorador. Es la única vía **exacta** de detectar carpetas duplicadas |

Se usa enlace tardío por `ProgID` y no una referencia a la biblioteca de tipos del shell:
enlazarla ataría el proyecto a una versión concreta de Windows sin ganar nada.

## APIs de WinRT

| Tipo | Para qué |
|---|---|
| `Windows.UI.ViewManagement.UISettings` | Color de énfasis con sus variantes y escala de texto de accesibilidad |

Disponible gracias al TFM `net9.0-windows10.0.19041.0`, que da las proyecciones WinRT sin
dejar de ejecutarse en Windows 10. Si no estuviera, se recurre al registro de DWM.

## Registro de Windows

| Clave | Para qué |
|---|---|
| `HKCU\...\Themes\Personalize` | Modo claro/oscuro y transparencia |
| `HKCU\Software\Microsoft\Windows\DWM` | Color de énfasis (repliegue) |
| `HKLM` y `HKCU\SOFTWARE\Clients\StartMenuInternet` | Navegadores instalados |
| `HKCU\...\UrlAssociations\https\UserChoice` | Navegador predeterminado |
| `HKCU\...\CurrentVersion\Run` | Arranque con Windows. Del usuario, **no requiere administrador** |

## Mensajes de ventana observados

| Mensaje | Para qué |
|---|---|
| `WM_SETTINGCHANGE` (`ImmersiveColorSet`) | Cambio de tema |
| `WM_THEMECHANGED` | Cambio de tema |
| `WM_DWMCOLORIZATIONCOLORCHANGED` | Cambio del color de énfasis |
| `WM_DWMCOMPOSITIONCHANGED` | Cambio de composición |
| `WM_HOTKEY` | Atajo global pulsado |
| `WM_MOUSEMOVE` | Dentro del hook de bajo nivel |
