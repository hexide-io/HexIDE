using HexIDE.Runtime.Components;
using HexIDE.Runtime.Components.InBox;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// An SSTab whose file gives a tab count, or a page's control count, that no SSTab can have. Each test has a time limit, so a loop that
/// counts to the number fails here and doesn't hold up the run.
/// </summary>
public class SavedTabCountTests
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    private sealed class Sink : IDeserializeErrorSink
    {
        public void LogError(string message) => throw new InvalidOperationException(message);
    }

    private static string Source(string tabs, string controls) => $"""
        VERSION 5.00
        Begin VB.Form Form1
           Begin TabDlg.SSTab SSTab1
              Height          =   3195
              Left            =   120
              TabIndex        =   0
              Top             =   120
              Width           =   4995
              _ExtentX        =   8811
              _ExtentY        =   5636
              _Version        =   393216
              Tabs            =   {tabs}
              TabHeight       =   520
              TabCaption(0)   =   "First"
              Tab(0).ControlEnabled=   -1  'True
              Tab(0).Control(0)=   "Cmd"
              Tab(0).ControlCount=   {controls}
              Begin VB.CommandButton Cmd
                 Height          =   495
                 Left            =   480
                 TabIndex        =   1
                 Top             =   630
                 Width           =   1515
              End
           End
        End
        Attribute VB_Name = "Form1"
        """;

    private static Task<FormDefinition> Read(string source) => Task.Run(() =>
        new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "Probe"), source, new Sink())!)
        .WaitAsync(Limit, TestContext.Current.CancellationToken);

    private static ComponentInstance SSTabOf(FormDefinition form) => form.Components.Single(c => c.BaseClass is SSTabComponentClass);

    // 100 is one more than a control takes. Whatever comes of that comes of any number past it.
    [Theory]
    [InlineData("99", 99)]
    [InlineData("100", 100)]
    [InlineData("1000000", 100)]
    [InlineData("2147483647", 100)]
    [InlineData("0", 0)]
    [InlineData("-1", 0)]
    [InlineData("-2147483648", 0)]
    public async Task A_form_opens_at_once_whatever_its_tab_count_says(string tabs, int counted)
    {
        var form = await Read(Source(tabs, "1"));

        var tab = SSTabOf(form);
        var pages = SSTabComponentClass.Instance;
        pages.PageCount(tab).Should().Be(counted);
        await Task.Run(() => pages.LoadPages(tab), TestContext.Current.CancellationToken)
            .WaitAsync(Limit, TestContext.Current.CancellationToken);
        (await Task.Run(() => pages.PageOf(tab, "cmd"), TestContext.Current.CancellationToken)
            .WaitAsync(Limit, TestContext.Current.CancellationToken)).Should().Be(counted == 0 ? null : 0);
        (await Task.Run(() => pages.PageOf(tab, "Missing"), TestContext.Current.CancellationToken)
            .WaitAsync(Limit, TestContext.Current.CancellationToken)).Should().BeNull();
    }

    [Theory]
    [InlineData("100", "1")]
    [InlineData("2147483647", "1")]
    [InlineData("-2147483648", "1")]
    [InlineData("3", "2147483647")]
    public async Task A_save_writes_the_counts_back_as_they_were(string tabs, string controls)
    {
        var form = await Read(Source(tabs, controls));

        var (text, _) = new FormSerializer().Serialize(form, "Form1.frm");

        var lines = text.ReplaceLineEndings("\n").Split('\n').Select(line => line.Trim()).ToArray();
        lines.Should().Contain(line => line.StartsWith("Tabs ", StringComparison.Ordinal) && line.EndsWith(" " + tabs, StringComparison.Ordinal) || tabs == "3");
        lines.Should().Contain(line => line.StartsWith("Tab(0).ControlCount", StringComparison.Ordinal) && line.EndsWith(" " + controls, StringComparison.Ordinal));
        lines.Should().Contain(line => line.StartsWith("Tab(0).Control(0)", StringComparison.Ordinal) && line.EndsWith("\"Cmd\"", StringComparison.Ordinal));
    }

    // Enumerated with a limit of its own, so nothing here can run on.
    [Theory]
    [InlineData(2, "Cmd,-")]
    [InlineData(4, "Cmd,-,Txt")]
    [InlineData(5, "Cmd,-,Txt,-")]
    [InlineData(int.MaxValue, "Cmd,-,Txt,-,Last,-")]
    [InlineData(1, "Cmd")]
    [InlineData(0, "")]
    [InlineData(-1, "")]
    public void A_pages_names_are_the_ones_it_has_with_one_gap_for_any_that_are_missing(int count, string expected)
    {
        var saved = new SSTabSavedState(new Dictionary<string, object>
        {
            ["Tab(0).Control(3)"] = "Txt", ["Tab(0).ControlCount"] = count, ["tab(0).control(0)"] = "Cmd",
            ["Tab(0).Control(2000000000)"] = "Last", ["Tab(0).Control(03)"] = "Written another way",
            ["Tab(0).Control(1).Enabled"] = 0, ["Tab(1).Control(1)"] = "Another page's",
        });

        string.Join(",", saved.ControlNames(0).Take(50).Select(name => name ?? "-")).Should().Be(expected);
    }
}
