using System;
using System.Threading.Tasks;
using Avalonia.Controls;
using ZhdReis.Models;
using ZhdReis.Services;
using ZhdReis.ViewModels;

namespace ZhdReis.Views;

/// <summary>
/// Показ модальных окон поверх главного окна приложения.
/// Реализует IDialogService для ViewModel (слой представления знает про окна,
/// ViewModel — нет).
/// </summary>
public sealed class DialogService : IDialogService
{
    private readonly Window _owner;
    private readonly IApiClient _api;

    public DialogService(Window owner, IApiClient api)
    {
        _owner = owner;
        _api = api;
    }

    public async Task<bool> ShowEditorAsync(ITableDefinition definition, object entity, EditorMode mode)
    {
        var vm = await RecordEditorViewModel.CreateAsync(definition, entity, mode, _api);
        var window = new RecordWindow { DataContext = vm };
        return await window.ShowDialog<bool>(_owner);
    }

    public Task<bool> ConfirmDeleteAsync(string itemDescription)
    {
        var window = new ConfirmWindow(itemDescription);
        return window.ShowDialog<bool>(_owner);
    }
}
