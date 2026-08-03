# Arquitectura

## Las capas y por qué están así

```
┌──────────────────────────────────────────────────────────────┐
│  CMPROYECTOSDESK.App            WPF · MVVM · raíz de composición     │
│  ┌────────────────────────────────────────────────────────┐  │
│  │  CMPROYECTOSDESK.WindowsIntegration    todo el P/Invoke         │  │
│  │  CMPROYECTOSDESK.Persistence           SQLite                   │  │
│  │  ┌──────────────────────────────────────────────────┐   │  │
│  │  │  CMPROYECTOSDESK.Application    contratos y lógica       │   │  │
│  │  │  ┌────────────────────────────────────────────┐  │   │  │
│  │  │  │  CMPROYECTOSDESK.Domain    modelos y reglas puras  │  │   │  │
│  │  │  └────────────────────────────────────────────┘  │   │  │
│  │  └──────────────────────────────────────────────────┘   │  │
│  └────────────────────────────────────────────────────────┘  │
└──────────────────────────────────────────────────────────────┘
```

Las flechas de dependencia apuntan siempre hacia dentro. `Domain` no conoce a nadie;
`Application` conoce a `Domain`; `Persistence` y `WindowsIntegration` implementan
contratos de `Application` sin conocerse entre sí; `App` es el único que los ve a todos, y
solo para enchufarlos.

### La regla que sostiene todo

**Lo que se puede probar sin abrir una ventana, vive en `Application`.**

No es purismo. Es que en esta aplicación los errores caros no están en la interfaz sino en
cálculos silenciosos: una comparación de rutas que falla y abre dos veces el mismo
documento; una prevención de ciclos que se olvida de un caso y corrompe el árbol; una
conversión de escala que coloca el panel diez píxeles fuera. Todo eso es aritmética y
comparación de cadenas, así que se saca de la vista y se cubre con pruebas:

| Componente | Qué decide | Pruebas |
|---|---|---|
| `PanelGeometry` | Dónde va el panel y la zona sensible, con DPI y multimonitor | `PanelGeometryTests` |
| `TreeOperations` | Si un movimiento es válido y cómo queda el orden | `TreeOperationsTests` |
| `PathNormalizer` / `UrlNormalizer` | Si dos recursos son el mismo | `NormalizerTests` |
| `ResourceFactory` | Qué tipo de recurso es cada cosa | `ResourceFactoryTests` |
| `ResourceStateService` | El estado global de una rama | `ResourceStateTests` |
| `NodeSearch` | Qué encuentra el buscador | `NodeSearchTests` |

## Servicios principales

### Application

| Servicio | Responsabilidad |
|---|---|
| `TreeManagementService` | Único punto por el que pasa cualquier cambio de la jerarquía |
| `TreeSnapshot` | Vista inmutable del árbol construida desde la lista plana |
| `TreeOperations` | Reglas del movimiento: validez, ciclos, orden |
| `ResourceStateService` | Estado real de cada recurso y agregado de las ramas |
| `ResourceActionService` | Qué hace el botón inteligente según el estado |
| `BranchActivationService` | Una rama como espacio de trabajo completo |
| `NodeSearch` | Búsqueda sin tildes por nombre, ruta y dirección |
| `SampleTreeSeeder` | Estructura de ejemplo en la primera ejecución |

### WindowsIntegration

| Servicio | Responsabilidad |
|---|---|
| `MonitorService` | Monitores, áreas de trabajo y escala real |
| `SystemThemeWatcher` | Tema de Windows y sus cambios en caliente |
| `EdgeActivationService` | Hook de ratón para detectar el borde |
| `GlobalHotkeyService` | Atajo global |
| `PanelWindowEffects` | Acrílico, esquinas y colocación de la ventana |
| `WindowScannerService` | Enumeración y filtrado de ventanas |
| `WindowMatchingService` | Re-vinculación de una ventana guardada |
| `WindowControlService` | Restaurar, minimizar, cerrar, posición |
| `ShellResourceLauncher` | Apertura de archivos, carpetas, páginas y programas |
| `OpenResourceLocator` | Si un recurso ya está abierto |
| `ShellIconProvider` | Iconos reales del shell, con caché |
| `BrowserCatalog` | Navegadores y perfiles instalados |
| `StartupRegistrationService` | Arranque con Windows |

## Decisiones que conviene conocer

**El estado nunca se guarda, se calcula.** La base de datos guarda el último handle y el
último proceso conocidos, pero son pistas: antes de usarlas se verifican contra el sistema.
Un handle guardado que ahora pertenece a otro programa se descarta. Esto responde
directamente al requisito de «no depender únicamente del estado almacenado».

**La vista se reconstruye entera tras cada cambio.** Con miles de nodos es instantáneo, y
es mucho más difícil de romper que ir parcheando el árbol nodo a nodo.

**Nada se hace con `new` fuera de la raíz de composición.** Todos los servicios se
registran en `ServiceRegistration` y se inyectan. La única excepción son las ventanas de
diálogo, que crea `DialogService` — y por eso el modelo de vista nunca abre ventanas.

**El panel no se oculta mientras hay un diálogo abierto.** `DialogService` lleva la cuenta
de los diálogos activos y `PanelController` la consulta. Sin eso, elegir un archivo haría
desaparecer el panel a mitad de la tarea.
