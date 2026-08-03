# Añadir un tipo de recurso nuevo

Ejemplo: añadir **«Consulta de base de datos»**, que abre un archivo `.sql` en una
herramienta concreta.

## 1. Declarar el tipo

`src/CMPROYECTOSDESK.Domain/Enums.cs`

```csharp
public enum ResourceType
{
    // …
    DatabaseQuery = 13,   // el número nuevo va al final: los anteriores están en la base de datos
}
```

**Nunca se reordenan ni se reutilizan los valores existentes.** Se guardan como enteros, y
cambiarlos reinterpretaría los recursos que el usuario ya tiene.

## 2. Reconocerlo

`src/CMPROYECTOSDESK.Application/Services/ResourceFactory.cs`

```csharp
private static readonly Dictionary<string, ResourceType> TypesByExtension = new(...)
{
    // …
    [".sql"] = ResourceType.DatabaseQuery,
};
```

Y su prueba en `tests/CMPROYECTOSDESK.Tests/ResourceFactoryTests.cs`:

```csharp
[InlineData(@"C:\consultas\ventas.sql", ResourceType.DatabaseQuery)]
```

## 3. Darle icono

`src/CMPROYECTOSDESK.App/ViewModels/NodeViewModel.cs`

```csharp
private static SymbolRegular IconForResource(ResourceType type) => type switch
{
    // …
    ResourceType.DatabaseQuery => SymbolRegular.Database24,
    _ => SymbolRegular.Document24,
};
```

Si el archivo existe en disco, el icono real del shell tiene prioridad sobre este símbolo;
el símbolo es el repliegue.

## 4. Decidir cómo se abre

`src/CMPROYECTOSDESK.WindowsIntegration/ShellResourceLauncher.cs`

```csharp
return resource.ResourceType switch
{
    ResourceType.WebPage => LaunchWebPage(resource, options),
    ResourceType.Folder => LaunchFolder(resource),
    ResourceType.DatabaseQuery => LaunchDocument(resource),   // ← respeta la asociación del usuario
    _ => LaunchDocument(resource),
};
```

Si con `LaunchDocument` basta —y suele bastar, porque respeta la asociación del sistema y
la aplicación preferida que el usuario haya fijado— no hace falta tocar nada aquí.

## 5. Decidir cómo se detecta que ya está abierto

`src/CMPROYECTOSDESK.WindowsIntegration/OpenResourceLocator.cs`

```csharp
private OpenResourceMatch? Find(WorkspaceResource resource) => resource.ResourceType switch
{
    ResourceType.Folder or ResourceType.VsCodeProject => FindExplorerWindow(resource.Path),
    ResourceType.Application or ResourceType.CustomCommand => FindRunningApplication(resource),
    ResourceType.WebPage => null,
    _ => FindDocumentWindow(resource.Path),   // ← por título; suficiente para un .sql
};
```

**Si no hay forma fiable de detectarlo, devuelve `null`.** Es mejor abrir de más que
afirmar algo falso: una detección que acierta a medias hace que el usuario deje de confiar
también en las que sí son exactas.

## 6. Comprobar si el destino existe

`OpenResourceLocator.TargetExists` ya cubre archivos y carpetas por sus casos genéricos.
Solo hay que tocarlo si el tipo nuevo no vive en el disco.

## 7. Ofrecerlo en la interfaz

Si el tipo necesita su propia alta —como la tienen las páginas web o las ventanas—, hay que
añadir:

1. Un comando en `PanelViewModel` (`[RelayCommand] private async Task AddDatabaseQueryAsync(...)`)
2. Su entrada en el menú del botón **Recurso** y en el menú contextual, en
   `TreeExplorerView.xaml`
3. Si hace falta un diálogo, una ventana nueva y su método en `DialogService`

Si se da de alta como archivo normal, no hay que tocar nada: **Recurso → Archivo** ya lo
clasificará por su extensión.

## Lo que no hay que tocar

- **La base de datos.** `ResourceType` se guarda como entero; un valor nuevo no necesita
  migración.
- **El árbol.** No sabe nada de tipos de recurso.
- **El escáner y el control de ventanas.** Trabajan con ventanas, no con tipos.

## La lista de comprobación

- [ ] Valor nuevo al final del enumerado
- [ ] Extensión reconocida en `ResourceFactory`
- [ ] Prueba de clasificación
- [ ] Icono de repliegue
- [ ] Ruta de apertura decidida
- [ ] Detección de duplicados decidida —**incluido decidir que no la hay**
- [ ] `dotnet test` en verde
