using System.Windows.Markup;

namespace Starsky.Desktop.Resources;

/// <summary>XAML access to <see cref="Strings"/>: <c>Header="{res:Loc Menu.File.Title}"</c>.</summary>
[MarkupExtensionReturnType(typeof(string))]
public class LocExtension(string key) : MarkupExtension
{
    public override object ProvideValue(IServiceProvider serviceProvider) => Strings.Get(key);
}
