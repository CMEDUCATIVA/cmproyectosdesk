# Cierre seguro

## El principio

**CMPROYECTOSDESK nunca mata un proceso por su cuenta.** Cerrar un recurso envía `WM_CLOSE`, que es
exactamente el mismo mensaje que Windows manda al pulsar la equis de la ventana. A partir
de ahí decide la aplicación: puede cerrarse, puede preguntar si guardar los cambios, o
puede negarse.

Esto no es una precaución exagerada. CMPROYECTOSDESK existe para cerrar cosas en bloque —una rama
entera, un espacio de trabajo completo— y una herramienta que cierra diez programas de
golpe sin respetar sus diálogos de guardado destruiría trabajo del usuario en su primera
semana de uso.

## Cómo se implementa

```
PostMessage(hwnd, WM_CLOSE)     ← no SendMessage
   │
   ├─ la ventana desaparece      → Closed
   │
   ├─ sigue viva al agotarse     → StillOpen  (probablemente hay un diálogo esperando)
   │  el tiempo de espera
   │
   └─ Windows rechaza el envío   → Denied     (proceso elevado)
```

**Se usa `PostMessage` y no `SendMessage`.** `SendMessage` no vuelve hasta que la ventana
procesa el mensaje; si la aplicación abre un diálogo de «¿guardar cambios?», CMPROYECTOSDESK se
quedaría bloqueado esperando a que el usuario responda, con su propia interfaz congelada.

Después se comprueba `IsWindow` cada 150 ms hasta agotar el tiempo configurado (8 segundos
por defecto, ajustable entre 1 y 60).

**Si el tiempo se agota, no se insiste.** Mandar más mensajes de cierre solo apilaría
diálogos encima del que ya está esperando. Se informa al usuario, con el nombre del
elemento concreto:

> No se pudo cerrar «Informe trimestral».
> Es probable que tenga un documento pendiente de guardar y esté esperando tu respuesta.

Y, muy importante: **la ficha se queda en el panel pase lo que pase**. Cerrar un recurso
nunca lo elimina de la jerarquía. Eso es lo que permite reconstruir el espacio de trabajo
después.

## El cierre forzado

Existe, porque a veces hace falta. Pero:

1. **Está desactivado de fábrica.** `AllowForceClose` es `false` por defecto.
2. **Si está desactivado, la orden se ignora y se registra**, no se ejecuta a medias.
3. La casilla de los ajustes va acompañada de la advertencia de lo que implica, en el
   propio panel y en color de aviso.
4. Aun activada, cada uso concreto pide confirmación.

## Cerrar una rama entera

`BranchActivationService.CloseAllAsync` recorre los recursos y pide el cierre normal de
cada uno. Los que no se cierren se acumulan y se presentan juntos al final:

> Algunos elementos no se han cerrado:
> • No se pudo cerrar Informe trimestral. Puede haber cambios sin guardar.
> • Windows no permitió cerrar Editor del sistema.

Esa lista es la diferencia entre «algo ha fallado» y «este archivo concreto te está
esperando». Al desactivar una rama se ofrece siempre la alternativa de **minimizar todo**,
que no cierra nada y libera la pantalla igual.
