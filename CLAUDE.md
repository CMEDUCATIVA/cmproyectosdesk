# Reglas de trabajo en este proyecto

Esto no es documentación: son las reglas que sigue quien toca este código, persona o IA.
Van primero porque el proyecto ya se torció una vez por no tenerlas escritas —cuatro
archivos habían pasado de las seiscientas líneas cada uno— y hubo que repartirlos.

## 1. Un archivo, un asunto

**Límite: 400 líneas.** Al pasar de ahí, el archivo se reparte antes de seguir añadiendo
nada. No se negocia con «es que esto va junto»: si va junto de verdad, se reparte por
asuntos y el compilador lo vuelve a unir.

Las tres formas de repartir, por orden de preferencia:

1. **Clases distintas**, cuando son responsabilidades distintas. Es la buena: separa de
   verdad. Ejemplo: `WindowContentResolver` decide qué es una ventana; `ExplorerFolderReader`
   habla COM con el shell; `BrowserTabReader` habla con la capa de accesibilidad. Antes eran
   uno solo de 618 líneas.
2. **Clases parciales por asunto**, cuando de verdad es un mismo objeto con muchas caras.
   `PanelViewModel` es el estado del panel entero y no se puede trocear en objetos sin
   inventar acoplamientos; se reparte en `PanelViewModel.Adding.cs`, `.Actions.cs`,
   `.Search.cs`, `.Linking.cs`, `.Environment.cs`, `.States.cs`, `.Tree.cs`.
3. **Diccionarios de recursos**, en XAML, para separar el «cómo se ve» del «qué hay».

## 2. Los estilos no viven con la disposición

En XAML, la vista dice **qué** hay en pantalla y en qué orden. Los estilos, plantillas de
control y conversores van a `Views/Resources/*.xaml` y se traen con `MergedDictionaries`.

Excepción medida, no por gusto: una plantilla que lleve dentro **controladores de eventos**
—como el cuadro de edición del nombre— no puede vivir en un diccionario suelto sin darle
código propio. Esas se quedan en la vista.

## 3. Las capas no se saltan

```
Domain  ←  Application  ←  { Persistence, WindowsIntegration }  ←  App
```

- **Ni un `DllImport` fuera de `WindowsIntegration/Native/NativeMethods.cs`.** Ni uno.
- **Ni una referencia a WPF** (`System.Windows`) en `Domain`, `Application` ni `Persistence`.
- Todo lo que toque el sistema —ventanas, procesos, shell, navegadores— entra por una
  interfaz declarada en `Application/Abstractions`. Es lo que permite probar la lógica sin
  abrir una ventana.

Las dos primeras se pueden comprobar en un segundo, y conviene hacerlo antes de dar algo por
terminado:

```bash
grep -rn "DllImport" src --include=*.cs | grep -v NativeMethods      # debe salir vacío
grep -rn "using System.Windows" src/CMPROYECTOSDESK.Domain src/CMPROYECTOSDESK.Application src/CMPROYECTOSDESK.Persistence
```

## 4. Medir, no suponer

Cuando algo depende del sistema —dónde cuelga la barra de direcciones de Chrome, cuánto
tarda una pestaña en repintarse, si un navegador está marcado como predeterminado—, **se
mide en la máquina y el número se escribe en el comentario**. Media docena de errores de
este proyecto venían de suposiciones razonables y falsas.

Si una medición desmiente lo que uno creía, se dice. No se maquilla.

## 5. Los comentarios explican por qué, no qué

El código ya dice qué hace. El comentario dice **por qué es así y no de la otra forma**, y
sobre todo qué pasó cuando se hizo de la otra forma. Un comentario que repite el nombre del
método sobra.

## 6. Nada se da por terminado sin pruebas en verde

`dotnet test` antes de publicar; `publicar.cmd` no publica si falla algo. Cada corrección de
un fallo real deja una prueba que lo fija, con el nombre en español diciendo qué se espera.

Una prueba que dependa del equipo —el navegador predeterminado, los iconos del shell— se
marca como tal y se salta con elegancia si el equipo no la cumple; nunca se deja parpadear.

## 7. Textos al usuario, en español y sin jerga

Los mensajes, botones y avisos hablan como una persona: «No se pudo cerrar Word porque tiene
cambios sin guardar», no «Error 0x80070005». El código y los comentarios, también en
español.
