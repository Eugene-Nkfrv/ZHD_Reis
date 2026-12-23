using System.Threading.Tasks;
using ZhdReis.Models;

namespace ZhdReis.Services;

/// <summary>Режим окна записи.</summary>
public enum EditorMode
{
    /// <summary>Создание: поля пустые, кнопка «Создать».</summary>
    Create,

    /// <summary>Редактирование: поля заполнены, кнопка «Обновить».</summary>
    Edit,

    /// <summary>Просмотр: поля заполнены и заблокированы, кнопки нет — только «Закрыть».</summary>
    View,
}

/// <summary>
/// Показ модальных ОКОН ОС (отдельных Window, а не страниц): окна записи и подтверждения.
/// Реализация живёт в слое представления (DialogService) и получает владельца-окно.
/// </summary>
public interface IDialogService
{
    Task<bool> ShowEditorAsync(ITableDefinition definition, object entity, EditorMode mode);
    Task<bool> ConfirmDeleteAsync(string itemDescription);
}
