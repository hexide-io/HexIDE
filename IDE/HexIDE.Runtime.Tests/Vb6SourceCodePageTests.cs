using System.Text;
using HexIDE.IDE;

namespace HexIDE.Runtime.Tests;

[Collection(typeof(AnsiCodePageCollection))]
public class Vb6SourceCodePageTests
{
    // #845's decision follows the VB6 code window measured in oracle PR #5227.
    // The Japanese and Chinese code pages are .NET's mappings for those user locales.
    [Theory]
    [InlineData(null, "ja-JP", 932)]
    [InlineData(65001, "ja-JP", 932)]
    [InlineData(null, "zh-CN", 936)]
    [InlineData(1252, "ja-JP", 1252)]
    [InlineData(932, "en-GB", 932)]
    [InlineData(null, "en-GB", 1252)]
    [InlineData(null, "hi-IN", 1252)]
    [InlineData(null, "", 1252)]
    [InlineData(null, "invalid_locale!", 1252)]
    public void Source_code_page_uses_the_user_locale_when_the_host_has_no_ansi_table(
        int? providerCodePage, string userLocaleName, int expected) =>
        Vb6TextEncoding.SelectSourceCodePage(providerCodePage, userLocaleName).Should().Be(expected);

    [Fact]
    public void Ordinary_hosts_use_the_same_code_page_for_sources_and_running_programs()
    {
        if (!OperatingSystem.IsWindows() ||
            Vb6TextEncoding.HasTable(CodePagesEncodingProvider.Instance.GetEncoding(0)?.CodePage ?? 0))
            Vb6TextEncoding.Source.CodePage.Should().Be(Vb6TextEncoding.Ansi.CodePage);
        else
            Vb6TextEncoding.HasTable(Vb6TextEncoding.Source.CodePage).Should().BeTrue();
    }

#if DEBUG
    [Fact]
    public void Simulating_a_host_code_page_sets_both_defaults()
    {
        var originalAnsi = Vb6TextEncoding.Ansi;
        var originalSource = Vb6TextEncoding.Source;
        var codePage = originalSource.CodePage == 932 ? 1252 : 932;
        try
        {
            Vb6TextEncoding.SimulateHostCodePage(codePage);
            Vb6TextEncoding.Ansi.CodePage.Should().Be(codePage);
            Vb6TextEncoding.Source.CodePage.Should().Be(codePage);
        }
        finally
        {
            Vb6TextEncoding.ResetHostCodePage();
        }
        Vb6TextEncoding.Ansi.Should().Be(originalAnsi);
        Vb6TextEncoding.Source.Should().Be(originalSource);
    }
#endif
}
