using System.Windows.Markup;

namespace WinStats.Views;

/// <summary>Translated text in XAML: <c>Text="{views:Tr Memory_Title}"</c>. Keys live in WinStats.Core/Resources.</summary>
[MarkupExtensionReturnType(typeof(string))]
public sealed class TrExtension : MarkupExtension
{
    public TrExtension(string key) => Key = key;

    [ConstructorArgument("key")]
    public string Key { get; set; }

    public override object ProvideValue(IServiceProvider serviceProvider) => Loc.T(Key);
}
