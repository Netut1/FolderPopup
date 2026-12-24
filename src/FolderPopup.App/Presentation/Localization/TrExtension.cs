using System;
using System.Windows.Markup;

namespace FolderPopup.Presentation;

/// <summary>Локализация непосредственно в XAML: <c>{local:Tr ui.create_popup}</c>.</summary>
public sealed class TrExtension : MarkupExtension
{
    public string Key { get; set; }
    public TrExtension(string key) => Key = key;
    public override object ProvideValue(IServiceProvider serviceProvider) => L.T(Key);
}
