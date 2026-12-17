using Antlr4.Runtime;
using Antlr4.Runtime.Misc;
using Antlr4.Runtime.Tree;

namespace HexIDE.Runtime.Interpreter;

public partial class BasicInterpreter
{
    internal sealed record DeferredProcedure(string Name, string? Accessor, string Source);

    private IParseTree ParseOnDemand(string source, string moduleName, PrePass pp)
    {
        while (true)
        {
            try
            {
                return Parse(source, moduleName);
            }
            catch (VBCompileErrorException error) when (error.Line.HasValue && error.ParserLine.HasValue)
            {
                var procedure = IsolateProcedure(source, error.Line.Value, error.ParserLine.Value);
                if (procedure is null || !pp.RememberDeferredCompileError(procedure.Name, procedure.Accessor, error))
                    throw;
                source = procedure.Source;
            }
        }
    }

    internal DeferredProcedure? IsolateProcedure(string source, int line, int parserLine)
    {
        var lexer = new VB6Lexer(new AntlrInputStream(source)) { IsVba64 = IsVba64 };
        lexer.RemoveErrorListeners();
        var tokens = new CommonTokenStream(lexer);
        tokens.Fill();
        var statements = ParseFailureMessage.SplitStatements(tokens.GetTokens());
        var declaration = -1;
        var overlappingDeclaration = false;
        for (var i = 0; i < statements.Count; i++)
        {
            var statement = statements[i];
            if (ParseFailureMessage.ProcedureDeclarationIndex(statement.Tokens) >= 0)
            {
                if (declaration < 0)
                    declaration = i;
                else
                    overlappingDeclaration = true;
            }
            else if (declaration >= 0 &&
                statement.Tokens[0].Type is VB6Lexer.END_SUB or VB6Lexer.END_FUNCTION or VB6Lexer.END_PROPERTY)
            {
                var header = statements[declaration];
                var lastHeaderLine = header.Tokens[^1].Line;
                var end = statement.Tokens[0];
                if (line > lastHeaderLine && parserLine > lastHeaderLine && line <= end.Line && parserLine <= end.Line)
                {
                    if (overlappingDeclaration)
                        return null;
                    return IsolateExtent(source, tokens, statements, declaration, i);
                }
                declaration = -1;
                overlappingDeclaration = false;
            }
        }
        return null;
    }

    private DeferredProcedure? IsolateExtent(string source, CommonTokenStream tokens,
        List<ParseFailureMessage.Statement> statements, int declaration, int end)
    {
        var header = statements[declaration];
        var extent = source.ToCharArray();
        Blank(extent, 0, header.Tokens[0].StartIndex);
        Blank(extent, statements[end].Separator.StartIndex, extent.Length);
        // Check both lines against a parse of the procedure alone before blaming it for the module's error.
        if (ExtentParses(new string(extent)))
            return null;

        var keyword = header.Tokens[ParseFailureMessage.ProcedureDeclarationIndex(header.Tokens)];
        tokens.Seek(keyword.TokenIndex + 1);
        while (tokens.LA(1) == VB6Lexer.WS)
            tokens.Consume();
        var parser = new VB6Parser(tokens) { IsVba64 = IsVba64, ErrorHandler = new BailErrorStrategy() };
        parser.RemoveErrorListeners();
        string name;
        try
        {
            name = parser.ambiguousIdentifier().GetText();
        }
        catch (ParseCanceledException)
        {
            return null;
        }

        var masked = source.ToCharArray();
        var start = header.Separator.Type == VB6Lexer.COLON ? header.Separator.StopIndex + 1 : header.Tokens[^1].StopIndex + 1;
        for (var i = declaration + 1; i < end; i++)
        {
            var statement = statements[i];
            if (statement.Tokens[0].Type != VB6Lexer.ATTRIBUTE)
                continue;
            // Member attributes still feed the pre-pass, including the default member's VB_UserMemId.
            var attributeStart = statement.Tokens[0].StartIndex;
            while (attributeStart > start && source[attributeStart - 1] is ' ' or '\t')
                attributeStart--;
            Blank(masked, start, attributeStart);
            start = statement.Separator.StartIndex;
            if (statement.Separator.Type == VB6Lexer.COLON)
                start++;
            while (start < source.Length && source[start] is ' ' or '\t')
                start++;
        }
        Blank(masked, start, statements[end].Tokens[0].StartIndex);
        var accessor = keyword.Type switch
        {
            VB6Lexer.PROPERTY_GET => "Get",
            VB6Lexer.PROPERTY_LET => "Let",
            VB6Lexer.PROPERTY_SET => "Set",
            _ => null
        };
        return new DeferredProcedure(name, accessor, new string(masked));
    }

    private static void Blank(char[] source, int start, int end)
    {
        for (var i = start; i < end; i++)
            if (source[i] is not ('\r' or '\n'))
                source[i] = ' ';
    }

    private bool ExtentParses(string source)
    {
        var lexer = new VB6Lexer(new AntlrInputStream(source)) { IsVba64 = IsVba64 };
        lexer.RemoveErrorListeners();
        var errors = new ExtentLexerErrors();
        lexer.AddErrorListener(errors);
        var tokens = NextCounterList.Tokens(lexer);
        if (errors.Failed)
            return false;
        var parser = new VB6Parser(tokens) { IsVba64 = IsVba64 };
        parser.RemoveErrorListeners();
        try
        {
            ParseWithFallback(parser, p => p.startRule(), bailOnError: true);
            return true;
        }
        catch (Exception error) when (error is ParseCanceledException or VBCompileErrorException)
        {
            return false;
        }
    }

    private sealed class ExtentLexerErrors : IAntlrErrorListener<int>
    {
        public bool Failed { get; private set; }

        public void SyntaxError(TextWriter output, IRecognizer recognizer, int offendingSymbol, int line,
            int charPositionInLine, string msg, RecognitionException e) => Failed = true;
    }

    private async Task HaltInDeferredProcedure(ModuleInfo owner, ProcedureInfo procedure, ExecutionEnvironment baseEnv,
        bool isEntry, VBCompileErrorException error)
    {
        var executor = new StatementExecutor(this, baseEnv.CreateProcedureScope(), owner, procName: procedure.Name)
        {
            IsEntry = isEntry,
            Accessor = procedure.Accessor,
            DeferredCompileFrame = true
        };
        activationStack.Add(executor);
        executor.SetFrameDepth(activationStack.Count);
        try
        {
            await executor.HaltOnDeferredCompileError(error, procedure.Declaration!.Start.Line);
        }
        finally
        {
            activationStack.Remove(executor);
        }
    }
}
