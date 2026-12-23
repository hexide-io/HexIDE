using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Markup.Xaml.Styling;

namespace HexIDE.Integration.Tests.Addins.Looks;

/// <summary>
/// A look's dictionary that merges another from its code. One merged in markup is compiled into the dictionary itself, so only
/// this reaches the check as a <see cref="ResourceInclude"/>.
/// </summary>
public class IncludesInCode : ResourceDictionary
{
    public IncludesInCode()
    {
        AvaloniaXamlLoader.Load(this);
        MergedDictionaries.Add(new ResourceInclude((Uri?)null) { Source = new Uri("avares://HexIDE.Integration.Tests/Addins/Looks/HidesMerged.axaml") });
    }
}
