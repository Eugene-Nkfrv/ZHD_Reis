using CommunityToolkit.Mvvm.ComponentModel;

namespace ZhdReis.ViewModels;

/// <summary>Базовый класс всех ViewModel.</summary>
public abstract class ViewModelBase : ObservableObject
{
}

/// <summary>Страницы, которые умеют реагировать на глобальный поиск из шапки.</summary>
public interface ISearchAware
{
    void ApplySearch(string query);
}
