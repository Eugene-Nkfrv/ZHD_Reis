using System;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using ZhdReis.ViewModels;

namespace ZhdReis;

/// <summary>Подбирает View для ViewModel: EntitySectionViewModel -> EntitySectionView и т.д.</summary>
public class ViewLocator : IDataTemplate
{
    public Control? Build(object? param)
    {
        if (param is null) return null;
        var name = param.GetType().FullName!.Replace("ViewModel", "View", StringComparison.Ordinal);
        var type = Type.GetType(name);
        if (type is not null)
            return (Control?)Activator.CreateInstance(type);

        return new TextBlock
        {
            Text = "Представление не найдено: " + name,
            Margin = new Avalonia.Thickness(40),
        };
    }

    public bool Match(object? data) => data is ViewModelBase;
}
