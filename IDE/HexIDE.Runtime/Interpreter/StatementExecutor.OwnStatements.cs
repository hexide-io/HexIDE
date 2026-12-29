using System.Collections.Frozen;
using System.Runtime.CompilerServices;
using Antlr4.Runtime;
using Antlr4.Runtime.Tree;

namespace HexIDE.Runtime.Interpreter;

// A procedure of the program's own with the name of one of VB6's statements (#8845). Kill, Load, SendKeys and the others below aren't reserved
// words but procedures of VB6's libraries, so the program's own of the name is called, as measured in all four places it can stand:
// docs/vb6-fidelity-oracle/a-procedure-of-your-own-named-like-a-statement.md. Run as the statement, `Kill "x"` deleted a real file.
public partial class StatementExecutor
{
    /// <param name="Library">The library that has it, <c>VBA</c> or <c>VB</c>, and the module in it.</param>
    /// <param name="Rule">The rule that reads it as VB6's own.</param>
    private sealed record LibraryStatement(string Library, string Module, int Token, int Rule, int Least, int Most, Func<ParserRuleContext, ParserRuleContext> Create);

    private static readonly FrozenDictionary<string, LibraryStatement> LibraryStatements = new Dictionary<string, LibraryStatement>
    {
        ["AppActivate"] = new("VBA", "Interaction", VB6Parser.APPACTIVATE, VB6Parser.RULE_appActivateStmt, 1, 2, call => new VB6Parser.AppActivateStmtContext(call, -1)),
        ["Beep"] = new("VBA", "Interaction", VB6Parser.BEEP, VB6Parser.RULE_beepStmt, 0, 0, call => new VB6Parser.BeepStmtContext(call, -1)),
        ["ChDir"] = new("VBA", "FileSystem", VB6Parser.CHDIR, VB6Parser.RULE_chDirStmt, 1, 1, call => new VB6Parser.ChDirStmtContext(call, -1)),
        ["ChDrive"] = new("VBA", "FileSystem", VB6Parser.CHDRIVE, VB6Parser.RULE_chDriveStmt, 1, 1, call => new VB6Parser.ChDriveStmtContext(call, -1)),
        ["DeleteSetting"] = new("VBA", "Interaction", VB6Parser.DELETESETTING, VB6Parser.RULE_deleteSettingStmt, 1, 3, call => new VB6Parser.DeleteSettingStmtContext(call, -1)),
        ["FileCopy"] = new("VBA", "FileSystem", VB6Parser.FILECOPY, VB6Parser.RULE_filecopyStmt, 2, 2, call => new VB6Parser.FilecopyStmtContext(call, -1)),
        ["Kill"] = new("VBA", "FileSystem", VB6Parser.KILL, VB6Parser.RULE_killStmt, 1, 1, call => new VB6Parser.KillStmtContext(call, -1)),
        ["Load"] = new("VB", "Global", VB6Parser.LOAD, VB6Parser.RULE_loadStmt, 1, 1, call => new VB6Parser.LoadStmtContext(call, -1)),
        ["MkDir"] = new("VBA", "FileSystem", VB6Parser.MKDIR, VB6Parser.RULE_mkdirStmt, 1, 1, call => new VB6Parser.MkdirStmtContext(call, -1)),
        ["Randomize"] = new("VBA", "Math", VB6Parser.RANDOMIZE, VB6Parser.RULE_randomizeStmt, 0, 1, call => new VB6Parser.RandomizeStmtContext(call, -1)),
        ["Reset"] = new("VBA", "FileSystem", VB6Parser.RESET, VB6Parser.RULE_resetStmt, 0, 0, call => new VB6Parser.ResetStmtContext(call, -1)),
        ["RmDir"] = new("VBA", "FileSystem", VB6Parser.RMDIR, VB6Parser.RULE_rmdirStmt, 1, 1, call => new VB6Parser.RmdirStmtContext(call, -1)),
        ["SavePicture"] = new("VB", "Global", VB6Parser.SAVEPICTURE, VB6Parser.RULE_savepictureStmt, 2, 2, call => new VB6Parser.SavepictureStmtContext(call, -1)),
        ["SaveSetting"] = new("VBA", "Interaction", VB6Parser.SAVESETTING, VB6Parser.RULE_saveSettingStmt, 4, 4, call => new VB6Parser.SaveSettingStmtContext(call, -1)),
        ["SendKeys"] = new("VBA", "Interaction", VB6Parser.SENDKEYS, VB6Parser.RULE_sendkeysStmt, 1, 2, call => new VB6Parser.SendkeysStmtContext(call, -1)),
        ["SetAttr"] = new("VBA", "FileSystem", VB6Parser.SETATTR, VB6Parser.RULE_setattrStmt, 2, 2, call => new VB6Parser.SetattrStmtContext(call, -1)),
        ["Unload"] = new("VB", "Global", VB6Parser.UNLOAD, VB6Parser.RULE_unloadStmt, 1, 1, call => new VB6Parser.UnloadStmtContext(call, -1)),
    }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    // By the token that begins the statement, the rule that reads it as VB6's own. Every statement asks, so it's an array.
    private static readonly int[] LibraryStatementRules = RulesByToken();

    private static int[] RulesByToken()
    {
        var rules = new int[((Vocabulary)VB6Parser.DefaultVocabulary).getMaxTokenType() + 1];
        Array.Fill(rules, -1);
        foreach (var statement in LibraryStatements.Values)
            rules[statement.Token] = statement.Rule;
        return rules;
    }

    public override Task<ControlFlow> VisitBlockStmt(VB6Parser.BlockStmtContext context)
    {
        if (LibraryStatementRules[context.Start.Type] is not -1 and var rule && context.GetChild(0) is ParserRuleContext statement && statement.RuleIndex == rule)
        {
            if (interpreter.TryResolveProcedure(context.Start.Text, currentModule, out _, out _))
                return CallByStatement(context.Start.Text, StatementArguments.GetValue(statement, ReadStatementArguments).Arguments);
            RefuseAnotherMeaning(context.Start.Text);
        }
        return base.VisitBlockStmt(context);
    }

    // Anything else of the program's own with the name is VB6's compile error (measured), and never its own statement. A class of the name isn't in the way.
    private void RefuseAnotherMeaning(string name)
    {
        var isModule = interpreter.Modules.TryGet(name, out var module);
        if (interpreter.TryResolveProperty(name, currentModule, out _, out _) || isModule && module.Kind == InterpreterModuleKind.Form)
            throw new VBCompileErrorException("Invalid use of property");
        if (interpreter.ExecutionContext.TryInspectVariable(currentEnv, name, out var held))
            throw new VBCompileErrorException(held.Type == Vb6Value.ValueType.Control ? "Invalid use of property" : "Expected procedure, not variable");
        if (isModule && module.Kind == InterpreterModuleKind.Standard)
            throw new VBCompileErrorException("Expected variable or procedure, not module");
        if (interpreter.TryResolveEnum(name, currentModule, out _))
            throw new VBCompileErrorException("Expected variable or procedure, not enum type");
    }

    private sealed record WrittenArguments(VB6Parser.ArgsCallContext? Arguments);

    // The statement's values as the arguments of a call. Kept, since the reading of an argument is kept by its node.
    private static readonly ConditionalWeakTable<ParserRuleContext, WrittenArguments> StatementArguments = new();

    private static WrittenArguments ReadStatementArguments(ParserRuleContext statement)
    {
        if (statement.GetRuleContexts<VB6Parser.ValueStmtContext>().Length == 0)
            return new WrittenArguments(null);
        var arguments = new VB6Parser.ArgsCallContext(statement, -1) { Start = statement.Start, Stop = statement.Stop };
        foreach (var child in statement.children)
        {
            if (child is VB6Parser.ValueStmtContext value)
            {
                var argument = new VB6Parser.ArgCallContext(arguments, -1) { Start = value.Start, Stop = value.Stop };
                argument.AddChild(value);
                // `Kill (v)` reads what it stands in: an argument in parentheses is an object's value.
                value.Parent = argument;
                arguments.AddChild(argument);
            }
            else if (child is ITerminalNode { Symbol.Type: VB6Parser.COMMA } comma)
                arguments.AddChild(comma);
        }
        return new WrittenArguments(arguments);
    }

    // `VBA.Load Form1` and `VBA.Strings.Kill f` name a library or a module of it that hasn't got the statement.
    private static void RequireInLibrary(string name, string? library, string? libraryModule)
    {
        if (LibraryStatements.TryGetValue(name, out var known)
            && (!known.Library.Equals(library, StringComparison.OrdinalIgnoreCase)
                || libraryModule is not null && !known.Module.Equals(libraryModule, StringComparison.OrdinalIgnoreCase)))
            throw new VBCompileErrorException("Method or data member not found");
    }

    /// <summary>
    /// VB6's own, by a call that names it: <c>VBA.Kill f</c>, <c>VBA.FileSystem.Kill f</c>, <c>VB.Load Form1</c>, <c>Call Kill(f)</c>. It runs as the statement
    /// does. False when the name isn't one of these.
    /// </summary>
    private async Task<bool> CallLibraryStatement(string name, VB6Parser.ArgsCallContext? arguments, ParserRuleContext call)
    {
        // SaveSetting and DeleteSetting are among the functions, and a call has them from there.
        if (!LibraryStatements.TryGetValue(name, out var known) || VB6BuiltIns.IsBuiltInFunction(name))
            return false;
        if (WrongCount(known, arguments) is { } wrong)
            throw new VBCompileErrorException(wrong);
        await Visit(CalledStatements.GetValue(call, _ => Statement(known, arguments, call)));
        return true;
    }

    private static readonly ConditionalWeakTable<ParserRuleContext, ParserRuleContext> CalledStatements = new();

    private static ParserRuleContext Statement(LibraryStatement known, VB6Parser.ArgsCallContext? arguments, ParserRuleContext call)
    {
        var statement = known.Create(call);
        statement.Start = call.Start;
        statement.Stop = call.Stop;
        foreach (var argument in arguments?.argCall() ?? [])
            statement.AddChild(argument.valueStmt());
        return statement;
    }

    /// <summary>What VB6 says of a call of one of its statements that has another number of arguments (measured, #8845), or null when it takes them.</summary>
    internal static string? WrongCount(string name, VB6Parser.ArgsCallContext? arguments) =>
        LibraryStatements.TryGetValue(name, out var known) ? WrongCount(known, arguments) : null;

    private static string? WrongCount(LibraryStatement known, VB6Parser.ArgsCallContext? arguments)
    {
        var (count, blank, last) = (0, false, true);
        foreach (var child in arguments?.children ?? [])
        {
            if (child is VB6Parser.ArgCallContext argument)
            {
                if (argument.BYVAL() is not null || argument.BYREF() is not null || argument.PARAMARRAY() is not null)
                    return "Syntax error";
                last = false;
            }
            else if (child is ITerminalNode { Symbol.Type: VB6Parser.COMMA })
            {
                count++;
                blank |= last;
                last = true;
            }
            else if (child is ITerminalNode { Symbol.Type: VB6Parser.SEMICOLON })
                return "Syntax error";
        }
        if (arguments is not null)
        {
            if (last)
                return "Syntax error";
            count++;
        }
        return count > known.Most ? "Wrong number of arguments or invalid property assignment"
            : blank || count < known.Least ? "Argument not optional" : null;
    }
}
