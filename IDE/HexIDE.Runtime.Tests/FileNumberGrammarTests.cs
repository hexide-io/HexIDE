using Antlr4.Runtime;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

// #1146: compile results are recorded in the oracle's "File-number hashes and date literals".
// Mirrored on both parsers so editor diagnostics and execution agree.
public class FileNumberGrammarTests
{
    // #6606: vb6.exe ran Open, Print # and Close with #f%.
    [Theory]
    [InlineData("#f%")]
    [InlineData("#file_2&")]
    [InlineData("#f!")]
    [InlineData("#f#")]
    [InlineData("#f@")]
    [InlineData("#f$")]
    [InlineData("#f")]
    [InlineData("#1")]
    [InlineData("#ifile")]
    [InlineData("#elsewhere")]
    [InlineData("#endfile")]
    [InlineData("#constant")]
    public void The_hash_is_a_token_and_the_name_after_it_is_read_as_any_name(string file)
    {
        // The name is read with its hash, or #ifile would be #If, and handed back for what may follow it (#8787).
        var tokens = new CommonTokenStream(new VB6Lexer(new AntlrInputStream(file)));
        tokens.Fill();
        var read = tokens.GetTokens();
        (read[0].Type, read[0].Text, read[0].Column).Should().Be((VB6Lexer.HASH, "#", 0));
        (read[1].Text, read[1].Column, read[1].StartIndex).Should().Be((file[1..].TrimEnd('%', '&', '!', '#', '@', '$'), 1, 1));
    }

    [Fact]
    public void A_digit_file_number_takes_its_type_character()
    {
        var tokens = new CommonTokenStream(new VB6Lexer(new AntlrInputStream("#1%")));
        tokens.Fill();
        tokens.GetTokens().Take(2).Select(t => (t.Type, t.Text))
            .Should().Equal((VB6Lexer.HASH, "#"), (VB6Lexer.INTEGERLITERAL, "1%"));
    }

    [Theory]
    [InlineData("#If True Then", VB6Lexer.MACRO_IF)]
    [InlineData("#ElseIf True Then", VB6Lexer.MACRO_ELSEIF)]
    [InlineData("#Else", VB6Lexer.MACRO_ELSE)]
    [InlineData("#End If", VB6Lexer.MACRO_END_IF)]
    public void Conditional_compilation_directives_keep_their_token(string directive, int type)
    {
        var lexer = new VB6Lexer(new AntlrInputStream(directive));
        lexer.NextToken().Type.Should().Be(type);
    }

    [Theory]
    [InlineData("Line Input #1, s: Print #2, s", 2, 0)]
    [InlineData("Print #1, \"a\";: Close #1", 2, 0)]
    [InlineData("Close #1, #2, #3", 3, 0)]
    [InlineData("Print #1, #1/2/2003#: Close #1", 2, 1)]
    [InlineData("Print #1, 2, #1/2/2003#", 1, 1)]
    [InlineData("Print #f, 2#: Close #f", 2, 0)]
    [InlineData("Open \"x\" For Output As #1: Print #1, \"a\": Close #1", 3, 0)]
    [InlineData("Debug.Print Input$(1, #1): Close #1", 2, 0)]
    [InlineData("Print #1, _\r\n2#: Close #1", 2, 0)]
    [InlineData("If True Then Print #1, \"a\": Print #2, \"b\"", 2, 0)]
    [InlineData("Print #1, \"a\": ' #not-a-date#", 1, 0)]
    public void File_statements_keep_their_file_numbers(string body, int files, int dates)
    {
        var source = "Sub Main()\n" + body + "\nEnd Sub\n";
        new SyntaxChecker().Run(source);
        var tokens = new CommonTokenStream(new VB6Lexer(new AntlrInputStream(source)));
        tokens.Fill();
        tokens.GetTokens().Count(t => t.Type == VB6Lexer.HASH).Should().Be(files);
        tokens.GetTokens().Count(t => t.Type == VB6Lexer.DATELITERAL).Should().Be(dates);
    }

    [Theory]
    [InlineData("#1/2/2003#")]
    [InlineData("#10:30:00 AM#")]
    [InlineData("#January 2, 2003#")]
    [InlineData("#Tue, Jan 2, 2001#")]
    [InlineData("#10:30AM#")]
    [InlineData("#1/2/2003 10:30 PM#")]
    [InlineData("#10 PM#")]
    [InlineData("#1, 2#")]
    [InlineData("#May, 2#")]
    [InlineData("#2/29#")]
    [InlineData("#2 Sept 2003#")]
    [InlineData("#Tues, Jan 2, 2001#")]
    [InlineData("#Thurs, Jan 4, 2001#")]
    [InlineData("#Jan. 2, 2003#")]
    [InlineData("#2 Jan. 2003#")]
    [InlineData("#2 Jan.#")]
    [InlineData("#10:30 A#")]
    [InlineData("#10:30 P#")]
    [InlineData("#10.30#")]
    [InlineData("#1-2-2003#")]
    [InlineData("# 1/2/2003 #")]
    [InlineData("#Thur, Jan 4, 2001#")]
    [InlineData("#Weds, Jan 3, 2001#")]
    [InlineData("#2 Janu 2003#")]
    [InlineData("#2 Februar 2003#")]
    [InlineData("#2 Septem 2003#")]
    [InlineData("#2 Octob 2003#")]
    [InlineData("#2 Novem 2003#")]
    [InlineData("#2 Decem 2003#")]
    public void Genuine_dates_remain_whole_tokens(string literal)
    {
        var tokens = new CommonTokenStream(new VB6Lexer(new AntlrInputStream("Debug.Print " + literal)));
        tokens.Fill();
        tokens.GetTokens().Where(t => t.Type == VB6Lexer.DATELITERAL).Select(t => t.Text)
            .Should().Equal(literal);
    }

    [Fact]
    public void A_date_shaped_pair_stays_a_date_even_after_Print()
    {
        // VB6 rejects this as the form's Print method in a standard module. Reinterpreting it as
        // file 1 followed by a Double would silently change the program.
        var tokens = new CommonTokenStream(new VB6Lexer(new AntlrInputStream("Print #1, 2#")));
        tokens.Fill();
        tokens.GetTokens().Where(t => t.Type == VB6Lexer.DATELITERAL).Select(t => t.Text)
            .Should().Equal("#1, 2#");
        tokens.GetTokens().Should().NotContain(t => t.Type == VB6Lexer.HASH);
    }
}
