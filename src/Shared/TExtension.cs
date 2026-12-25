using System.Windows.Markup;

namespace Paddock;

/// <summary>The same for XAML: <c>Text="{l:T 'Einstellungen', 'Settings'}"</c>.</summary>
internal sealed class TExtension(string german, string english) : MarkupExtension
{
    public override object ProvideValue(System.IServiceProvider serviceProvider) => L.T(german, english);
}
