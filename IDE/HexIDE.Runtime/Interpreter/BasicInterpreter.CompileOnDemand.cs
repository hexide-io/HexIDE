using Antlr4.Runtime;
using Antlr4.Runtime.Misc;
using Antlr4.Runtime.Tree;
using HexIDE.IDE;
using HexIDE.Language;
using HexIDE.Runtime.Debugging;
using HexIDE.Runtime.Interpreter.ConditionalCompilation;

namespace HexIDE.Runtime.Interpreter;

public partial class BasicInterpreter
{
    internal sealed record DeferredProcedure(string Name, string? Accessor, string Source);

    internal Func<string, string?>? ModuleText { get; set; }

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

    private async Task<ProcedureInfo> HaltInDeferredProcedure(ModuleInfo owner, ProcedureInfo procedure,
        ExecutionEnvironment baseEnv, bool isEntry, DeferredCompile deferred)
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
            return await executor.HaltOnDeferredCompileError(deferred, procedure.Declaration!.Start.Line,
                () => RebuildDeferredProcedure(owner, procedure, deferred), () => EditableLines(owner, procedure));
        }
        finally
        {
            activationStack.Remove(executor);
        }
    }

    private EditableLineRange? EditableLines(ModuleInfo module, ProcedureInfo procedure)
    {
        if (ModuleText is not { } host || module.ParsedText is not { } kept)
            return null;
        var edit = ConfinedEdit(module, procedure, kept, host(module.Name) ?? kept);
        return edit is { Range: var range } && range.First <= range.Last ? range : null;
    }

    private static (string[] OldLines, string[] NewLines, EditableLineRange Range)? ConfinedEdit(
        ModuleInfo module, ProcedureInfo procedure, string kept, string text)
    {
        var declaration = procedure.Declaration!;
        var body = declaration.GetRuleContext<VB6Parser.BlockSepContext>(0).Start.Line;
        var end = declaration.Stop.Line - 1;
        var oldLines = SourceLines.Split(kept);
        var newLines = SourceLines.Split(text);
        var newEnd = end + newLines.Length - oldLines.Length;
        var mayChangeLineCount = module.PrePass.LastProcedureDeclarationLine <= end + 1;
        if (end >= oldLines.Length || body > end || newEnd < body ||
            !oldLines.AsSpan(0, body).SequenceEqual(newLines.AsSpan(0, body)) ||
            !oldLines.AsSpan(end).SequenceEqual(newLines.AsSpan(newEnd)) ||
            (newEnd != end && !mayChangeLineCount))
            return null;
        return (oldLines, newLines, new EditableLineRange(body + 1, newEnd, mayChangeLineCount));
    }

    private (ProcedureInfo? Fixed, string? RefusalReason) RebuildDeferredProcedure(
        ModuleInfo module, ProcedureInfo procedure, DeferredCompile deferred)
    {
        if (module.ParsedText is not { } kept || ModuleText?.Invoke(module.Name) is not { } text || text == kept)
        {
            deferred.Error = deferred.OriginalError;
            return default;
        }
        if (ConfinedEdit(module, procedure, kept, text) is not { } edit)
            return (null, "The edit changes text or line positions outside the deferred procedure's body.");

        var declaration = procedure.Declaration!;
        var first = declaration.Start.Line - 1;
        var body = edit.Range.First - 1;
        var end = declaration.Stop.Line - 1;
        var newEnd = edit.Range.Last;

        try
        {
            var attempt = ParseStack.Run<(ProcedureInfo? Fixed, string? RefusalReason)>(() =>
            {
                const string attributeChanged = "The edit changes an attribute of the deferred procedure.";
                if (!MemberAttributes(edit.OldLines, body, end).SequenceEqual(MemberAttributes(edit.NewLines, body, newEnd)))
                    return (null, attributeChanged);

                var source = ConditionalCompiler.Preprocess(text, compilationConstants, module.Name).Text;
                var oldSource = ConditionalCompiler.Preprocess(kept, compilationConstants, module.Name).Text;
                if (source != text || oldSource != kept)
                {
                    // A directive in the body can change which lines outside it are active.
                    var before = SourceLines.Split(oldSource);
                    var after = SourceLines.Split(source);
                    if (!before.AsSpan(0, body).SequenceEqual(after.AsSpan(0, body)) ||
                        !before.AsSpan(end).SequenceEqual(after.AsSpan(newEnd)))
                        return (null, "The edit changes which code is active outside the deferred procedure's body.");
                    if (!MemberAttributes(before, body, end).SequenceEqual(MemberAttributes(after, body, newEnd)))
                        return (null, attributeChanged);
                }

                var extent = source.ToCharArray();
                var offset = 0;
                var extentStart = 0;
                for (var line = 0; line <= newEnd; line++)
                {
                    if (line == first)
                        extentStart = offset;
                    (_, offset) = SourceLines.LineAt(source, offset);
                }
                Blank(extent, 0, extentStart);
                Blank(extent, offset, extent.Length);

                var tree = (VB6Parser.StartRuleContext)Parse(new string(extent), module.Name);
                if (tree.module().moduleBody() is not { } moduleBody || moduleBody.moduleBlock().Length != 0 ||
                    moduleBody.moduleBodyElement() is not [var element])
                    return (null, "The edited body no longer belongs to a single deferred procedure.");
                var replacement = element.GetChild(0) as ParserRuleContext;
                if (replacement is null || replacement.GetType() != declaration.GetType() || replacement.Start.Line != first + 1 ||
                    !string.Equals(replacement.GetRuleContext<VB6Parser.AmbiguousIdentifierContext>(0).GetText(),
                        procedure.Name, StringComparison.OrdinalIgnoreCase))
                    return (null, "The edit changes the deferred procedure's name, kind or declaration position.");

                var rebuilt = procedure.RebuildBody(replacement.GetRuleContext<VB6Parser.BlockContext>(0), replacement);
                var keywordCalls = new List<VB6Parser.ICS_B_ProcedureCallContext>();
                module.PrePass.CheckProcedureBody(rebuilt, keywordCalls);
                CheckKeywordProcedureCalls(module, keywordCalls);
                return (rebuilt, null);
            });
            if (attempt.Fixed is not null)
            {
                deferred.Fixed = attempt.Fixed;
                module.ParsedText = text;
            }
            return attempt;
        }
        catch (VBCompileErrorException error)
        {
            ErrorPlace.Note(error, module.Name, error.Line ?? declaration.Start.Line, procedure.ContextName);
            deferred.Error = error;
            return (null, error.Message);
        }
    }

    private IEnumerable<string> MemberAttributes(string[] lines, int start, int end)
    {
        var lexer = new VB6Lexer(new AntlrInputStream(string.Join("\n", lines, start, end - start))) { IsVba64 = IsVba64 };
        lexer.RemoveErrorListeners();
        var tokens = new CommonTokenStream(lexer);
        tokens.Fill();
        foreach (var statement in ParseFailureMessage.SplitStatements(tokens.GetTokens()))
            if (statement.Tokens[0].Type == VB6Lexer.ATTRIBUTE)
                for (var line = statement.Tokens[0].Line; line <= statement.Tokens[^1].Line; line++)
                    yield return lines[start + line - 1];
    }
}
