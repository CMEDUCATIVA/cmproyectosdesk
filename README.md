# CMPROYECTOSDESK

Gestor jerárquico de espacios de trabajo, ventanas y recursos para Windows.

La barra de tareas de Windows organiza **aplicaciones abiertas**. CMPROYECTOSDESK organiza
**contextos completos de trabajo**: ramas ilimitadas de ventanas, archivos, carpetas,
páginas web y programas, estén abiertos, minimizados o cerrados. Puedes cerrarlo todo para
liberar el equipo y reconstruir el espacio de trabajo entero con un clic.

---

## Qué necesita

| | |
|---|---|
| Sistema | Windows 10 (1809 o posterior) y Windows 11, 64 bits |
| Ejecución | .NET 9 Desktop Runtime — o ninguna dependencia si se usa la publicación autónoma |
| Compilación | SDK de .NET 9 |
| Privilegios | Ninguno. CMPROYECTOSDESK se ejecuta sin elevar a propósito (ver *Límites conocidos*) |
| Conexión | No hace falta. Todo funciona en local |

---

## Puesta en marcha

```powershell
git clone <repositorio>
cd "DESARROLLO GESTION DE ESCRITORIO"
dotnet build CMPROYECTOSDESK.sln
```

Para usarlo a diario, doble clic en **`iniciar-cmproyectosdesk.cmd`**: compila y lanza CMPROYECTOSDESK
suelto de la consola. `dotnet run` también funciona, pero ata la aplicación a la ventana de
terminal y CMPROYECTOSDESK muere al cerrarla.

Para generar la versión distribuible:

```powershell
.\publicar.cmd
```

Deja en `artifacts\portable\` un `CMPROYECTOSDESK.exe` autónomo, sin dependencias, y —si Inno Setup
está instalado— un instalador en `artifacts\`.

---

## Cómo se usa

| Acción | Cómo |
|---|---|
| Abrir el panel | Ratón al borde izquierdo · `Ctrl+Alt+Espacio` · clic en el icono de la bandeja |
| Fijarlo | Botón de la chincheta en la cabecera |
| Cambiar el ancho | Arrastrar el borde interior del panel. Se recuerda |
| Crear una rama | Botón **Rama**; **+** la crea dentro de lo seleccionado |
| Añadir un recurso | Botón **Recurso** → archivo, carpeta, página web, programa o ventana abierta |
| Añadir arrastrando | Soltar archivos del Explorador, o una pestaña del navegador, sobre el panel |
| Abrir un recurso | Un clic sobre su nombre |
| Renombrar | Dos clics sobre el nombre, o `F2`. **Solo cambia la etiqueta del panel** |
| Reorganizar | Arrastrar dentro del árbol |
| Cerrar un recurso | Botón ⏻ de su fila. Cierre normal: si hay cambios sin guardar, el programa preguntará |
| Activar una rama entera | Botón ▷ de la rama, o su menú contextual |
| Buscar | Caja superior. Ignora tildes y busca en nombres, rutas y direcciones |
| Ajustes | Botón **Ajustes** del pie |

### Los colores de estado

| | Estado |
|---|---|
| 🟢 | Abierto y visible |
| 🔵 | Minimizado |
| ⚪ | Cerrado |
| 🟡 | Rama con solo una parte de sus elementos abiertos |
| 🟠 | Abriendo o cerrando |
| 🔴 | No se encuentra el destino, o error en la última operación |

---

## Cómo está construido

```
src/CMPROYECTOSDESK.Domain               Modelos y reglas puras. Sin dependencias.
src/CMPROYECTOSDESK.Application          Contratos y lógica de negocio. Sin WPF ni Win32.
src/CMPROYECTOSDESK.Persistence          SQLite: repositorios y migraciones versionadas.
src/CMPROYECTOSDESK.WindowsIntegration   Todo el P/Invoke. Ningún otro proyecto llama a Win32.
src/CMPROYECTOSDESK.App                  WPF, MVVM, raíz de composición.
tests/CMPROYECTOSDESK.Tests              137 pruebas.
```

La regla que sostiene la estructura: **la lógica que se puede probar sin abrir una ventana
vive en `Application`**. El cálculo de la posición del panel, la prevención de ciclos del
drag & drop, la comparación de rutas y direcciones, la agregación de estados de una rama y
el buscador son código puro, y por eso están cubiertos por pruebas de verdad y no por
comprobaciones a ojo.

Documentación técnica en [`docs/`](docs/):

| Documento | Contenido |
|---|---|
| [arquitectura.md](docs/arquitectura.md) | Capas, dependencias y por qué están así |
| [deteccion-de-ventanas.md](docs/deteccion-de-ventanas.md) | Cómo se enumeran, filtran y vinculan las ventanas |
| [apertura-y-duplicados.md](docs/apertura-y-duplicados.md) | Cómo se abre cada tipo y cómo se evita duplicar |
| [cierre-seguro.md](docs/cierre-seguro.md) | Por qué CMPROYECTOSDESK no mata procesos |
| [tema-de-windows.md](docs/tema-de-windows.md) | Detección del tema, acrílico y esquinas en Windows 10 |
| [drag-and-drop.md](docs/drag-and-drop.md) | Reordenación, ciclos y formatos de arrastre externo |
| [entorno-comun-de-datos.md](docs/entorno-comun-de-datos.md) | Acceso a CMPROYECTOSBIM, elección de proyecto y de dónde salen los módulos |
| [base-de-datos.md](docs/base-de-datos.md) | Esquema, migraciones y persistencia |
| [apis-win32.md](docs/apis-win32.md) | Lista completa de APIs nativas usadas y para qué |
| [anadir-tipos-de-recurso.md](docs/anadir-tipos-de-recurso.md) | Cómo extender CMPROYECTOSDESK con un tipo nuevo |

---

## Dónde guarda tus datos

```
%LOCALAPPDATA%\CMPROYECTOSDESK\
├── cmproyectosdesk.db      Jerarquía, recursos y ajustes (SQLite)
└── logs\           Registro con rotación diaria, 7 archivos como máximo
```

CMPROYECTOSDESK **no escribe nada junto a su ejecutable** ni fuera de esa carpeta, salvo la entrada
de arranque automático en `HKCU\...\Run` si la activas.

Para diagnosticar algo con detalle:

```powershell
$env:CMPROYECTOSDESK_LOG = 'debug'
```

---

## Límites conocidos

Estos no son fallos pendientes: son fronteras de lo que Windows permite, y conviene
conocerlas.

- **No se puede arrastrar una ventana al panel.** Windows no transporta ventanas al
  arrastrar, transporta datos. Para vincular una ventana existe **Recurso → Ventana
  abierta**, que la lista y la engancha. Arrastrar una *pestaña* de navegador sí funciona:
  eso sí son datos.

- **Las pestañas del navegador no se detectan como duplicadas.** Una pestaña no es una
  ventana y ningún navegador está obligado a informar de lo que tiene abierto. CMPROYECTOSDESK
  detecta duplicados de forma exacta en carpetas (preguntando al Explorador) y en programas
  (por proceso); en documentos usa el título de la ventana, que funciona casi siempre y se
  marca internamente como heurística. Para páginas web no se intenta.

- **Las ventanas de programas ejecutados como administrador se pueden guardar y recordar,
  pero no minimizar ni cerrar.** Windows lo impide entre procesos de distinto nivel (UIPI).
  CMPROYECTOSDESK se ejecuta sin elevar a propósito: elevarlo lo dejaría fuera del arrastrar y
  soltar desde el Explorador, que se usa mucho más. Cuando ocurre, se dice; no se falla en
  silencio.

- **Sin Mica ni esquinas redondeadas nativas en Windows 10.** No existen en esa versión.
  El fondo se resuelve con acrílico y las esquinas recortando la región de la ventana.

---

## Estado

MVP completo según el §26 de la especificación. Fuera del alcance de esta versión, con la
arquitectura preparada para ello: sincronización en la nube, colaboración, extensión de
navegador para detectar pestañas, miniaturas, etiquetas e importación/exportación.
