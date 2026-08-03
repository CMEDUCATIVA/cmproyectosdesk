# Base de datos y persistencia

## Dónde y qué

```
%LOCALAPPDATA%\CMPROYECTOSDESK\cmproyectosdesk.db
```

SQLite en modo WAL. Se guarda ahí y no junto al ejecutable para que CMPROYECTOSDESK funcione igual
instalado en Archivos de programa que ejecutado en modo portable.

## Esquema

```sql
Nodes            Id, ParentId, NodeType, CustomName, OriginalName, Icon, Color,
                 SortOrder, IsExpanded, CreatedAt, UpdatedAt

Resources        Id, NodeId, ResourceType, Path, Url, ExecutablePath, Arguments,
                 WorkingDirectory, PreferredApplication, BrowserProfile,
                 OpenBehavior, CloseBehavior, LastKnownWindowHandle,
                 LastKnownProcessId, LastKnownProcessName, LastKnownWindowTitle,
                 LastOpenedAt, LastClosedAt, OpenInAppMode, OpenInPrivateWindow

WindowLayouts    Id, ResourceId, MonitorId, X, Y, Width, Height, WindowState, DpiScale

Settings         Key, Value

Tags             Id, Name, Color
NodeTags         NodeId, TagId
```

### Decisiones del esquema

**Claves primarias GUID en texto, no enteros autoincrementales.** El árbol se exporta,
se importa y se fusiona entre equipos; con enteros, cualquier fusión provocaría colisiones.

**`ParentId` se autorreferencia con `ON DELETE CASCADE`.** Borrar una rama se lleva toda su
descendencia y sus recursos sin una sola línea de código recursivo. Requiere
`PRAGMA foreign_keys = ON`, que está desactivado por defecto en cada conexión y por eso se
activa siempre al abrirla.

**Índice único en `Resources(NodeId)`.** Un nodo tiene como mucho un recurso, y eso lo
garantiza la base de datos, no solo el código. Además permite el `ON CONFLICT(NodeId) DO
UPDATE` que hace que guardar dos veces el mismo nodo actualice en vez de duplicar.

**Índice en `Nodes(ParentId, SortOrder)`.** El árbol se lee siempre por rama y en orden;
este índice sostiene esa lectura.

**Índices en `Resources(Path)` y `Resources(Url)`.** Son los que resuelven «¿ya tengo esto
guardado?».

**Fechas en ISO 8601 con desfase horario.** La base es legible con cualquier herramienta y
no depende de la zona del equipo.

## Migraciones

El versionado se apoya en `PRAGMA user_version`, que SQLite guarda en la cabecera del
propio archivo. No hace falta tabla de control ni ORM.

```
src/CMPROYECTOSDESK.Persistence/Migrations/
├── 001_esquema_inicial.sql
└── 002_modos_de_navegador.sql
```

Cada archivo va incrustado en el ensamblado y se aplica **una sola vez, en orden y dentro
de una transacción**. Si una migración falla, se revierte entera: la base nunca queda en un
estado intermedio.

El orden lo da el número del nombre, no el alfabeto, para que `010` vaya después de `009` y
no entre `001` y `002`.

Para añadir una migración: crear `003_lo_que_sea.sql` en esa carpeta. Se incrusta sola por
el comodín del `.csproj` y se aplica en el siguiente arranque.

## Qué se guarda y cuándo

| Cambio | Cuándo se escribe |
|---|---|
| Crear, renombrar, eliminar | Inmediatamente |
| Mover con drag & drop | Al soltar, en una transacción |
| Expandir o contraer una rama | Inmediatamente, sin recargar el árbol |
| Ancho del panel | Al soltar el tirador |
| Ajustes | Al pulsar «Guardar» |
| Última apertura, handle aprendido | Tras abrir o actuar sobre el recurso |

**El estado (abierto, minimizado, cerrado) no se guarda nunca.** Se calcula preguntando al
sistema. Lo que sí se guarda —último handle, último proceso— son pistas para encontrar la
ventana más rápido, y se verifican antes de creerlas.

## Los ajustes

Se guardan como pares clave/valor y no como un bloque serializado. Así, añadir una opción
nueva no obliga a migrar nada, y un ajuste corrupto o ausente se resuelve con su valor por
defecto en lugar de tirar abajo toda la configuración.

```
panel.edge          panel.monitor        panel.width        panel.mode
panel.animationMs   edge.hotZoneWidth    edge.showDelayMs   edge.hideDelayMs
edge.enabled        hotkey               startup.withWindows
startup.policy      behavior.defaultOpen behavior.allowForceClose
behavior.gracefulCloseSeconds
```

## Rendimiento

El árbol se carga entero de una vez, con un `LEFT JOIN` a los recursos. Una jerarquía de
miles de nodos son unos cientos de kilobytes, y tenerla completa en memoria evita ir a
disco cada vez que se despliega una rama. La prueba `ArbolGrande_SeCargaEnUnTiempoRazonable`
verifica que 201 nodos se cargan por debajo de 1,5 segundos.
