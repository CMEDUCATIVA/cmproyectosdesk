# Detección y vinculación de ventanas

## Enumerar es fácil; filtrar es el trabajo

`WindowScannerService` recorre las ventanas de nivel superior con `EnumWindows`. En un
Windows normal eso devuelve varios cientos de resultados, de los cuales el usuario
reconocería una docena. El resto son superficies invisibles de aplicaciones de la Tienda,
contenedores del shell, ventanas de mensajes y capas del escritorio.

Cada descarte responde a un caso concreto:

| Se descarta | Motivo |
|---|---|
| `!IsWindowVisible` | No está en pantalla |
| Título vacío | El usuario no podría identificarla en una lista |
| `WS_EX_TOOLWINDOW` | Paletas y superficies auxiliares. **También excluye al propio panel de CMPROYECTOSDESK** |
| `GetAncestor(GA_ROOTOWNER) != hwnd` | Es un diálogo o una ventana propiedad de otra; manda la principal |
| `DWMWA_CLOAKED != 0` | Aplicación de la Tienda suspendida: sigue «visible» para Win32 pero no se ve |
| Clase en la lista negra | `Shell_TrayWnd`, `Progman`, `WorkerW`, `Windows.UI.Core.CoreWindow`… |
| Proceso en la lista negra | `TextInputHost`, `SearchHost`, `ApplicationFrameHost`… |

El orden de `EnumWindows` es el orden Z, así que el índice de enumeración se guarda tal
cual: `ZOrder = 0` es la ventana más al frente. Ese dato se usa después para desempatar
cuando varias ventanas encajan con el mismo recurso.

## Datos del proceso, y qué significa no poder leerlos

Para cada ventana se consulta su proceso con `OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION)`
y `QueryFullProcessImageNameW`. Se usa ese nivel de acceso, el mínimo, porque no requiere
elevación.

**Si `OpenProcess` falla, la ventana se marca como elevada.** No es una suposición
arbitraria: la causa práctica de ese fallo es que el proceso corre con más privilegios que
CMPROYECTOSDESK. Ese dato viaja después hasta la interfaz, que avisa al usuario de que Windows no
permitirá minimizar ni cerrar esa ventana.

## Vincular y re-vincular

Al vincular una ventana se guarda mucho más que su handle:

```
LastKnownWindowHandle    pista rápida
LastKnownProcessId       verificación
LastKnownProcessName     verificación
LastKnownWindowTitle     pista de coincidencia
ExecutablePath           con esto se puede volver a abrir
```

El handle deja de valer en cuanto la aplicación se cierra, **y Windows reutiliza los
identificadores**. Por eso `WindowMatchingService` prueba tres niveles, de más fiable a
menos, y etiqueta cada resultado con su grado de certeza:

| Nivel | Criterio | Certeza |
|---|---|---|
| 1 | El handle guardado sigue vivo **y el proceso coincide** | `Exact` |
| 2 | Ventana del mismo programa con el nombre del documento en el título | `Strong` |
| 3 | Única ventana de ese programa, con títulos que se parecen | `Heuristic` |

La verificación del nivel 1 es la que evita el fallo más desagradable posible: minimizar la
ventana de otra aplicación que heredó el número.

En el nivel 3, «parecerse» significa compartir alguna palabra de más de tres letras. Es
deliberadamente laxo: los programas cambian el título al abrir otro documento o al
modificarlo, y una comparación estricta rompería el vínculo en cuanto el usuario escribe.

## Por qué el escaneo no corre en segundo plano

Los estados se recalculan al abrir el panel y después de cada acción, no continuamente.
El motivo es simple: el usuario solo puede ver los puntos de color cuando el panel está a
la vista, así que comprobarlos mientras está oculto sería gastar batería para nada.

La infraestructura de eventos del sistema (`SetWinEventHook` con `EVENT_SYSTEM_FOREGROUND`,
`EVENT_SYSTEM_MINIMIZESTART/END`, `EVENT_OBJECT_CREATE/DESTROY`) está declarada y lista
para cuando haga falta refrescar en vivo con el panel fijado.
