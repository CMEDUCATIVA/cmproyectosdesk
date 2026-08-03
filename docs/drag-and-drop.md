# Arrastrar y soltar

## Dentro del árbol

### Dónde se va a soltar

La fila bajo el cursor se divide en tres franjas:

```
┌─────────────────────────┐
│  30 %  insertar encima  │  ← línea de inserción
├─────────────────────────┤
│  40 %  entrar dentro    │  ← recuadro alrededor de la rama
├─────────────────────────┤
│  30 %  insertar debajo  │  ← línea de inserción
└─────────────────────────┘
```

En una hoja no existe «dentro», así que la fila se parte por la mitad: encima o debajo.

El alto de la franja se calcula descontando el contenedor de los hijos. Sin eso, un
`TreeViewItem` desplegado mide lo que mide **toda su rama**, y la línea de inserción se
dibujaría al final de la rama entera en vez de justo debajo del elemento apuntado.

### El indicador

Se dibuja en la capa de adornos, no dentro del árbol. Si el indicador ocupara espacio real,
empujaría el contenido y el destino se movería justo cuando el usuario apunta a él.

Verde de acento si el destino es válido, rojo si no. **El color lo decide el mismo cálculo
que después ejecutará el movimiento**, así que lo que se ve al arrastrar y lo que ocurre al
soltar no pueden discrepar.

### Auto-desplegado

Mantener el arrastre 700 ms sobre una rama contraída con hijos la despliega, para poder
seguir bajando sin soltar.

### Prevención de ciclos

`TreeOperations.PlanMove` rechaza, con un motivo legible para el usuario:

| Situación | Mensaje |
|---|---|
| Una rama dentro de sí misma | «Una rama no puede contenerse a sí misma.» |
| Una rama dentro de su descendencia | «No se puede mover una rama dentro de uno de sus descendientes.» |
| Cualquier cosa dentro de una hoja | «Solo las ramas pueden contener otros elementos.» |
| El nodo ya no existe | «El nodo que se mueve ya no existe.» |

La comprobación de descendencia recorre la cadena de padres del destino buscando el nodo
que se mueve. `TreeSnapshot.AncestorsOf` lleva además un tope de seguridad: si un ciclo
llegara a colarse en la base de datos, el recorrido se detiene en vez de girar para siempre.

### El orden

Las posiciones se asignan con huecos de 100 en 100. Añadir al final no toca a nadie; un
movimiento renumera solo la lista de hermanos de destino, que es corta.

El índice de inserción se calcula sobre los hermanos **sin** el nodo que se mueve. Sin esa
exclusión, mover un elemento hacia abajo dentro de su propia rama lo dejaría una posición
más arriba de lo pedido.

Todo el movimiento se guarda **en una única transacción, al soltar**. Un corte de luz nunca
deja el árbol a medias, y no hay que cerrar la aplicación para que se conserve.

## Desde fuera del panel

Windows no transporta ventanas al arrastrar: transporta **datos**. Por eso arrastrar una
ventana de navegador hasta el panel no produce ningún evento —no es que CMPROYECTOSDESK no escuche,
es que no existe—, mientras que arrastrar una **pestaña** sí funciona.

`DragDataReader` entiende cuatro formatos, del más específico al más genérico:

| Formato | Origen | Contenido |
|---|---|---|
| `text/x-moz-url` | Firefox | URL **y título de la pestaña**, separados por salto de línea |
| `UniformResourceLocatorW` | Chrome, Edge, Brave, Vivaldi | URL en Unicode, terminada en cero |
| `UniformResourceLocator` | Aplicaciones antiguas | Lo mismo en ANSI |
| `FileDrop` | Explorador de Windows | Rutas de archivos y carpetas, admite selección múltiple |
| Texto plano | Cualquiera | Se acepta si es una dirección http o https válida |

Los formatos de URL llegan como **flujos con la cadena terminada en cero**, no como texto:
hay que leerlos a mano y cortar por el terminador. Firefox es el único que envía también el
título, así que se prueba primero: da el mejor nombre inicial.

Al soltar sobre una hoja, el recurso entra en la rama que la contiene, y es esa rama la que
se resalta — el destino real siempre está a la vista.
