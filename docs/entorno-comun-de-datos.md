# Entorno común de datos

La barra `ENTORNO COMÚN DE DATOS` encabeza el panel y de ella cuelgan los módulos del
proyecto con el que se está trabajando en CMPROYECTOSBIM. Este documento explica cómo se
entra, de dónde salen los proyectos y por qué los módulos no vienen de donde parecería
lógico que vinieran.

## Iniciar sesión

El acceso se hace en un **navegador incrustado** (WebView2, el mismo motor de Edge que ya
trae Windows), no en un formulario propio. La razón es sencilla: así CMPROYECTOSDESK no ve
ni guarda nunca una contraseña. El usuario escribe sus credenciales en la página del propio
entorno, exactamente igual que en su navegador de siempre.

Lo único que queda en el equipo es la sesión del navegador, en:

```
%LOCALAPPDATA%\CMPROYECTOSDESK\sesion-entorno\
```

Cerrar sesión desde **Ajustes → Entorno común de datos → Sesión** borra esa carpeta. No hay
nada más que borrar.

### La sesión se alarga a propósito

La cookie de sesión del entorno es de las que mueren al cerrarse el navegador. Aquí el
navegador es una ventana que se abre y se cierra, así que sin más la sesión no sobreviviría
ni a cerrar el diálogo. Al detectar que hay sesión iniciada se reescribe esa cookie con
treinta días de caducidad (`EnvironmentAccessWindow.PersistSessionAsync`). Es lo que hace
que el inicio de sesión sea de verdad una sola vez.

### Dos accesos seguidos

`cmproyectos.cmeducativa.es` está detrás de autenticación HTTP del propio servidor, así que
aparecen **dos** peticiones de credenciales encadenadas: primero la del servidor y después
la del entorno. La cabecera de la ventana lo dice para que no se confundan con un intento
fallido.

La del servidor la pide CMPROYECTOSDESK con su propio diálogo (`ServerCredentialsWindow`) en
vez de dejar el que trae el navegador. El motivo es que el navegador no la conserva de una
apertura a la siguiente —la guarda en memoria y la pierde al cerrar la ventana—, así que
habría que escribirla en cada acceso. Con diálogo propio el usuario decide si quiere
recordarla, y si dice que sí se guarda cifrada con DPAPI en ámbito de usuario
(`ServerCredentialStore`): solo se puede descifrar desde esa cuenta de Windows y ese equipo.

Es la **única** contraseña que la aplicación llega a almacenar. Si el servidor vuelve a
pedirla, se entiende que la guardada ya no vale: se borra y se pregunta de nuevo.

## Elegir proyecto

Con sesión iniciada, la ventana pregunta a la API por los proyectos visibles para ese
usuario:

```
GET /api/v3/users/me          → ¿quién soy?  (sin «login» = nadie, hay que entrar)
GET /api/v3/projects?...      → lista, paginada de 100 en 100
```

Las peticiones **las lanza el navegador incrustado**, no un cliente HTTP propio. Así viajan
con la sesión recién iniciada y la lista es exactamente la que ese usuario puede ver, sin
tener que manejar ni almacenar credenciales por nuestra cuenta.

Detalle de implementación: `ExecuteScriptAsync` no espera a las promesas —devolvería el
objeto de la promesa, no su resultado—, así que el script hace `fetch` y devuelve la
respuesta por `postMessage`, que sí llega cuando la petición ha terminado
(`EnvironmentAccessWindow.ProbeAsync`).

La lectura del JSON vive aparte, en `EnvironmentApi`, sin nada de red ni de interfaz: eso
permite probarla sin levantar un servidor ni una ventana, y es lo que cubren las pruebas de
`EnvironmentApiTests`.

### El navegador no puede estar oculto

Medido en este equipo: con el control WebView2 en `Collapsed`, la navegación no termina y
`NavigationCompleted` no llega nunca, aunque el servidor responda en dos décimas. Por eso el
navegador está a la vista desde antes de navegar y solo se oculta al pasar a la lista de
proyectos, cuando ya no tiene que ejecutar nada.

## Los módulos: se leen del menú, no se suponen

Dos hechos obligan a hacerlo así:

> **1. La API v3 no expone qué módulos tiene activos un proyecto.**

Comprobado en el representer del propio repositorio
(`lib/api/v3/projects/project_representer.rb`): un proyecto publica `id`, `identifier`,
`name`, `active`, `public`, `description`, fechas y estado, y enlaces a paquetes de trabajo,
categorías, versiones, miembros, tipos, esquema y almacenamientos. No hay ningún campo ni
enlace de módulos habilitados.

> **2. Esta instalación tiene módulos propios que no existen en OpenProject original.**

Medido en `cmproyectos.cmeducativa.es`, proyecto `cmeducativa`: IA colaborativa, Gestor de
Costos, Gestor PDF, WhatsApp, Contactos, Email, Registro de Asistencia. Ninguna lista escrita
de antemano podía acertar, y de hecho la primera versión mostró diecisiete módulos genéricos
que no eran los del proyecto.

Por eso, al elegir proyecto, el navegador incrustado lo abre y **lee su menú lateral**
(`EnvironmentSidebar`): nombres y direcciones reales, ya filtrados por los permisos del
usuario. En la comprobación con el proyecto `cmeducativa` salieron sus 25 módulos, en su
orden, desde «Resumen» hasta «Configuración del proyecto».

El guion que recorre el menú solo recoge; filtrar se hace en C#, donde se puede probar sin
navegador (`EnvironmentSidebarTests`). El criterio: quedarse con los enlaces menos anidados
—el primer nivel, lo que se ve sin desplegar—, descartar lo que no lleva a `/projects/` y
quitar repetidos conservando el orden.

Ni una sola llamada a GitHub, ni ningún token dentro del producto: la fuente es la propia
instalación del usuario.

**Si el menú no se puede leer, no se inventa nada.** Se avisa y se deja el árbol como estaba.
Es preferible quedarse sin módulos a llenar el panel de enlaces que no son los de ese
proyecto, que fue exactamente el problema que había antes.

## Cambiar de proyecto

Tres caminos, todos al mismo sitio:

- el botón `⟳` a la derecha de la barra;
- el primer clic en la barra cuando aún no hay proyecto elegido;
- menú contextual → **Cambiar de proyecto del entorno…**

Y para releer los módulos del proyecto que ya está puesto —cuando en CMPROYECTOSBIM se
activa o se quita alguno—, menú contextual → **Volver a leer los módulos del proyecto**. Va
al mismo sitio pero se salta la lista de proyectos.

Ambas cosas **reemplazan** lo que hubiera bajo la barra: es la única operación que deshace
los cambios del usuario en esa rama, y por eso nunca ocurre sola.
