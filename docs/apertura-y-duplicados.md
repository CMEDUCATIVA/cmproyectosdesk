# Apertura de recursos y detección de duplicados

## Cómo se abre cada cosa

`ShellResourceLauncher` usa `UseShellExecute` siempre que puede, que significa respetar las
asociaciones del usuario. Si alguien abre los PDF con Acrobat y no con Edge, CMPROYECTOSDESK no
tiene por qué opinar.

| Tipo | Cómo se abre |
|---|---|
| Archivo | `ShellExecute` de la ruta. Si el recurso tiene aplicación preferida, se lanza esa con la ruta como argumento |
| Carpeta | `explorer.exe "ruta"` explícitamente, para que siempre abra una ventana del Explorador |
| Programa | Su ejecutable, con argumentos y directorio de trabajo propios |
| Página web | El navegador configurado, o `ShellExecute` de la URL si no hay ninguno |

### Navegadores

Los instalados se leen de `HKLM\SOFTWARE\Clients\StartMenuInternet` y su equivalente por
usuario. Es donde Windows lleva décadas anotando los navegadores registrados, y la única
forma fiable de enumerarlos sin dar por hecho qué hay instalado.

Los perfiles de los navegadores basados en Chromium se leen de su archivo `Local State`,
el mismo que usa el propio navegador. Firefox no admite perfiles por línea de comandos de
la misma forma, así que se declara sin perfiles en lugar de ofrecer algo que no funcionaría.

| Opción | Chromium | Firefox |
|---|---|---|
| Perfil | `--profile-directory="Profile 2"` | no disponible |
| Modo aplicación | `--app=URL` | no disponible |
| Ventana privada | `--incognito` (Edge: `--inprivate`) | `-private-window` |

## No abrir duplicados

Antes de abrir nada, `OpenResourceLocator` intenta averiguar si ya está abierto. **La
fiabilidad no es la misma para todos los tipos, y el código no finge que lo sea**: cada
coincidencia se etiqueta con su grado de certeza.

| Tipo | Método | Certeza |
|---|---|---|
| Carpeta | Automatización COM del Explorador (`Shell.Application` → `Windows()` → `LocationURL`) | **Exacta** — es la ruta real de cada ventana |
| Programa | Procesos vivos con ese ejecutable y ventana principal | **Alta** |
| Documento | Ventana cuyo título contiene el nombre del archivo | **Heurística** |
| Página web | No se intenta | — |

### Por qué las páginas web no

Una pestaña no es una ventana. Ningún navegador está obligado a informar de lo que tiene
abierto, y las vías indirectas —leer la barra de direcciones por automatización de
interfaz, adivinar por el título— fallan con perfiles múltiples, ventanas agrupadas o
pestañas en segundo plano.

Se puede resolver bien, pero con una extensión de navegador que informe activamente. La
interfaz `IOpenResourceLocator` está preparada para enchufarla sin tocar el resto. Mientras
tanto, prometer una detección que acertaría a medias sería peor que no ofrecerla: el
usuario dejaría de confiar en el resto de las detecciones, que sí son exactas.

## Comparar rutas y direcciones

Comparar cadenas tal cual no sirve: Windows trata como la misma ruta cosas escritas de
forma distinta, y la web sirve la misma página de mil maneras.

**Rutas** (`PathNormalizer`): se resuelve la ruta completa, se quitan las comillas y la
barra final —salvo en la raíz de una unidad—, y se compara ignorando mayúsculas.

**Direcciones** (`UrlNormalizer`): esquema y host en minúsculas, `www.` fuera, barra final
fuera, ancla ignorada, parámetros ordenados y **parámetros de seguimiento descartados**
(`utm_*`, `gclid`, `fbclid`, `msclkid`, `mc_cid`, `mc_eid`).

El criterio, con ejemplos de las pruebas:

| | |
|---|---|
| `ejemplo.com/p` = `www.ejemplo.com/p` | El «www» no cambia la página |
| `ejemplo.com/p?a=1` = `ejemplo.com/p?a=1&utm_source=correo` | El seguimiento no cambia la página |
| `ejemplo.com/p#uno` = `ejemplo.com/p#dos` | El ancla no cambia el documento abierto |
| `ejemplo.com/p?id=1` ≠ `ejemplo.com/p?id=2` | Un parámetro con significado sí |
| `http://ejemplo.com` ≠ `https://ejemplo.com` | El esquema importa |

## Qué hacer cuando ya está abierto

Se configura por recurso, con un valor por defecto general en los ajustes:

- **Traer al frente** — restaura y activa lo que ya hay.
- **Abrir otra instancia** — se salta la comprobación.
- **Preguntar** — solo muestra el diálogo **si de verdad hay algo abierto**. Si no lo hay,
  abre directamente en vez de molestar con una pregunta sin contenido.
