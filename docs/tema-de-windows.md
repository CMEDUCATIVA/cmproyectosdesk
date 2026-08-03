# Integración con el tema de Windows

## Los dos modos de Windows, y cuál manda

Windows tiene **dos** ajustes de tema independientes:

| Ajuste | Qué controla | Registro |
|---|---|---|
| Modo de aplicaciones | Ventanas de programas | `AppsUseLightTheme` |
| Modo de Windows | Barra de tareas, menú Inicio, centro de actividades | `SystemUsesLightTheme` |

**CMPROYECTOSDESK sigue el modo del sistema**, no el de aplicaciones. El panel vive acoplado al
borde de la pantalla y se lee como parte del shell, no como una ventana más; seguir el otro
ajuste hacía que contrastara con la barra de tareas en vez de combinar con ella.

Con contraste alto manda la preferencia de accesibilidad por encima de las dos.

## Qué se detecta

| Dato | De dónde |
|---|---|
| Modo claro/oscuro (ambos) | `HKCU\...\Themes\Personalize` |
| Transparencia activada | `EnableTransparency` en la misma clave |
| Color de énfasis y sus variantes | `Windows.UI.ViewManagement.UISettings`, con el registro de DWM como repliegue |
| Contraste alto | `SystemParameters.HighContrast` |
| Animaciones activadas | `SystemParametersInfo(SPI_GETCLIENTAREAANIMATION)` |
| Escala de texto de accesibilidad | `UISettings.TextScaleFactor` |
| Acrílico disponible | Compilación ≥ 17134 y sin contraste alto |
| Esquinas redondeadas nativas | Compilación ≥ 22000 (solo Windows 11) |

## Cambios en caliente, sin sondeo

`SystemThemeWatcher` se engancha al procedimiento de ventana del panel y escucha:

- `WM_SETTINGCHANGE` con `lParam == "ImmersiveColorSet"` — el cambio de tema
- `WM_THEMECHANGED`
- `WM_DWMCOLORIZATIONCOLORCHANGED` — el color de énfasis
- `WM_DWMCOMPOSITIONCHANGED`

No hay temporizadores ni comprobaciones periódicas: Windows avisa. Como esos mensajes
llegan repetidos por motivos que no tienen que ver con el tema, se compara la fotografía
resultante con la anterior y solo se emite el evento si algo cambió de verdad.

## Windows 10: lo que no existe y cómo se resuelve

Este es el punto donde la especificación original y la realidad del equipo divergen.

| Se pedía | En Windows 10 | Solución |
|---|---|---|
| Material Mica | No existe (Windows 11) | Acrílico vía `SetWindowCompositionAttribute` |
| `DWMWA_WINDOW_CORNER_PREFERENCE` | No existe (Windows 11) | `CreateRoundRectRgn` + `SetWindowRgn` |
| Segoe UI Variable | No instalada | Lista de repliegue: `Segoe UI Variable Text, Segoe UI` |
| Segoe Fluent Icons | No instalada | Iconos incrustados en la librería de interfaz |

### El acrílico y la legibilidad

El acrílico de Windows 10 mezcla el fondo **por luminosidad**. Sobre una ventana clara
—una página web en blanco, por ejemplo— devuelve una superficie muy lavada. Con una capa
apenas translúcida encima, el texto blanco del modo oscuro se volvía ilegible.

La solución es una capa del **90 %**: el desenfoque sigue insinuándose por los bordes, pero
**la legibilidad deja de depender de lo que haya detrás del panel**, que puede ser
cualquier cosa.

Si la transparencia está desactivada en Windows, o hay contraste alto, la capa pasa a
opaca y el acento se desactiva por completo. El repliegue es explícito, no un accidente.

### El acrílico y el rendimiento

Medido en este equipo, el acrílico **no** encarece mover ni redimensionar la ventana:
3,37 ms por paso con él frente a 3,43 ms sin él, dentro del margen de ruido.

Lo que sí costaba era **reconstruir la región de esquinas redondeadas en cada paso**: 1 ms
de los 4,3 ms que tardaba un paso completo, casi una cuarta parte. Por eso, mientras el
usuario arrastra el ancho del panel, la región se quita y se devuelve al soltar.

La sonda que produjo esos números está en la carpeta temporal de trabajo y se puede volver
a ejecutar si se cambia algo del pintado.
