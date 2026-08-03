using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using CMPROYECTOSDESK.App.Services;
using CMPROYECTOSDESK.App.Views;
using CMPROYECTOSDESK.Application.Abstractions;
using CMPROYECTOSDESK.Application.Services;
using CMPROYECTOSDESK.Domain;
using CMPROYECTOSDESK.WindowsIntegration;

namespace CMPROYECTOSDESK.App.ViewModels;

/// <summary>Filtro de busqueda por nombre, ruta o direccion (§18).</summary>
public partial class PanelViewModel
{
    // ------------------------------------------------------------- Búsqueda (§18)

    partial void OnSearchTextChanged(string value) => RunSearch(value);

    /// <summary>
    /// Filtra el árbol. Se ejecuta en cada pulsación sin esperar a nada: la búsqueda recorre
    /// una lista ya cargada en memoria y compara cadenas, así que con miles de nodos sigue
    /// siendo instantánea y añadir un retardo solo la haría sentir más lenta.
    /// </summary>
    private void RunSearch(string? query)
    {
        SearchResults.Clear();

        if (string.IsNullOrWhiteSpace(query))
        {
            IsSearching = false;
            SearchSummary = string.Empty;
            return;
        }

        IsSearching = true;

        var byId = AllNodes.ToDictionary(n => n.Id);

        foreach (var node in NodeSearch.Search(_tree.Current, query))
        {
            if (byId.TryGetValue(node.Id, out var viewModel))
            {
                SearchResults.Add(new SearchResultViewModel(
                    viewModel, NodeSearch.BuildBreadcrumb(_tree.Current, node)));
            }
        }

        SearchSummary = SearchResults.Count switch
        {
            0 => "Sin resultados.",
            1 => "1 resultado.",
            _ => $"{SearchResults.Count} resultados.",
        };
    }

    /// <summary>Cierra la búsqueda y vuelve al árbol.</summary>
    [RelayCommand]
    private void ClearSearch() => SearchText = string.Empty;

    /// <summary>Lleva el árbol hasta el resultado elegido y lo selecciona (§18).</summary>
    [RelayCommand]
    private void RevealInTree(SearchResultViewModel? result)
    {
        if (result is null)
        {
            return;
        }

        SearchText = string.Empty;
        SelectNode(result.Node.Id);
        StatusMessage = $"«{result.DisplayName}» en {result.Breadcrumb}.";
    }

    /// <summary>Ejecuta la acción principal sobre un resultado sin salir de la búsqueda (§18).</summary>
    [RelayCommand]
    private Task ToggleSearchResultAsync(SearchResultViewModel? result) =>
        result is null ? Task.CompletedTask : ToggleResourceAsync(result.Node);

}
