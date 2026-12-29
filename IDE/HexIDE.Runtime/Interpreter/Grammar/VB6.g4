/*
* SOURCE: https://github.com/uwol/proleap-vb6-parser/blob/main/src/main/antlr4/io/proleap/vb6/VisualBasic6.g4
* Copyright (C) 2017, Ulrich Wolffgang <ulrich.wolffgang@proleap.io>
* All rights reserved.
*
* This software may be modified and distributed under the terms
* of the MIT license. See the LICENSE file for details.
*/

/*
* Visual Basic 6.0 Grammar for ANTLR4
*
* This is a Visual Basic 6.0 grammar, which is part of the Visual Basic 6.0
* parser at https://github.com/uwol/proleap-vb6-parser.
*
* The grammar is derived from the Visual Basic 6.0 language reference
* http://msdn.microsoft.com/en-us/library/aa338033%28v=vs.60%29.aspx
* and has been tested with MSDN VB6 statements as well as several Visual
* Basic 6.0 code repositories.
*/

grammar VB6;

@lexer::members {
    private int previousTokenType;
    private bool previousEndsName, afterDot, afterDebugDot, previousIsDebug;
    private readonly System.Collections.Generic.Stack<bool> bracketsOfNames = new();

    public override IToken NextToken()
    {
        if (InputStream.Index == 0)
        {
            previousTokenType = TokenConstants.InvalidType;
            previousEndsName = afterDot = afterDebugDot = previousIsDebug = false;
            bracketsOfNames.Clear();
        }
        var token = base.NextToken();
        if (token.Type is ELSE or ELSEIF && token is IWritableToken word
            && (previousTokenType is DOT or EXCLAMATIONMARK || AsFollows()))
            word.Type = IDENTIFIER;
        if (token.Channel != TokenConstants.DefaultChannel) return token;
        if (token.Type != WS) NoteEndOfName(token);
        previousTokenType = token.Type;
        return token;
    }

    // `Else As Long`, a Type's field. That, and a member after a dot or an exclamation mark, are the only names VB6 lets Else be without
    // brackets (measured, #7969).
    private bool AsFollows()
    {
        var at = 1;
        while (InputStream.LA(at) is ' ' or '\t') at++;
        return at > 1 && InputStream.LA(at) is 'a' or 'A' && InputStream.LA(at + 1) is 's' or 'S' && InputStream.LA(at + 2) is ' ' or '\t';
    }

    // Whether the token just read ends a name, a member or a name's own brackets.
    private void NoteEndOfName(IToken token)
    {
        if (token.Type == NEWLINE) bracketsOfNames.Clear();
        if (token.Type == LPAREN) bracketsOfNames.Push(previousEndsName);
        var isDebug = !afterDot && token.Type == IDENTIFIER && token.StopIndex - token.StartIndex == 4
            && token.Text.Equals("Debug", System.StringComparison.OrdinalIgnoreCase);
        if (token.Type == RPAREN)
            previousEndsName = bracketsOfNames.Count > 0 && bracketsOfNames.Pop();
        else if (token.Type == PRINT || afterDebugDot && token.Text.Equals("Assert", System.StringComparison.OrdinalIgnoreCase))
            previousEndsName = false;
        else
            previousEndsName = afterDot || token.Type is IDENTIFIER or ME or R_SQUARE_BRACKET or BRACKETED_BANG_KEY;
        afterDot = token.Type is DOT or EXCLAMATIONMARK;
        afterDebugDot = afterDot && previousIsDebug;
        previousIsDebug = isDebug;
    }

    // VB6 counts a line continued before a dot as no space, however far the next line is indented: `o.Take _` and `.Sub1.Label` below it
    // are `o.Take.Sub1.Label`. Only a name takes the dot, or a name's own brackets. After a keyword, a sign, a literal, `Print` or
    // `Debug.Assert`, the dot is the With block's, and the parser sees the space (measured, #8630).
    // A leading decimal point is part of a number, and can need the separating WS (#6603).
    private void EmitContinuationWhitespace()
    {
        var beforeDot = InputStream.LA(1) == '.' && !char.IsAsciiDigit((char)InputStream.LA(2));
        if (beforeDot && previousEndsName
            || InputStream.LA(-1) is '\r' or '\n' && (previousTokenType == DOT || InputStream.LA(1) == '!' || beforeDot))
            Channel = TokenConstants.HiddenChannel;
        Type = WS;
    }

    // Whether the character just before the current token ends a word: a letter, a digit or an underscore. Called
    // from a right-edge predicate after the whole LONGLONGCHAR token has matched.
    private bool WordEndsBeforeToken()
    {
        var before = TokenStartCharIndex - 1;
        if (before < 0) return false;
        var c = InputStream.LA(before - InputStream.Index);
        return char.IsLetterOrDigit((char)c) || c == '_';
    }

    private void HandBackAllButTheHash()
    {
        InputStream.Seek(TokenStartCharIndex + 1);
        Column = TokenStartColumn + 1;
    }

    private int? designerHeaderEnd;
    private string designerSource;
    private bool InDesignerHeader()
    {
        var source = designerSource ??= InputStream.ToString()!;
        if (TokenStartCharIndex >= (designerHeaderEnd ??=
            HexIDE.Language.ReadOnlyRegions.HeaderEnd(source, 0))) return false;
        var lineStart = source.LastIndexOf('\n', System.Math.Max(0, TokenStartCharIndex - 1)) + 1;
        return !source.AsSpan(lineStart, TokenStartCharIndex - lineStart).TrimStart()
            .StartsWith("Attribute ", System.StringComparison.OrdinalIgnoreCase);
    }

    public bool IsVba64 { get; set; }

}

@parser::members {
    // Cache the merges SLL's conflict check repeats. Without it nested calls cost about 15 times more for each level
    // (#6207), and predicting their argument lists in LL instead cost every call on every parse (#6960).
    internal void CacheSllConflictMerges() =>
        Interpreter = HexIDE.Runtime.Interpreter.CachedSllPrediction.For(this, Interpreter);

    public bool IsVba64 { get; set; }

    // #5833: keep extended bracket text in Enum declarations and expression reads. Only declarations admit [].
    private bool BracketedEnumTextAhead(ParserRuleContext context)
    {
        if (context.Parent is EnumerationStmt_ConstantContext) return true;
        if (TokenStream.LA(1) == R_SQUARE_BRACKET || context.Parent is not ICS_S_VariableOrProcedureCallContext call)
            return false;
        ParserRuleContext read = call.Parent is ICS_S_MemberCallContext { Parent: ICS_S_MembersCallContext members }
            ? members : call;
        return read.Parent is ImplicitCallStmt_InStmtContext { Parent: VsICSContext };
    }

    // #7133: spaces and hashes belong to the key inside a bracketed bang selector.
    // #7207 adds hyphens and dots. Keep other punctuation in the selector for the runtime's #7209 refusal.
    private bool BracketedBangKeyAhead(ParserRuleContext context)
    {
        if (context.Parent is not DictionaryCallStmtContext || TokenStream.LA(1) is WS or R_SQUARE_BRACKET)
            return false;
        if (!OutsideDesignerProperty(context.Parent)) return false;

        var needsBrackets = false;
        for (var i = 1; TokenStream.LA(i) != R_SQUARE_BRACKET; i++)
        {
            var token = TokenStream.LT(i);
            if (token.Type is NEWLINE or TokenConstants.EOF)
                return false;
            foreach (var character in token.Text)
                if (!char.IsLetterOrDigit(character) && character != '_')
                    needsBrackets = true;
        }
        return needsBrackets;
    }

    private static bool OutsideDesignerProperty(RuleContext context)
    {
        // Designer property names share the call rules and have separate syntax (#7129).
        for (var parent = context.Parent; parent != null; parent = parent.Parent)
            if (parent is Cp_SinglePropertyContext)
                return false;
        return true;
    }

    // Line is not reserved: an ordinary call still works, but a coordinate pair belongs to graphics syntax (#988).
    private bool OrdinaryLineCallAhead()
    {
        if (TokenStream.LA(1) != LINE) return true;
        var i = TokenStream.LA(2) == WS ? 3 : 2;
        if (TokenStream.LA(i) is STEP or MINUS) return false;
        if (TokenStream.LA(i) != LPAREN) return true;
        var depth = 0;
        do
        {
            var token = TokenStream.LA(i++);
            if (token == TokenConstants.EOF) return true;
            if (token == LPAREN) depth++;
            if (token == RPAREN) depth--;
            if (depth == 1 && token == COMMA) return false;
        } while (depth > 0);
        return true;
    }

    // Besides reads, these names are allowed in leading-dot assignments inside With, with or without Let (#5873).
    private bool GraphicsKeywordMemberAhead(ICS_S_MemberCallContext member)
    {
        if (member.Parent is not ICS_S_MembersCallContext chain
            || chain.Parent is not ImplicitCallStmt_InStmtContext call) return false;
        var next = TokenStream.LA(2) == WS ? 3 : 2;
        var following = TokenStream.LA(next);
        if (call.Parent is VsICSContext)
        {
            // Only terminal reads are measured. In an output list '(' could otherwise start a second item.
            if (following is LPAREN or EXCLAMATIONMARK or BRACKETED_BANG_KEY or DOT) return false;
            if (chain.Start.Type is not (DOT or WS)) return true;
        }
        else if (call.Parent is not LetStmtContext || member.Start != chain.Start || following != EQ) return false;
        for (var parent = call.Parent as ParserRuleContext; parent != null; parent = parent.Parent as ParserRuleContext)
            if (parent is WithStmtContext) return true;
        return false;
    }

    // Keep inline-If branches and a continued Debug.Print statement outside the preceding list.
    // Both refusals are measured in corpus/conformance/results.json.
    private bool OutputAdjacentAhead()
    {
        var i = TokenStream.LA(1) == WS ? 2 : 1;
        // A left-recursive value attaches on exit; only a positioning token admits another signed item.
        if (TokenStream.LA(i) is PLUS or MINUS)
        {
            for (var parent = Context; parent != null; parent = parent.Parent as ParserRuleContext)
            {
                if (parent is not OutputListContext list) continue;
                for (var child = list.ChildCount - 1; child >= 0; child--)
                    if (list.GetChild(child) is OutputList_ExpressionContext item)
                        return item.SPC() != null || item.TAB() != null;
                break;
            }
        }
        if (TokenStream.LA(i) is ELSE or ELSEIF) return false;
        if (!string.Equals(TokenStream.LT(i).Text, "Debug", StringComparison.OrdinalIgnoreCase)) return true;
        i++;
        if (TokenStream.LA(i) == WS) i++;
        return TokenStream.LA(i) != DOT || TokenStream.LA(i + 1) != PRINT;
    }

    // Keep a simple .Print receiver outside the output list in SLL (#3248).
    // The explicit context argument makes this predicate local to this rule's own prediction.
    // After a space, a dot starts the output list with a With-relative item: VB6 SP6 builds `Debug.Print .A.B`
    // inside With, and refuses it outside one as an unqualified reference (#6921).
    private bool MemberPrintReceiverAhead(ParserRuleContext context)
    {
        if (context.Parent is not ICS_B_MemberProcedureCallContext
            || TokenStream.LA(2) != DOT || TokenStream.LA(3) != PRINT) return false;
        if (TokenStream.LA(4) == WS)
            return TokenStream.LA(5) != LPAREN;
        return TokenStream.LA(4) != LPAREN;
    }

    // A dot adjacent to Print starts the output list even after a dotted receiver (#6926).
    private bool AtAdjacentPrintOutputDot(ICS_S_MembersCallContext context) =>
        TokenStream.LA(1) == DOT && TokenStream.LA(2) == PRINT && TokenStream.LA(3) == DOT
        && context.Parent is ImplicitCallStmt_InStmtContext { Parent: ICS_B_MemberProcedureCallContext };

    // In a With block, keep the space in `M.F .A(i).B` as the argument boundary (#5832, #5866).
    // Without this preference, the receiver consumes `.F .A(i)` and the call takes `B` as its name.
    private bool MemberCallWithIndexedArgumentAhead(ParserRuleContext context) =>
        context.Parent is ICS_B_MemberProcedureCallContext && IndexedWithArgumentFollows(context, 2);

    private bool IndexedWithArgumentFollows(ParserRuleContext context, int dot) =>
        IndexedWithArgumentFollowingToken(context, dot) is COMMA or NEWLINE or COLON
            or TokenConstants.EOF or LPAREN or PLUS or EQ;

    private int IndexedWithArgumentFollowingToken(ParserRuleContext context, int dot)
    {
        var index = dot + 5;
        if (TokenStream.LA(dot) != DOT || TokenStream.LA(dot + 1) == PRINT
            || TokenStream.LA(dot + 2) != WS || TokenStream.LA(dot + 3) != DOT
            || TokenStream.LA(index) != LPAREN || !InsideWith(context)) return TokenConstants.InvalidType;
        var firstIndexToken = index + 1;
        if (TokenStream.LA(firstIndexToken) == WS) firstIndexToken++;
        if (TokenStream.LA(firstIndexToken) == RPAREN) return TokenConstants.InvalidType;
        var depth = 0;
        do
        {
            var token = TokenStream.LA(index++);
            if (token is TokenConstants.EOF or NEWLINE) return TokenConstants.InvalidType;
            if (token == LPAREN) depth++;
            if (token == RPAREN) depth--;
        } while (depth > 0);
        if (TokenStream.LA(index) != DOT) return TokenConstants.InvalidType;
        do index += 2;
        while (TokenStream.LA(index) == DOT);
        if (TokenStream.LA(index) == WS) index++;
        return TokenStream.LA(index);
    }

    // A dotted receiver stops before the final callee member, which belongs to the statement call (#5866).
    private bool AtIndexedWithCallCalleeDot(ICS_S_MembersCallContext context)
    {
        if (context.Parent is not ImplicitCallStmt_InStmtContext { Parent: ICS_B_MemberProcedureCallContext }
            || !IndexedWithArgumentFollows(context, 1)) return false;

        var name = -1;
        while (TokenStream.LT(name) is { } token && token.TokenIndex > context.Start.TokenIndex
            && TokenStream.LA(name - 1) == DOT) name -= 2;
        return TokenStream.LT(name) == context.Start;
    }

    // Lines that look like an assignment and are calls given a comparison. Inside a With, a space before a dot ends the callee, so
    // `o.Take .N = 3` and `Take .N = 3` pass whether .N is 3 (measured, #8737).
    // Print and Debug's Assert are never assigned to: `Debug.Print (x) = 3` and `Pic.Print (x) = 3` print whether x is 3 (measured, #8840).
    private bool CallWithComparisonAhead(ParserRuleContext context)
    {
        if (PrintAhead() || TokenStream.LA(2) == DOT && string.Equals(TokenStream.LT(1).Text, "Debug", StringComparison.OrdinalIgnoreCase)
            && string.Equals(TokenStream.LT(3).Text, "Assert", StringComparison.OrdinalIgnoreCase))
            return true;
        // `Let .N = 3` says that it assigns.
        return WithArgumentComparisonAhead(context) || TokenStream.LA(1) != LET && InsideWith(context)
            && LastChainDot(FirstName(TokenStream.Index), out _, out _, out var end) >= 0 && TypeAt(end) == WS && TypeAt(Next(end)) == DOT;
    }

    // Print, alone or after a dot of the chain that starts here, unless an `=` follows it at once or it's in brackets: that's a field with the name.
    private bool PrintAhead()
    {
        var at = TokenStream.Index;
        while (TypeAt(at) is not (WS or EQ or NEWLINE or COLON or TokenConstants.EOF))
        {
            if (TypeAt(at) == PRINT)
            {
                at = Next(at);
                return TypeAt(at) != EQ && (TypeAt(at) != WS || TypeAt(Next(at)) != EQ);
            }
            if (TypeAt(at) == L_SQUARE_BRACKET)
                while (TypeAt(at) is not (R_SQUARE_BRACKET or NEWLINE or TokenConstants.EOF)) at = Next(at);
            else if (TypeAt(at) != LPAREN) at = Next(at);
            else if (!SkipParentheses(ref at)) return false;
        }
        return false;
    }

    // After an indexed With argument, the measured '=' belongs to the argument expression (#5866).
    private bool WithArgumentComparisonAhead(ParserRuleContext context)
    {
        var dot = 2;
        while (TokenStream.LA(dot) == DOT && TokenStream.LA(dot + 2) == DOT) dot += 2;
        return IndexedWithArgumentFollowingToken(context, dot) == EQ;
    }

    // In `.Picture1.Move .Text1.Left, ...`, the space starts the arguments, not another receiver member (#6604).
    private bool WithRelativeCallReceiverAhead(ParserRuleContext context) =>
        TokenStream.LA(1) == DOT && TokenStream.LA(3) == DOT && TokenStream.LA(4) != PRINT
        && TokenStream.LA(5) == WS && TokenStream.LA(6) == DOT && InsideWith(context);

    private static bool InsideWith(ParserRuleContext context)
    {
        for (var parent = context.Parent as ParserRuleContext; parent != null; parent = parent.Parent as ParserRuleContext)
            if (parent is WithStmtContext) return true;
        return false;
    }

    // Keep the existing adjacent-item parse for a bare `!key.Member` in an output list.
    private bool WithBangMemberAhead(ParserRuleContext context) =>
        GoesOnAfterBang(context.Parent)
        && (context.Parent.Parent is not VsICSContext { Parent: OutputList_ExpressionContext } || BangIndexAndMemberAhead())
        && InsideWith(context);

    private bool IndexedWithBangOutputMemberAhead(ParserRuleContext context) =>
        context.Parent is VsICSContext { Parent: OutputList_ExpressionContext }
        && BangIndexAndMemberAhead() && InsideWith(context);

    private bool BangIndexAndMemberAhead()
    {
        if (!DictionaryCallAhead(1)) return false;
        var i = 2;
        if (TokenStream.LA(1) != BRACKETED_BANG_KEY)
        {
            if (TokenStream.LA(1) == WS) i++;
            if (TokenStream.LA(i) == WS) i++;
            if (TokenStream.LA(i) == L_SQUARE_BRACKET)
            {
                while (TokenStream.LA(i) is not (R_SQUARE_BRACKET or NEWLINE or TokenConstants.EOF)) i++;
                if (TokenStream.LA(i++) != R_SQUARE_BRACKET) return false;
            }
            else
            {
                var identifierStarts = Atn.NextTokens(Atn.ruleToStartState[RULE_ambiguousIdentifier]);
                while (identifierStarts.Contains(TokenStream.LA(i))) i++;
            }
        }
        if (TokenStream.LA(i) == WS) i++;
        if (TokenStream.LA(i) != LPAREN) return false;
        var depth = 0;
        do
        {
            var token = TokenStream.LA(i++);
            if (token is NEWLINE or TokenConstants.EOF) return false;
            if (token == LPAREN) depth++;
            if (token == RPAREN) depth--;
        } while (depth > 0);
        return TokenStream.LA(i) == DOT;
    }

    // Where a bang goes on like any other expression: in what is read, stored into or called, and in a With's object. `Call c!k!m.Take(1)` is
    // VB6's syntax error (measured, #8735).
    private static bool GoesOnAfterBang(RuleContext call) => call is ImplicitCallStmt_InStmtContext
        { Parent: LetStmtContext or VsICSContext or WithStmtContext or ICS_B_MemberProcedureCallContext };

    private static bool IndexedBangAllowed(ParserRuleContext context) => context.Parent switch
    {
        ICS_S_DictionaryCallContext bare => InsideWith(context) && (GoesOnAfterBang(bare.Parent) || GoesOnAfterBang(bare.Parent.Parent)),
        ICS_S_VariableOrProcedureCallContext or ICS_S_ProcedureOrArrayCallContext => context.Parent.Parent switch
        {
            ICS_S_MembersCallContext chain => GoesOnAfterBang(chain.Parent),
            ICS_S_MemberCallContext member => GoesOnAfterBang(member.Parent.Parent),
            var call => GoesOnAfterBang(call),
        },
        _ => false,
    };

    // A second bang, but not at the end of what is assigned to, which is unmeasured.
    private static bool SecondBangAllowed(ParserRuleContext context) => context.Parent.Parent switch
    {
        ICS_S_MembersCallContext chain => GoesOnAfterBang(chain.Parent),
        ICS_S_MemberCallContext member => member.Parent.Parent.Parent is not LetStmtContext && GoesOnAfterBang(member.Parent.Parent),
        var call => call.Parent is not LetStmtContext && GoesOnAfterBang(call),
    };

    // Where a statement's receiver ends: in `a.b(1).Clear x`, before `.Clear`. SLL predicts without the statement around
    // it, so it read `Err.Clear` as one member chain, found no dot left for the call, and the whole module was parsed again in LL
    // (#8499). `at` is the token index of a chain's first name. This gives the index of the last dot after it, 0 when no dot
    // follows, and -1 for a shape it doesn't know, which keeps the prediction ANTLR makes. Every caller asks from the chain's start,
    // so all of one chain's decisions agree.
    private int LastChainDot(int at, out int segments, out bool indexed) => LastChainDot(at, out segments, out indexed, out _);

    // `end` is the index of the token that ends the chain, where it is known.
    private int LastChainDot(int at, out int segments, out bool indexed, out int end)
    {
        var names = Atn.NextTokens(Atn.ruleToStartState[RULE_ambiguousIdentifier]);
        var hints = Atn.NextTokens(Atn.ruleToStartState[RULE_typeHint]);
        var last = 0;
        segments = 0;
        indexed = false;
        end = at;
        while (true)
        {
            if (TypeAt(at) is PSET or CIRCLE or SCALE) at = Next(at);
            else
            {
                if (TypeAt(at) == L_SQUARE_BRACKET || !names.Contains(TypeAt(at))) return -1;
                do at = Next(at);
                while (names.Contains(TypeAt(at)));
            }
            // `F!List1` looks a name up in F. Only a `!` with no name after it is F's own type.
            if (TypeAt(at) == EXCLAMATIONMARK && (TypeAt(Next(at)) == L_SQUARE_BRACKET || names.Contains(TypeAt(Next(at))))) return -1;
            if (hints.Contains(TypeAt(at))) at = Next(at);
            segments++;
            var called = TypeAt(at) == LPAREN;
            if (called && last == 0) indexed = true;
            while (TypeAt(at) == LPAREN)
                if (!SkipParentheses(ref at)) return -1;
            var next = TypeAt(at);
            end = at;
            if (next is EXCLAMATIONMARK or BRACKETED_BANG_KEY) return -1;
            if (next == WS)
            {
                var after = TypeAt(Next(at));
                if (after is EXCLAMATIONMARK or BRACKETED_BANG_KEY) return -1;
                if (after == LPAREN)
                {
                    // `a.b (1)` has an argument. `a.b (1).c` and `a.b (1)(2)` could be an index, so they stay as they were.
                    var past = Next(at);
                    if (!SkipParentheses(ref past)) return -1;
                    if (TypeAt(past) == WS) past = Next(past);
                    return TypeAt(past) is DOT or LPAREN or EXCLAMATIONMARK or BRACKETED_BANG_KEY ? -1 : last;
                }
                // The dot of `a.b .c` starts an argument. `a.b(1) .c` has its arguments.
                return called && after == DOT ? -1 : last;
            }
            if (next != DOT) return last;
            last = at;
            at = Next(at);
            if (TypeAt(at) == WS && ContinuedAt(at)) at = Next(at);
        }
    }

    // An index counts hidden tokens too, such as the space of a line continued before a dot. The parser and LA don't see them.
    private int Next(int index)
    {
        do index++;
        while (TokenAt(index) is { Channel: not TokenConstants.DefaultChannel });
        return index;
    }

    // The token at an index, or null past the end. LA reads the stream that far.
    private IToken TokenAt(int index)
    {
        if (index >= TokenStream.Size) TokenStream.LA(index - TokenStream.Index + 1);
        return index < TokenStream.Size ? TokenStream.Get(index) : null;
    }

    private int TypeAt(int index) => TokenAt(index)?.Type ?? TokenConstants.EOF;

    // LA and LT count from the current token, which is 1, and have no 0.
    private bool ContinuedAt(int index)
    {
        var offset = index < TokenStream.Index ? 0 : 1;
        for (var at = Math.Min(index, TokenStream.Index); at < Math.Max(index, TokenStream.Index); at = Next(at))
            offset += index < TokenStream.Index ? -1 : 1;
        return MemberContinuationBefore(offset);
    }

    private bool SkipParentheses(ref int at)
    {
        var depth = 0;
        do
        {
            var token = TypeAt(at);
            if (token is TokenConstants.EOF or NEWLINE) return false;
            at = Next(at);
            if (token == LPAREN) depth++;
            if (token == RPAREN) depth--;
        } while (depth > 0);
        return true;
    }

    // The statements that call a member of a receiver.
    private static bool CallsMember(RuleContext statement) => statement is ICS_B_MemberProcedureCallContext
        or ECS_MemberProcedureCallContext or LineStmtContext or PsetStmtContext or CircleStmtContext or ScaleStmtContext;

    // `Err.Clear` and `Call a(1).Clear`: a receiver of one name, or one name with an index, and then the member called (#8499).
    private bool StatementReceiverAhead(ParserRuleContext context, bool indexed) =>
        CallsMember(context.Parent) && LastChainDot(TokenStream.Index, out var segments, out var withIndex) > 0
        && segments == 2 && withIndex == indexed;

    // The dot of the member a statement calls isn't its receiver's: the second of `a.b.Clear` (#8499).
    private bool AtStatementCalleeDot(ICS_S_MembersCallContext context) =>
        context.Parent is ImplicitCallStmt_InStmtContext call && CallsMember(call.Parent) && DotAhead() is > 0 and var dot
        && LastChainDot(FirstName(context.Start.TokenIndex), out _, out _) == dot;

    // In a With block `.Clear` has no receiver of its own (#8499).
    private bool ReceiverlessCallAhead(ICS_B_MemberProcedureCallContext context) =>
        DotAhead() is > 0 and var dot && LastChainDot(FirstName(dot), out _, out _) == 0;

    // `ReDim b(5)`: a bare name, whose new bounds follow (#8499).
    private bool RedimNameAhead(ParserRuleContext context) =>
        context.Parent is RedimSubStmtContext && LastChainDot(TokenStream.Index, out _, out _) == 0;

    // The index of a dot that comes next, or 0.
    private int DotAhead() => TypeAt(TokenStream.Index) == DOT ? TokenStream.Index : 0;

    // The first name of a chain that starts at a token, which in a With block is a dot.
    private int FirstName(int at)
    {
        if (TypeAt(at) == WS) at = Next(at);
        if (TypeAt(at) == DOT) at = Next(at);
        return TypeAt(at) == WS && ContinuedAt(at) ? Next(at) : at;
    }

    // Prefer a complete simple call in SLL, but leave a following member/dictionary selector attached.
    private bool StandaloneCallAhead(ParserRuleContext context)
    {
        if (context.Parent is RedimSubStmtContext) return false;
        var i = 2;
        if (Atn.NextTokens(Atn.ruleToStartState[RULE_typeHint]).Contains(TokenStream.LA(i))) i++;
        if (TokenStream.LA(i) == WS) i++;
        if (TokenStream.LA(i) != LPAREN) return false;
        do
        {
            var depth = 0;
            do
            {
                var token = TokenStream.LA(i++);
                if (token == TokenConstants.EOF) return false;
                if (token == LPAREN) depth++;
                if (token == RPAREN) depth--;
            } while (depth > 0);
        } while (TokenStream.LA(i) == LPAREN);
        if (TokenStream.LA(i) == WS) i++;
        return TokenStream.LA(i) is not (DOT or EXCLAMATIONMARK or BRACKETED_BANG_KEY);
    }

    // A physical newline between adjacent parser tokens was hidden or skipped by the lexer (#5871).
    private bool MemberContinuationBefore(int offset)
    {
        var next = TokenStream.LT(offset);
        if (next.Type == WS && next.Text.Contains('_')) return true;
        var previous = PreviousMemberToken(offset);
        var before = next.StartIndex - 1;
        return previous != null && before > previous.StopIndex && next.InputStream is { } source
            && source.GetText(new Antlr4.Runtime.Misc.Interval(before, before)) is "\r" or "\n";
    }

    private IToken PreviousMemberToken(int offset) => TokenStream.LT(offset == 1 ? -1 : offset - 1);

    // `rs!Name` with no dot, bracket or bang after it can't start a member call. SLL has to choose while it's still inside `!Name`, where
    // the two read alike, and it took the member call: one `rs!Name = x` sent its whole module to LL.
    private bool PlainBangAhead()
    {
        var names = Atn.NextTokens(Atn.ruleToStartState[RULE_ambiguousIdentifier]);
        var at = TokenStream.Index;
        if (TypeAt(at) == L_SQUARE_BRACKET || !names.Contains(TypeAt(at))) return false;
        at = Next(at);
        if (TypeAt(at) == EXCLAMATIONMARK)
        {
            at = Next(at);
            if (!names.Contains(TypeAt(at))) return false;
            if (TypeAt(at) == L_SQUARE_BRACKET)
                do at = Next(at);
                while (TypeAt(at) is not (R_SQUARE_BRACKET or NEWLINE or TokenConstants.EOF));
        }
        else if (TypeAt(at) != BRACKETED_BANG_KEY) return false;
        at = Next(at);
        if (TypeAt(at) == WS) at = Next(at);
        else if (Atn.NextTokens(Atn.ruleToStartState[RULE_typeHint]).Contains(TypeAt(at))) return false;
        return TypeAt(at) is not (DOT or EXCLAMATIONMARK or BRACKETED_BANG_KEY or LPAREN);
    }

    private bool DictionaryCallAhead(int offset)
    {
        if (TokenStream.LA(offset) == BRACKETED_BANG_KEY) return true;
        var indentedBang = TokenStream.LA(offset) == WS;
        if (indentedBang)
        {
            if (TokenStream.LA(offset + 1) != EXCLAMATIONMARK || !MemberContinuationBefore(offset)) return false;
            offset++;
        }
        if (TokenStream.LA(offset) != EXCLAMATIONMARK) return false;
        var key = offset + 1;
        var continuedKey = MemberContinuationBefore(key);
        // The indented bang on its own continued line is the form measured in #5871.
        if (indentedBang && !continuedKey) return false;
        var identifierStarts = Atn.NextTokens(Atn.ruleToStartState[RULE_ambiguousIdentifier]);
        if (continuedKey)
        {
            // An attached bang before a continuation is a Single type character, as in c! _ / k (#5871).
            var previous = PreviousMemberToken(offset);
            if (previous != null && previous.StopIndex + 1 == TokenStream.LT(offset).StartIndex
                && (previous.Type == R_SQUARE_BRACKET
                    || previous.Type != L_SQUARE_BRACKET && identifierStarts.Contains(previous.Type))) return false;
            if (TokenStream.LA(key) == WS) key++;
        }
        return identifierStarts.Contains(TokenStream.LA(key));
    }

    // In a bang chain, an adjacent `!key` is another lookup. In an output list, taking the bang as
    // the previous key's Single suffix would let the next key parse as a separate item (#5875).
    private bool BangTypeHintAhead()
    {
        var current = Context is TypeHintContext ? Context.Parent : Context;
        if (current is not DictionaryCallStmtContext bang) return true;
        if (bang.Parent is not DictionaryCallTailContext && bang.Parent.Parent?.Parent is not VsICSContext) return true;
        if (bang.Parent is not (DictionaryCallTailContext or ICS_S_VariableOrProcedureCallContext or ICS_S_ProcedureOrArrayCallContext))
            return true;
        return !DictionaryCallAhead(1);
    }

    // A member name with `(` right after it is the member's call or index, never a bare member and then a parenthesised
    // value, except in ReDim, whose subscripts follow the bare member: `ReDim a.b(5)`. SLL predicts without the caller's
    // context, so where a later operator kept the bare member alive, as in `f(a.b(i), g(1) + 1)` or
    // `If ... Not obj.Items(i).Visible Then`, it took the bare member and the whole module fell back to LL (#6961). LL takes
    // the call there.
    private bool IndexedMemberAhead(ParserRuleContext context)
    {
        for (var parent = context; parent != null; parent = parent.Parent as ParserRuleContext)
        {
            if (parent is SubscriptsContext) break;   // a call inside the bounds: `ReDim b(a.Size(n))`
            if (parent is RedimSubStmtContext)
            {
                // `ReDim a.b(1).c(5)`: only the last name is bare (#8499).
                if (LastChainDot(TokenStream.Index, out _, out _) <= 0) return false;
                break;
            }
            if (parent is BlockStmtContext) break;
        }
        var i = 2;
        if (TokenStream.LA(1) == L_SQUARE_BRACKET)
        {
            while (TokenStream.LA(i) is not (R_SQUARE_BRACKET or TokenConstants.EOF)) i++;
            if (TokenStream.LA(i) == R_SQUARE_BRACKET) i++;
        }
        if (Atn.NextTokens(Atn.ruleToStartState[RULE_typeHint]).Contains(TokenStream.LA(i))) i++;
        return TokenStream.LA(i) == LPAREN;
    }

    // In output lists a name followed by parentheses stays a call (#3248), never two items.
    private bool OutputBareNameAhead(bool standalone = false)
    {
        var inOutput = standalone;
        for (var parent = Context; parent != null; parent = parent.Parent as ParserRuleContext)
        {
            if (parent is OutputList_ExpressionContext) { inOutput = true; break; }
            if (parent is BlockStmtContext) break;
        }
        if (!inOutput) return true;
        var i = 2;
        if (TokenStream.LA(1) == L_SQUARE_BRACKET)
        {
            while (TokenStream.LA(i) is not (R_SQUARE_BRACKET or TokenConstants.EOF)) i++;
            if (TokenStream.LA(i) == R_SQUARE_BRACKET) i++;
        }
        if (standalone && DictionaryCallAhead(i)) return false;
        if (Atn.NextTokens(Atn.ruleToStartState[RULE_typeHint]).Contains(TokenStream.LA(i))) i++;
        if (TokenStream.LA(i) == WS) i++;
        return TokenStream.LA(i) != LPAREN && (!standalone || TokenStream.LA(i) != DOT);
    }

    // Only the measured +, -, & and = boundaries change here (#3248, measuring PR #3249).
    // Other operators after a positioning clause retain their existing expression parse until measured.
    private bool OutputValueAhead()
    {
        if (TokenStream.LA(1) is not (SPC or TAB)) return true;
        var i = 2;
        if (TokenStream.LA(i) == WS) i++;
        // A member receiver such as tab.Caption is a name, not a positioning clause.
        if (TokenStream.LA(i) == DOT) return true;
        if (TokenStream.LA(i) == LPAREN)
        {
            var argument = i + 1;
            if (TokenStream.LA(argument) == WS) argument++;
            if (TokenStream.LA(argument) == RPAREN) return true; // Empty calls retain their unmeasured expression fallback.
            var depth = 0;
            do
            {
                var token = TokenStream.LA(i++);
                if (token == TokenConstants.EOF) return false;
                if (token == LPAREN) depth++;
                if (token == RPAREN) depth--;
            } while (depth > 0);
            if (TokenStream.LA(i) == WS) i++;
        }
        return TokenStream.LA(i) is POW or MULT or DIV or IDIV or MOD or NEQ or LT or GT or LEQ or GEQ
            or LIKE or IS or AND or OR or XOR or EQV or IMP;
    }

    // Whether a label can stand here: nothing is before it on its line but a line number. After a colon VB6 reads the same words as
    // a call, whatever the colon follows (measured, #7969): a `Case 1:`, an `Else:`, another label, or a line number's own colon.
    private bool AtLineHead()
    {
        var i = -1;
        while (Before() == WS) i--;
        if (Before() == INTEGERLITERAL)
        {
            i--;
            while (Before() == WS) i--;
        }
        return Before() is null or NEWLINE;

        int? Before() => TokenStream.LT(i)?.Type;
    }

    // `DoEvents:` runs DoEvents, any number of times in a procedure. It's the one reserved word that the lexer gives as a name (measured, #9121).
    private bool AtDoEvents(int i = 1) => TokenStream.LT(i) is { Type: IDENTIFIER } name && name.Text.Equals("DoEvents", StringComparison.OrdinalIgnoreCase);

    // `DoEvents: Next` as the first line of a body: a statement and the closing line, and no head of that line.
    private bool BeforeDoEvents()
    {
        var i = 1;
        while (TokenStream.LA(i) is WS or COLON or NEWLINE or INTEGERLITERAL) i++;
        return AtDoEvents(i);
    }

    // Bodies are factored, so that prediction doesn't read on to a block's closing line at every nesting level (#3210). So a closing
    // line's label or number has to be kept outside the body here (#223): the body goes on only where none is ahead.
    private bool BodyGoesOn() => !ClosingHeadAhead(pastNumbers: true);

    // Lines holding a number alone can end a body (#5835), and one before a closing line's head does: `17`, then `Skip: Loop`.
    private bool NumbersGoOn() => !ClosingHeadAhead(pastNumbers: false);

    // After a colon, `Do: Skip: Loop`, the name is a call and so a statement.
    private bool StartsWithStatement() => !ClosingHeadAhead(pastNumbers: true, newline: AtLineHead());

    private bool ClosingHeadAhead(bool pastNumbers, bool newline = false)
    {
        var i = 1;
        while (true)
        {
            for (; TokenStream.LA(i) is WS or COLON or NEWLINE; i++)
                if (TokenStream.LA(i) != WS)
                    newline = TokenStream.LA(i) == NEWLINE;
            if (!newline)
                return false;
            if (!pastNumbers || TokenStream.LA(i) != INTEGERLITERAL)
                break;
            var end = i + 1;
            while (TokenStream.LA(end) is WS or COLON) end++;
            if (TokenStream.LA(end) != NEWLINE)
                break;
            i = end;
        }
        var head = false;
        if (TokenStream.LA(i) == INTEGERLITERAL)
        {
            head = true;
            i++;
            if (TokenStream.LA(i) == WS) i++;
            if (TokenStream.LA(i) == COLON)
            {
                // A name after the number's own colon is a call (#7969).
                i++;
                if (TokenStream.LA(i) == WS) i++;
                return ClosesBlock(TokenStream.LA(i));
            }
        }
        if (Atn.NextTokens(Atn.ruleToStartState[RULE_labelName]).Contains(TokenStream.LA(i)) && !AtDoEvents(i))
        {
            if (TokenStream.LA(i) == L_SQUARE_BRACKET)
                while (TokenStream.LA(i) is not (R_SQUARE_BRACKET or NEWLINE or TokenConstants.EOF)) i++;
            i++;
            if (TokenStream.LA(i) == WS) i++;
            if (TokenStream.LA(i) != COLON)
                return false;
            head = true;
            do
            {
                i++;
                if (TokenStream.LA(i) == WS) i++;
            } while (TokenStream.LA(i) == COLON);
        }
        return head && ClosesBlock(TokenStream.LA(i));

        bool ClosesBlock(int token) => token is NEXT or LOOP or WEND or END_WITH or END_SELECT or CASE
            or END_IF or ELSEIF or ELSE;
    }

    // Between module elements, only moduleBody owns the separator. Otherwise SLL can let block
    // consume it and return from the module before the next procedure (#6212).
    private bool AtModuleBodyEnd()
    {
        // Advance one token at a time: LA(i) rescans the buffered tokens for each i.
        var input = TokenStream;
        var start = input.Index;
        var marker = input.Mark();
        try
        {
            while (input.LA(1) is WS or COLON or NEWLINE)
                input.Consume();
            return input.LA(1) is TokenConstants.EOF or MACRO_ELSEIF or MACRO_ELSE or MACRO_END_IF;
        }
        finally
        {
            input.Seek(start);
            input.Release(marker);
        }
    }

    // A colon before an apostrophe or a spaced Rem stays visible. Only take it at the module's end
    // if the lexer consumed a comment between it and the newline or EOF (#6605).
    private bool ModuleEndCommentAfterColon()
    {
        var offset = TokenStream.LA(2) == WS ? 3 : 2;
        var next = TokenStream.LT(offset);
        var beforeComment = TokenStream.LT(offset - 1);
        if (next.Type is not (NEWLINE or TokenConstants.EOF) || beforeComment.InputStream is not { } source)
            return false;
        var start = beforeComment.StopIndex + 1;
        var end = next.Type == TokenConstants.EOF ? source.Size : next.StartIndex;
        if (start >= end)
            return false;
        var prefix = source.GetText(new Antlr4.Runtime.Misc.Interval(start, Math.Min(start + 2, end - 1)));
        return prefix[0] == '\'' || prefix.Equals("Rem", StringComparison.OrdinalIgnoreCase);
    }
}

// module ----------------------------------

startRule
   : module EOF
   ;

module
   : WS? NEWLINE* (moduleHeader NEWLINE +)? moduleReferences? NEWLINE* controlProperties? NEWLINE* moduleConfig? NEWLINE* moduleAttributes? NEWLINE* moduleOptions? NEWLINE*
     (moduleBody (WS? {ModuleEndCommentAfterColon()}? COLON)?)? (WS? NEWLINE)* WS?
   ;

moduleReferences
   : moduleReference+
   ;

moduleReference
   : OBJECT WS? EQ WS? moduleReferenceValue (SEMICOLON WS? moduleReferenceComponent)? NEWLINE*
   ;

moduleReferenceValue
   : STRINGLITERAL
   ;

moduleReferenceComponent
   : STRINGLITERAL
   ;

moduleHeader
   : VERSION WS DOUBLELITERAL (WS CLASS)?
   ;

moduleConfig
   : BEGIN NEWLINE + moduleConfigElement + END NEWLINE +
   ;

// The trailing WS? is not cosmetic. VB6 writes a decoded comment after the value in almost every header
// it generates -- `MultiUse = -1  'True` -- and COMMENT is on the hidden channel, so what reaches the
// parser is the whitespace in front of it. NEWLINE absorbs leading whitespace itself, but only when a
// newline actually follows it, so the spaces before a comment are tokenized as WS and the rule has to
// accept them. Without this, every .cls VB6 ever wrote fails to parse at line 3.
moduleConfigElement
   : ambiguousIdentifier WS? EQ WS? signedLiteral WS? NEWLINE
   ;

moduleAttributes
   : (attributeStmt blockSep) +
   ;

moduleOptions
   : (moduleOption blockSep) +
   ;

// `Option Base _ 1` — WS? because a directive was the likeliest member of this family to turn out
// line-oriented, and measurement says it is not. See the note on selectCaseStmt.
moduleOption
   : OPTION_BASE WS? INTEGERLITERAL # optionBaseStmt
   | OPTION_COMPARE WS (BINARY | TEXT) # optionCompareStmt
   | OPTION_EXPLICIT # optionExplicitStmt
   | OPTION_PRIVATE_MODULE # optionPrivateModuleStmt
   ;

// A module block consumes adjacent statements together. Allowing another immediately after it
// makes prediction scan entire nested blocks to choose between continuing and starting a new block (#3210).
moduleBody
   : moduleBlock (blockSep moduleBodyElement (blockSep moduleBlock)?)*
   | moduleBodyElement (blockSep moduleBlock)? (blockSep moduleBodyElement (blockSep moduleBlock)?)*
   ;

moduleBodyElement
   : moduleOption
   | declareStmt
   | enumerationStmt
   | eventStmt
   | functionStmt
   | macroIfThenElseStmt
   | propertyGetStmt
   | propertySetStmt
   | propertyLetStmt
   | subStmt
   | typeStmt
   ;

// controls ----------------------------------

controlProperties
	: WS? BEGIN WS cp_ControlType WS cp_ControlIdentifier WS? NEWLINE+ cp_Properties* END NEWLINE*
	;

cp_Properties
	: cp_SingleProperty
	| cp_NestedProperty
	| controlProperties;

// A designer property line. The name may be a bare DESIGNER_KEY:
// VB6 writes `_ExtentX`, `_ExtentY` and `_Version` into the Begin block of every ActiveX control, and a
// VB6 identifier may not begin with an underscore. One lexer serves both halves of a .frm, so when the
// underscore stopped being an identifier character these keys stopped lexing — a false rejection of
// Microsoft-authored files, found by an adversarial review running the real template corpus rather than
// by the conformance corpus, which contains no designer blocks at all.
// The trailing WS? is the designer-block half of the same thing moduleConfigElement documents:
// `Enabled = 0   'False` leaves whitespace in front of a hidden comment.
cp_SingleProperty
	// Saved text is data: the form reader and UserControl bag interpret it, not the code parser (#4741).
	: WS? (
	    DESIGNER_KEY (LPAREN INTEGERLITERAL RPAREN)? (DOT ambiguousIdentifier (LPAREN INTEGERLITERAL RPAREN)?)*
	  | ambiguousIdentifier COLON INTEGERLITERAL
	  | ambiguousIdentifier LPAREN INTEGERLITERAL RPAREN ambiguousIdentifier LPAREN INTEGERLITERAL RPAREN
	  | implicitCallStmt_InStmt
	  | graphicsKeywordName
	  | CURRENCY
	  ) WS? EQ (~(NEWLINE | DESIGNER_UNTERMINATED_STRING))*
	  // An unterminated string's token holds the line's end, so it stands in for the first NEWLINE.
	  (NEWLINE | DESIGNER_UNTERMINATED_STRING) NEWLINE*
	;

cp_PropertyName
	: (OBJECT DOT)? ambiguousIdentifier (LPAREN signedLiteral RPAREN)? (DOT ambiguousIdentifier (LPAREN signedLiteral RPAREN)?)*
	;

cp_PropertyValue
    : DOLLAR? (signedLiteral | (LBRACE ambiguousIdentifier RBRACE) | POW ambiguousIdentifier)
    ;

cp_NestedProperty
	: WS? BEGINPROPERTY WS (ambiguousIdentifier | graphicsKeywordName | CURRENCY) (LPAREN INTEGERLITERAL RPAREN)? (WS GUID)? NEWLINE+ (cp_Properties+)? ENDPROPERTY NEWLINE+
	;

cp_ControlType
	: complexType
	;

cp_ControlIdentifier
	: ambiguousIdentifier
	| graphicsKeywordName
	;

// block ----------------------------------

// A module block has no closing line for a trailing number to stand before (#5835).
moduleBlock
   : block ({AtModuleBodyEnd()}? blockSep)? {$block.ctx.trailingLineNumbers() is null}?
   ;

attributeStmt
   : ATTRIBUTE WS implicitCallStmt_InStmt WS? EQ WS? signedLiteral (WS? COMMA WS? signedLiteral)*
   ;

block
   : {StartsWithStatement()}? colonSep? (emptyLineNumber blockSep)* lineHead? blockStmt
     ( {BodyGoesOn()}? (colonSep blockStmt
     | lineSep (emptyLineNumber blockSep)* lineHead? blockStmt
     ))*
     ({NumbersGoOn()}? lineSep trailingLineNumbers)?
   | trailingLineNumbers
   ;

// A number can be the last line of a body, or its only line (#5835). Leave the final separator for the closer.
trailingLineNumbers
   : emptyLineNumber ({NumbersGoOn()}? lineSep emptyLineNumber)*
   ;

// What may stand at the head of a LINE, before the first statement on it.
//
// Inside a block this is reachable only after a `lineSep` — a separator containing a real line
// break — and never after a `colonSep`. A block's own first line can follow a colon, as in `Case 1: Foo: Bar`, and
// `lineLabel` asks about that itself (#7969). VB6 allows a label only at the head of a line: `Skip: x = 1` is
// legal and `z = 1: Here: z = 2` is not, and the second is not merely refused, it is READ AS A CALL
// ("Sub or Function not defined"). So a head reachable after a colon would not just over-accept, it would
// invent a jump target the program does not have. That is why `block` distinguishes its two separators.
//
// The order is measured, not assumed: `10 Skip: stmt` is legal and `Skip: 10 stmt` is a syntax error.
//
// The number's colon and a label are alternatives, for `10: Skip: stmt` calls Skip (measured, #7969).
lineHead
   : lineNumber WS? (COLON WS? | lineLabel WS?)?
   | lineLabel WS?
   ;

// A separator made only of colons: still the same line.
colonSep
   : (WS? COLON WS?) +
   ;

// A separator containing at least one real line break, with any colons either side of it. This is the
// only place a lineHead may follow.
lineSep
   : (WS? COLON WS?)* WS? NEWLINE WS? (WS? (NEWLINE | COLON) WS?)*
   ;

// The separator before a closing line's head, `Skip: Next`: its last part is the line break. After a colon the name would be a call,
// `: Skip: Next` (measured, #7969), and so a statement of the body.
headSep
   : {!BeforeDoEvents()}? ((WS? COLON WS?)* WS? NEWLINE WS?)+
   ;

// A line number with NO statement after it on the line. `10` alone is a legal jump target, and so is
// `10 Rem a remark` once the remark is a comment — both leave a number with an empty line behind it.
// Without this the number is an "extraneous input" and the whole procedure fails to parse.
//
// It labels the NEXT executable statement. That needs no runtime change: CollectLineNumbers already
// carries an unclaimed number forward to the following blockStmt, which is exactly the semantics — and
// `GoTo 10` over `10 Rem x` was measured landing on the statement after the remark.
emptyLineNumber
   : lineNumber WS? COLON? WS?
   ;

// A statement separator: a newline, a colon, or any run of them.
//
// The colon USED to live in the NEWLINE lexer rule as `COLON ' '` — a colon counted only when a space
// followed it. That rejected `a = 1:b = 2`, `a::b`, a trailing colon, a line of only colons, and a colon
// before Else, all of which VB6 accepts and all of which are ordinary style. It cannot be fixed there:
// widening NEWLINE to swallow a bare colon deletes the very token `lineLabel` needs, so a label would
// stop being a label. Separating statements is a PARSER concern, so it moved here.
//
// A body may end on a separator, `Debug.Print 1:`, and that one is the closer's: every rule that closes a block asks for a separator
// before it. `block` had an optional one of its own too, so a colon and a newline could be split between the two. SLL can't choose
// between those without the caller, so one such colon sent its whole module to the LL pass, many times slower (#7988). Only a
// module's own statements, which nothing closes, keep one: `moduleBlock`.
blockSep
   : (WS? (NEWLINE | COLON) WS?) +
   ;

blockStmt
   : appActivateStmt
   | attributeStmt
   | chDirStmt
   | chDriveStmt
   | closeStmt
   | constStmt
   | dateStmt
   | deleteSettingStmt
   | deftypeStmt
   | doLoopStmt
   | endStmt
   | eraseStmt
   | errorStmt
   | exitStmt
   | continueStmt
   | explicitCallStmt
   | filecopyStmt
   | forEachStmt
   | forNextStmt
   | getStmt
   | goSubStmt
   | goToStmt
   | ifThenElseStmt
   | implementsStmt
   | inputStmt
   | killStmt
   | timeStmt
   | lsetStmt
   | rsetStmt
   | setStmt
   | scaleStmt
   | psetStmt
   | circleStmt
   | {!CallWithComparisonAhead($ctx)}? letStmt
   | lineInputStmt
   | lineLabel
   // After the label, since `Beep:` alone on a line is one (measured, #8845).
   | beepStmt
   | loadStmt
   | lockStmt
   | macroIfThenElseStmt
   | midStmt
   | mkdirStmt
   | nameStmt
   | onErrorStmt
   | onGoToStmt
   | onGoSubStmt
   | openStmt
   | printStmt
   | putStmt
   | raiseEventStmt
   | randomizeStmt
   | redimStmt
   | resetStmt
   | resumeStmt
   | returnStmt
   | rmdirStmt
   | lineStmt
   | savepictureStmt
   | saveSettingStmt
   | seekStmt
   | selectCaseStmt
   | sendkeysStmt
   | setattrStmt
   | stopStmt
   | unloadStmt
   | unlockStmt
   | variableStmt
   | whileWendStmt
   | widthStmt
   | withStmt
   | writeStmt
   | implicitCallStmt_InBlock
   ;

// statements ----------------------------------

appActivateStmt
   : APPACTIVATE WS valueStmt (WS? COMMA WS? valueStmt)?
   ;

beepStmt
   : BEEP
   ;

chDirStmt
   : CHDIR WS valueStmt
   ;

chDriveStmt
   : CHDRIVE WS valueStmt
   ;

closeStmt
   : CLOSE (WS fileNumber (WS? COMMA WS? fileNumber)*)?
   ;

constStmt
   : (publicPrivateGlobalVisibility WS)? CONST WS constSubStmt (WS? COMMA WS? constSubStmt)*
   ;

constSubStmt
   : ambiguousIdentifier typeHint? (WS asTypeClause)? WS? EQ WS? valueStmt
   ;

dateStmt
   : DATE DOLLAR? WS? EQ WS? valueStmt
   ;

// `Lib WS? "x"` / `Alias WS? "x"` — a Declare line is long and gets continued before the library name.
// Measured, not reasoned: vb6.exe accepts both the continuation and the wholly unseparated `Lib"kernel32"`.
// See the note on selectCaseStmt for why this pair needed measuring where the keyword pairs did not.
declareStmt
   : (visibility WS)? DECLARE WS (PTRSAFE WS)? (FUNCTION typeHint? | SUB) WS ambiguousIdentifier typeHint? WS LIB WS? STRINGLITERAL (WS ALIAS WS? STRINGLITERAL)? (WS? argList)? (WS asTypeClause)?
   ;

deftypeStmt
   : (DEFBOOL | DEFBYTE | DEFINT | DEFLNGLNG | DEFLNGPTR | DEFLNG | DEFCUR | DEFSNG | DEFDBL | DEFDEC | DEFDATE | DEFSTR | DEFOBJ | DEFVAR) WS letterrange (WS? COMMA WS? letterrange)*
   ;

deleteSettingStmt
   : DELETESETTING WS valueStmt (WS? COMMA WS? valueStmt (WS? COMMA WS? valueStmt)?)?
   ;

doLoopStmt
   : DO (headSep lineHead | blockSep (block (headSep lineHead | blockSep))?) LOOP # doBlockLoop
   | DO WS (WHILE | UNTIL) WS valueStmt (headSep lineHead | blockSep (block (headSep lineHead | blockSep))?) LOOP # doWhileBlockLoop
   | DO (headSep lineHead | blockSep (block (headSep lineHead | blockSep))?) LOOP WS (WHILE | UNTIL) WS valueStmt # doBlockWhileLoop
   ;

endStmt
   : END
   ;

// At least ONE member. VB6 refuses an empty Enum outright — "Enum without members not allowed" — and the
// Kleene star accepted it silently. `typeStmt` carries the identical rule for the identical reason.
enumerationStmt
   : (publicPrivateVisibility WS)? ENUM WS ambiguousIdentifier blockSep (enumerationStmt_Constant)+ END_ENUM
   ;

enumerationStmt_Constant
   : ambiguousIdentifier (WS? EQ WS? valueStmt)? blockSep
   ;

eraseStmt
   : ERASE WS valueStmt (WS? COMMA WS? valueStmt)*
   ;

errorStmt
   : ERROR WS valueStmt
   ;

eventStmt
   : (visibility WS)? EVENT WS ambiguousIdentifier WS? argList
   ;

exitStmt
   : EXIT_DO
   | EXIT_FOR
   | EXIT_FUNCTION
   | EXIT_PROPERTY
   | EXIT_SUB
   ;

continueStmt
   : CONTINUE_DO
   ;

filecopyStmt
   : FILECOPY WS valueStmt WS? COMMA WS? valueStmt
   ;

// `For _ Each` — WS? between the two keywords; see the note on selectCaseStmt for why that is not a widening.
forEachStmt
   : FOR WS? EACH WS (element=ambiguousIdentifier typeHint? | counterWith=withForCounter | counterMember=memberForCounter) WS IN WS collection=implicitCallStmt_InStmt
       {!System.Array.Exists(new[] { "Nothing", "True", "False", "Null", "Empty" }, keyword => string.Equals($collection.text, keyword, System.StringComparison.OrdinalIgnoreCase))}? (headSep lineHead | blockSep (block (headSep lineHead | blockSep))?) NEXT (WS (ambiguousIdentifier | nextMember=memberForCounter | nextWith=withForCounter))?
   ;

forNextStmt
   : FOR WS (iCS_S_VariableOrProcedureCall typeHint? (WS asTypeClause)? | counterWith=withForCounter | counterMember=memberForCounter)
     WS? EQ WS? valueStmt WS TO WS valueStmt (WS STEP WS valueStmt)? (headSep lineHead | blockSep (block (headSep lineHead | blockSep))?)
     NEXT (WS (ambiguousIdentifier typeHint? | nextMember=memberForCounter | nextWith=withForCounter))?
   ;

withForCounter
   : {InsideWith($ctx)}? iCS_S_MemberCall+
   ;

// `t.N`, `t.I.K`, `Module1.i`, `a(1)`, `u(1).N` and `Project1.Module1.r.A(1)`.
memberForCounter
   : forCounterPart (DOT forCounterPart)+
   | ambiguousIdentifier typeHint? forCounterIndex
   ;

forCounterPart
   : ambiguousIdentifier typeHint? forCounterIndex?
   ;

functionStmt
   : (visibility WS)? (STATIC WS)? FUNCTION WS ambiguousIdentifier typeHint? (WS? argList)? (WS asTypeClause)? blockSep (block blockSep)? END_FUNCTION
   ;

getStmt
   : GET WS fileNumber WS? COMMA WS? position=valueStmt? WS? COMMA WS? target=valueStmt
   ;

goSubStmt
   : GOSUB WS valueStmt
   ;

goToStmt
   : GOTO WS valueStmt
   ;

// One branch of a SINGLE-LINE If: a colon-joined run of statements, all of which belong to the branch.
//
// Measured, because the naive reading is wrong and wrong in the dangerous direction. In
// `If False Then A : B` VB6 runs NEITHER statement — the whole joined tail is the Then branch, not just
// the first. Treating B as unconditional would silently execute code the program said not to.
//
// A colon may also sit immediately before Else (`If c Then A : Else B`), so the trailing statement after a
// colon is optional. Newlines are deliberately NOT accepted here: that is what separates the single-line
// form from the block form.
inlineIfBody
   : (WS? COLON WS?)* blockStmt (WS? COLON (WS? blockStmt)?)*
   ;

// The else body is OPTIONAL; an empty Then body requires a colon or an Else (#223, #5872). That asymmetry is measured, not an oversight:
// `If c Then x = 1 Else Rem nothing` is legal and `If c Then Rem nothing` is a syntax error. A comment is
// invisible to the parser either way, so the only way to accept the first is to allow an empty else — and
// a bare trailing `Else` with nothing at all after it turns out to be legal too, which is what makes this
// faithful rather than a widening. `Else Rem …` is a real idiom for a deliberately empty alternative.
// `WS?` after THEN, not `WS`. `If True Then: Debug.Print "A"` is legal and was refused, because the
// mandatory whitespace had nothing to match — inlineIfBody's own leading `(WS? COLON WS?)*` already
// admits the colon, so the space was being demanded twice and supplied once. Optional is safe by the
// adjacency argument used for the multi-word keywords: `ThenX` lexes as one IDENTIFIER, so THEN can only
// be adjacent to the next token if something separated them.
ifThenElseStmt
   : IF WS ifConditionStmt WS THEN WS?
     ((thenBody=inlineIfBody | thenTarget=lineNumber) (WS? ELSE (WS? elseBody=inlineIfBody | WS elseTarget=lineNumber)?)?
     | (COLON WS?)? ELSE (WS? elseBody=inlineIfBody | WS elseTarget=lineNumber)?) # inlineIfThenElse
   | IF WS ifConditionStmt WS THEN WS? COLON WS? # inlineIfThenElse
   | ifBlockStmt ifElseIfBlockStmt* ifElseBlockStmt? END_IF # blockIfThenElse
   ;

ifBlockStmt
   : IF WS ifConditionStmt WS THEN (headSep lineHead | blockSep ifBlockBody?)
   ;

// Prefer a head on the next line, `Skip: Else` or `30 End If`, to a bare call whose colon would otherwise end the body
// (#223). A head follows a real line break only, as in `block`: after a colon VB6 reads `Skip` as a call (#2529).
// Factor the shared body so prediction does not scan to End If at every nesting level (#3210).
ifBlockBody
   : block (headSep lineHead | blockSep)
   ;

ifConditionStmt
   : valueStmt
   ;

ifElseIfBlockStmt
   : ELSEIF WS ifConditionStmt WS THEN (headSep lineHead | blockSep ifBlockBody? | WS ifBlockBody)
   ;

ifElseBlockStmt
   : ELSE (headSep lineHead | blockSep ifBlockBody?)
   ;

implementsStmt
   : IMPLEMENTS WS ambiguousIdentifier
   ;

inputStmt
   : INPUT WS fileNumber (WS? COMMA WS? valueStmt) +
   ;

killStmt
   : KILL WS valueStmt
   ;

letStmt
   : (LET WS)? implicitCallStmt_InStmt WS? (EQ | PLUS_EQ | MINUS_EQ) WS? valueStmt
   ;

lineInputStmt
   : LINE_INPUT WS fileNumber WS? COMMA WS? valueStmt
   ;

loadStmt
   : LOAD WS valueStmt
   ;

lockStmt
   : LOCK WS number=fileNumber (WS? COMMA WS? (start=valueStmt (WS TO WS end=valueStmt)? | TO WS end=valueStmt))?
   ;

lsetStmt
   : LSET WS implicitCallStmt_InStmt WS? EQ WS? valueStmt
   ;

macroIfThenElseStmt
   : macroIfBlockStmt macroElseIfBlockStmt* macroElseBlockStmt? MACRO_END_IF
   ;

macroIfBlockStmt
   : MACRO_IF WS ifConditionStmt WS THEN NEWLINE + (moduleBody NEWLINE +)?
   ;

macroElseIfBlockStmt
   : MACRO_ELSEIF WS ifConditionStmt WS THEN NEWLINE + (moduleBody NEWLINE +)?
   ;

macroElseBlockStmt
   : MACRO_ELSE NEWLINE + (moduleBody NEWLINE +)?
   ;

midStmt
   : MID WS? LPAREN WS? argsCall WS? RPAREN
   ;

mkdirStmt
   : MKDIR WS valueStmt
   ;

nameStmt
   : NAME WS valueStmt WS AS WS valueStmt
   ;

// `Resume _ Next` — WS? between the two keywords; see the note on selectCaseStmt.
onErrorStmt
   : (ON_ERROR | ON_LOCAL_ERROR) WS (GOTO WS valueStmt COLON? | RESUME WS? NEXT)
   ;

onGoToStmt
   : ON WS valueStmt WS GOTO WS valueStmt (WS? COMMA WS? valueStmt)*
   ;

onGoSubStmt
   : ON WS valueStmt WS GOSUB WS valueStmt (WS? COMMA WS? valueStmt)*
   ;

openStmt
   : OPEN WS path=valueStmt WS FOR WS (APPEND | BINARY | INPUT | OUTPUT | RANDOM) (WS ACCESS WS (READ | WRITE | READ_WRITE))? (WS (SHARED | LOCK_READ | LOCK_WRITE | LOCK_READ_WRITE))? WS AS WS fileNumber (WS LEN WS? EQ WS? length=valueStmt)?
   ;

// `#` and any expression, or the expression alone (measured, #8787).
fileNumber
   : valueStmt
   ;

outputList
    : outputList_Expression (WS? (SEMICOLON | COMMA) WS? outputList_Expression? | {OutputAdjacentAhead()}? WS? outputList_Expression)*
    | (SEMICOLON | COMMA) WS? outputList_Expression? (WS? (SEMICOLON | COMMA) WS? outputList_Expression? | {OutputAdjacentAhead()}? WS? outputList_Expression)*
    ;

outputList_Expression
    : {!OutputValueAhead()}? (SPC | TAB) (WS? LPAREN WS? argsCall WS? RPAREN
        | {TokenStream.LA(TokenStream.LA(1) == WS ? 2 : 1) != LPAREN}?)
    | {OutputValueAhead()}? valueStmt
    ;

printStmt
   // A form's Print shares the output list; keep file Print first (#993).
   : PRINT WS fileNumber WS? COMMA (WS? outputList)?
   | PRINT ((WS | {TokenStream.LA(1) == DOT}?) outputList)?
   ;

propertyGetStmt
   : (visibility WS)? (STATIC WS)? PROPERTY_GET WS ambiguousIdentifier typeHint? (WS? argList)? (WS asTypeClause)? blockSep (block blockSep)? END_PROPERTY
   ;

propertySetStmt
   : (visibility WS)? (STATIC WS)? PROPERTY_SET WS ambiguousIdentifier (WS? argList)? blockSep (block blockSep)? END_PROPERTY
   ;

propertyLetStmt
   : (visibility WS)? (STATIC WS)? PROPERTY_LET WS ambiguousIdentifier (WS? argList)? blockSep (block blockSep)? END_PROPERTY
   ;

putStmt
   : PUT WS fileNumber WS? COMMA WS? position=valueStmt? WS? COMMA WS? target=valueStmt
   ;

raiseEventStmt
   : RAISEEVENT WS ambiguousIdentifier DOLLAR? (WS? LPAREN WS? (argsCall WS?)? RPAREN)?
   ;

randomizeStmt
   : RANDOMIZE (WS valueStmt)?
   ;

redimStmt
   : REDIM WS (PRESERVE WS)? redimSubStmt (WS? COMMA WS? redimSubStmt)*
   ;

redimSubStmt
   : implicitCallStmt_InStmt WS? LPAREN WS? subscripts WS? RPAREN (WS asTypeClause)?
   ;

resetStmt
   : RESET
   ;

resumeStmt
   : RESUME (WS (NEXT | ambiguousIdentifier | INTEGERLITERAL | HEXLITERAL | OCTALLITERAL))?
   ;

returnStmt
   : RETURN
   ;

rmdirStmt
   : RMDIR WS valueStmt
   ;

rsetStmt
   : RSET WS implicitCallStmt_InStmt WS? EQ WS? valueStmt
   ;

// VB6 graphics use coordinates and positional omissions, rather than tuple arithmetic (#988).
lineStmt
   : (receiver=implicitCallStmt_InStmt DOT WS?)? LINE WS?
     (startPoint=graphicsPoint WS?)? MINUS WS? endPoint=graphicsPoint
     (WS? COMMA WS? colour=graphicsValue? (WS? COMMA WS? graphicsBox)?)?
   ;

psetStmt
   : (receiver=implicitCallStmt_InStmt DOT WS?)? PSET WS? graphicsPoint (WS? COMMA WS? graphicsValue)?
   ;

circleStmt
   : (receiver=implicitCallStmt_InStmt DOT WS?)? CIRCLE WS? graphicsPoint WS? COMMA WS? graphicsValue
     (WS? COMMA WS? graphicsValue? (WS? COMMA WS? graphicsValue?
      (WS? COMMA WS? graphicsValue? (WS? COMMA WS? graphicsValue?)?)?)?)?
   ;

graphicsPoint
   : (STEP WS?)? LPAREN WS? graphicsValue WS? COMMA WS? graphicsValue WS? RPAREN
   ;

graphicsValue
   : valueStmt {!($valueStmt.ctx is VsAssignContext)}?
   ;

graphicsBox
   : IDENTIFIER {string.Equals($IDENTIFIER.text, "B", StringComparison.OrdinalIgnoreCase)
                 || string.Equals($IDENTIFIER.text, "BF", StringComparison.OrdinalIgnoreCase)}?
   ;

// A coordinate-system statement, not a call whose argument is the subtraction of two tuples (#990).
scaleStmt
   : (receiver=implicitCallStmt_InStmt DOT WS?)? SCALE
     (WS? LPAREN WS? valueStmt WS? COMMA WS? valueStmt WS? RPAREN WS? MINUS WS?
      LPAREN WS? valueStmt WS? COMMA WS? valueStmt WS? RPAREN
      | {$receiver.ctx != null || (TokenStream.LA(1) != COLON && (TokenStream.LA(1) != WS || TokenStream.LA(2) != COLON))}?)
   ;

savepictureStmt
   : SAVEPICTURE WS valueStmt WS? COMMA WS? valueStmt
   ;

saveSettingStmt
   : SAVESETTING WS valueStmt WS? COMMA WS? valueStmt WS? COMMA WS? valueStmt WS? COMMA WS? valueStmt
   ;

seekStmt
   : SEEK WS fileNumber WS? COMMA WS? valueStmt
   ;

// `Select _` / `Case` is legal VB6, and the WS between the two keywords was mandatory, so it was not.
// The other multi-word keywords are single lexer tokens and were fixed there with KWSEP; these three
// (`Select Case`, `For Each`, `Resume Next`) are assembled by the PARSER instead, and a continuation is
// invisible to it — the lexer has already hidden it. So the WS has to become optional.
//
// Optional is not a widening here. Two adjacent word-tokens cannot occur in the stream without something
// between them: `SelectCase` lexes as one IDENTIFIER, never as SELECT then CASE. So the only way the
// parser ever sees them adjacent is that a hidden-channel token — a continuation — sat between them,
// which is exactly the case being admitted.
//
// That argument does NOT reach the keyword-then-literal pairs (`Lib "x"`, `Alias "x"`, `Option Base 1`),
// because a keyword and a string CAN abut with nothing between them. Those were measured instead, and
// the answer was better than the argument: vb6.exe compiles `Lib"kernel32"` with no separator at all, so
// WS? there is not a widening either — it is what VB6 does. See corpus/…/keyword-splitting.json.
//
// `VERSION WS DOUBLELITERAL` is deliberately NOT relaxed. It is a .frm header line the IDE writes, never
// something a user continues, so there is no case to measure and no reason to loosen it.
selectCaseStmt
   : SELECT WS? CASE WS valueStmt blockSep sC_Case* WS? END_SELECT
   ;

// A head on the line of the next Case, or of End Select, belongs to the Case before it. None may stand before the first
// Case: vb6.exe refuses one, "Statements and labels invalid between Select Case and first Case" (measured, #2529).
sC_Case
   : CASE WS sC_Cond WS? (headSep lineHead | (COLON? NEWLINE* | blockSep) (block (headSep lineHead | blockSep))?)
   ;

// ELSE first, so that it is not interpreted as a variable call
sC_Cond
   : ELSE # caseCondElse
   | sC_CondExpr (WS? COMMA WS? sC_CondExpr)* #caseCondExpr
   ;

sC_CondExpr
   : IS WS? comparisonOperator WS? valueStmt # caseCondExprIs
   | valueStmt # caseCondExprValue
   | valueStmt WS TO WS valueStmt # caseCondExprTo
   ;

sendkeysStmt
   : SENDKEYS WS valueStmt (WS? COMMA WS? valueStmt)?
   ;

setattrStmt
   : SETATTR WS valueStmt WS? COMMA WS? valueStmt
   ;

setStmt
   : SET WS implicitCallStmt_InStmt WS? EQ WS? valueStmt
   ;

stopStmt
   : STOP
   ;

subStmt
   : (visibility WS)? (STATIC WS)? SUB WS ambiguousIdentifier (WS? argList)? blockSep (block blockSep)? END_SUB
   ;

timeStmt
   : TIME DOLLAR? WS? EQ WS? valueStmt
   ;

// At least ONE member — see enumerationStmt. VB6: "User-defined type without members not allowed".
typeStmt
   : (visibility WS)? TYPE WS ambiguousIdentifier blockSep (typeStmt_Element)+ END_TYPE
   ;

typeStmt_Element
   : (ambiguousIdentifier (WS? LPAREN (WS? subscripts)? WS? RPAREN)? (WS asTypeClause)?
     | graphicsKeywordName WS asTypeClause) blockSep
   ;

graphicsKeywordName
   : SCALE | CIRCLE | PSET
   ;

// The object ends before any operator, and the type at its name, so what follows is the expression around them:
// `TypeOf c Is TextBox Or b` is (TypeOf c Is TextBox) Or b (measured, #8831). p is ANTLR's own precedence of the reference, above every operator's.
typeOfStmt
   : TYPEOF WS valueStmt<p=100> WS? IS WS type
   ;

unloadStmt
   : UNLOAD WS valueStmt
   ;

unlockStmt
   : UNLOCK WS number=fileNumber (WS? COMMA WS? (start=valueStmt (WS TO WS end=valueStmt)? | TO WS end=valueStmt))?
   ;

// operator precedence is represented by rule order
valueStmt
   : literal                                                         # vsLiteral
   | LPAREN WS? valueStmt (WS? COMMA WS? valueStmt)* WS? RPAREN      # vsStruct
   | NEW WS valueStmt                                                # vsNew
   | typeOfStmt                                                      # vsTypeOf
   | ADDRESSOF WS valueStmt                                          # vsAddressOf
   | valueStmt WS? POW WS? valueStmt                                 # vsPow
   | MINUS WS? valueStmt                                             # vsNegation
   | PLUS WS? valueStmt                                              # vsPlus
   // Operators VB6 holds at one level share one alternative, so they are taken left to right, as VB6 takes them:
   // `*` and `/`, then `\`, then Mod, then `+` and `-`, then every comparison, Like and Is included (measured, #1074).
   // Each had an alternative of its own, which ranked each above the next, and `10 - 2 + 3` was 10 - (2 + 3). This is
   // the grouping the LSP server's grammar already has.
   | valueStmt WS? (MULT | DIV) WS? valueStmt                        # vsMult
   | valueStmt WS? IDIV WS? valueStmt                                # vsDiv
   | valueStmt WS? MOD WS? valueStmt                                 # vsMod
   | valueStmt WS? (PLUS | MINUS) WS? valueStmt                      # vsAdd
   | valueStmt WS? AMPERSAND WS? valueStmt                           # vsAmp
   | valueStmt WS? (EQ | NEQ | LT | GT | LEQ | GEQ | LIKE | IS) WS? valueStmt # vsCompare
   // A prefix operator only when its operand ends the alternative, so ANTLR gives it a level: `Not False And False` is
   // (Not False) And False (measured, #1074). Its operand in a sub-rule, as it was, read the whole of `False And False`.
   | NOT WS? valueStmt                                               # vsNot
   | valueStmt WS? AND WS? valueStmt                                 # vsAnd
   | valueStmt WS? OR WS? valueStmt                                  # vsOr
   | valueStmt WS? XOR WS? valueStmt                                 # vsXor
   | valueStmt WS? EQV WS? valueStmt                                 # vsEqv
   | valueStmt WS? IMP WS? valueStmt                                 # vsImp
   // Lowest prefix precedence: the value after := includes every operator (#4851, measured).
   | implicitCallStmt_InStmt WS? ASSIGN WS? valueStmt                # vsAssign
   // A file number, which takes every operator with it: `#i + 1`. VB6 has it in a file statement, in Input's second argument and
   // first in a Debug.Print list, and it's refused as a value anywhere else when it's evaluated (#8787).
   | HASH WS? valueStmt                                              # vsFileNumber
   | implicitCallStmt_InStmt                                         # vsICS
   | midStmt                                                         # vsMid
   ;

variableStmt
   : (DIM | STATIC | visibility) WS variableListStmt
   ;

variableListStmt
   : variableSubStmt (WS? COMMA WS? variableSubStmt)*
   ;

variableSubStmt
   : (WITHEVENTS WS)? ambiguousIdentifier typeHint? (WS? LPAREN WS? (subscripts WS?)? RPAREN WS?)? (WS asTypeClause)?
   ;

whileWendStmt
   : WHILE WS valueStmt (headSep lineHead | blockSep (block (headSep lineHead | blockSep))?) WEND
   ;

widthStmt
   : WIDTH WS fileNumber WS? COMMA WS? valueStmt
   ;

withStmt
   : WITH WS (NEW WS)? implicitCallStmt_InStmt (headSep lineHead | blockSep (block (headSep lineHead | blockSep))?) END_WITH
   ;

writeStmt
   : WRITE WS fileNumber WS? COMMA (WS? outputList)?
   ;

// complex call statements ----------------------------------

explicitCallStmt
   : eCS_ProcedureCall
   | eCS_MemberProcedureCall
   ;

eCS_ProcedureCall
   : CALL WS ambiguousIdentifier typeHint? (WS? LPAREN WS? (argsCall WS?)? RPAREN)?
   ;

eCS_MemberProcedureCall
   : CALL WS implicitCallStmt_InStmt? DOT WS? ambiguousIdentifier typeHint? (WS? LPAREN WS? (argsCall WS?)? RPAREN)?
   ;

implicitCallStmt_InBlock
   : iCS_B_ProcedureCall
   | iCS_B_MemberProcedureCall
   ;

// parantheses are forbidden in case of args
// variables cannot be called in blocks
// certainIdentifier instead of ambiguousIdentifier for preventing ambiguity with statement keywords
iCS_B_ProcedureCall
   : {OrdinaryLineCallAhead()}? certainIdentifier typeHint? (WS argsCall)?
   // Measured keyword calls (#6602). Bare Beep belongs to beepStmt.
   | keyword=(ACCESS | TEXT) (WS argsCall)?
   | keyword=BEEP WS argsCall
   // VB6 doesn't reserve these names: they're procedures of its libraries, and the program's own of the name comes first (#8845). A line
   // that fits the statement's own rule belongs to it, since blockStmt asks for that before a call. A bare Reset or Randomize does as well.
   | keyword=(APPACTIVATE | CHDIR | CHDRIVE | DELETESETTING | FILECOPY | KILL | LOAD | MKDIR | RANDOMIZE | RESET | RMDIR | SAVEPICTURE
       | SAVESETTING | SENDKEYS | SETATTR | UNLOAD) (WS argsCall)?
   // Suffixed keyword calls reach the #7209 refusal in the walker instead of #6602's declaration check.
   | suffixedKeyword=(ACCESS | BEEP | DATE | ERROR | INPUT | LEN | MID | SEEK | SPC | STRING | TAB | TEXT | TIME)
     typeHint (WS argsCall)?
   ;

// Without WS, only a parenthesised argument is admitted; keep the parentheses as an expression (#1064).
iCS_B_MemberProcedureCall
    : ({WithRelativeCallReceiverAhead($ctx)}? iCS_S_MemberCall | {!ReceiverlessCallAhead($ctx)}? implicitCallStmt_InStmt)? DOT continuedMemberWhitespace?
        (PRINT (WS? outputList)?
        | {TokenStream.LA(1) != PRINT && OrdinaryLineCallAhead()}? ambiguousIdentifier typeHint?
          ((WS | {TokenStream.LA(1) == LPAREN}?) argsCall)? dictionaryCallStmt?)
    ;

// Prefer bare names in SLL, without splitting calls or member chains (#3248).
implicitCallStmt_InStmt
   : {MemberPrintReceiverAhead($ctx) || MemberCallWithIndexedArgumentAhead($ctx) || StatementReceiverAhead($ctx, false)
      || RedimNameAhead($ctx) || OutputBareNameAhead(true)}? iCS_S_VariableOrProcedureCall
   | {StandaloneCallAhead($ctx) || StatementReceiverAhead($ctx, true)}? iCS_S_ProcedureOrArrayCall
   | {!IndexedWithBangOutputMemberAhead($ctx)}? iCS_S_DictionaryCall
   | {!PlainBangAhead()}? iCS_S_MembersCall
   | iCS_S_VariableOrProcedureCall
   | iCS_S_ProcedureOrArrayCall
   ;

iCS_S_VariableOrProcedureCall
   : {OutputBareNameAhead()}? ambiguousIdentifier
        // A bang before a key stays dictionary access, rather than a Single suffix and another item.
        ({TokenStream.LA(1) != EXCLAMATIONMARK || !DictionaryCallAhead(1)}? typeHint)?
        (dictionaryCallStmt dictionaryCallTail?)?
   ;

iCS_S_ProcedureOrArrayCall
   : (ambiguousIdentifier | baseType | iCS_S_NestedProcedureCall) typeHint? WS? (LPAREN WS? (argsCall WS?)? RPAREN)+
     (dictionaryCallStmt dictionaryCallTail?)?
   ;

iCS_S_NestedProcedureCall
	: ambiguousIdentifier typeHint? WS? LPAREN WS? (argsCall WS?)? RPAREN
	;


iCS_S_MembersCall
   : (iCS_S_VariableOrProcedureCall | iCS_S_ProcedureOrArrayCall)?
        ({!AtAdjacentPrintOutputDot($ctx) && !AtIndexedWithCallCalleeDot($ctx) && !AtStatementCalleeDot($ctx)}? iCS_S_MemberCall)+ dictionaryCallStmt?
   | {WithBangMemberAhead($ctx)}? iCS_S_DictionaryCall {TokenStream.LA(1) == DOT}? iCS_S_MemberCall +
   ;

iCS_S_MemberCall
   : WS? DOT continuedMemberWhitespace? ({!IndexedMemberAhead($ctx)}? iCS_S_VariableOrProcedureCall | iCS_S_ProcedureOrArrayCall
     | {GraphicsKeywordMemberAhead($ctx)}? graphicsKeywordName)
   ;

iCS_S_DictionaryCall
   : dictionaryCallStmt dictionaryCallTail?
   ;

// atomic call statements ----------------------------------

argsCall
   : (argCall? WS? (COMMA | SEMICOLON) WS?)* argCall (WS? (COMMA | SEMICOLON) WS? argCall?)*
   ;

argCall
   : ((BYVAL | BYREF | PARAMARRAY) WS)? valueStmt
   ;

dictionaryCallStmt
   : {DictionaryCallAhead(1)}? WS? (EXCLAMATIONMARK continuedMemberWhitespace? ambiguousIdentifier
     | BRACKETED_BANG_KEY {OutsideDesignerProperty($ctx)}?) typeHint?
     // #6965 indexes a single bang lookup. A #5875 chain keeps its own final argument list.
     ({IndexedBangAllowed($ctx)}? WS? LPAREN WS? argsCall WS? RPAREN)?
   ;

continuedMemberWhitespace
   : {MemberContinuationBefore(1)}? WS
   ;

// One bang after another, and an index on what the last gives (measured, #5875, #8735).
dictionaryCallTail
   : {SecondBangAllowed($ctx)}? dictionaryCallStmt+ (WS? LPAREN WS? argsCall WS? RPAREN)?
   ;

// atomic rules for statements
argList
   : LPAREN (WS? arg (WS? COMMA WS? arg)*)? WS? RPAREN
   ;

arg
   : (OPTIONAL WS)? ((BYVAL | BYREF) WS)? (PARAMARRAY WS)? ambiguousIdentifier typeHint? (WS? LPAREN WS? RPAREN)? (WS asTypeClause)? (WS? argDefaultValue)?
   ;

argDefaultValue
   : EQ WS? valueStmt
   ;

subscripts
   : subscript (WS? COMMA WS? subscript)*
   ;

subscript
   : (valueStmt WS TO WS)? valueStmt
   ;

// atomic rules ----------------------------------

ambiguousIdentifier
   : (IDENTIFIER | ambiguousKeyword) +
   | L_SQUARE_BRACKET (IDENTIFIER | ambiguousKeyword | ELSE | ELSEIF) + R_SQUARE_BRACKET
   | L_SQUARE_BRACKET
     // #5831: an Enum member may have such a name, and a read may name it bare (B1, B2) or qualified (B3), as
     // docs/vb6-fidelity-oracle/a-bracketed-name-that-starts-with-an-underscore.md measured. A bare read reaches
     // ICS_S_VariableOrProcedureCallContext through VsICSContext. Its D rows, every other declaration, stay refused.
     // The token before the bracket must be a member separator, not a type or designer qualifier.
     {TokenStream.LT(1).Text.Equals("_NewEnum", StringComparison.OrdinalIgnoreCase)
      || $ctx.Parent is EnumerationStmt_ConstantContext
      || $ctx.Parent is ICS_S_VariableOrProcedureCallContext { Parent: ImplicitCallStmt_InStmtContext { Parent: VsICSContext } }
      || (TokenStream.LT(-2)?.Type is DOT or EXCLAMATIONMARK
          && $ctx.Parent is not (ComplexTypeContext or Cp_PropertyNameContext))}? DESIGNER_KEY R_SQUARE_BRACKET
   | L_SQUARE_BRACKET {BracketedEnumTextAhead($ctx) || BracketedBangKeyAhead($ctx)}? ~(R_SQUARE_BRACKET | NEWLINE)* R_SQUARE_BRACKET
   ;

asTypeClause
   : AS WS (NEW WS)? type (WS fieldLength)?
   ;

baseType
   : BOOLEAN
   | BYTE
   | COLLECTION
   | CURRENCY
   | DATE
   | DOUBLE
   | INTEGER
   | LONG
   | OBJECT
   | SINGLE
   | STRING
   | VARIANT
   ;

certainIdentifier
   : IDENTIFIER (ambiguousKeyword | IDENTIFIER)*
   | ambiguousKeyword (ambiguousKeyword | IDENTIFIER) +
   | LINE
   | PTRSAFE
   // APPEND is a mode of Open and starts no statement. VB6 builds Append s (#5834).
   // See docs/vb6-fidelity-oracle/five-constructs-vb6-builds-that-hexides-grammars-refused.md.
   | APPEND
   ;

comparisonOperator
   : LT
   | LEQ
   | GT
   | GEQ
   | EQ
   | NEQ
   | IS
   | LIKE
   ;

complexType
   : ambiguousIdentifier (DOT ambiguousIdentifier)*
   ;

fieldLength
   : MULT WS? (INTEGERLITERAL | ambiguousIdentifier)
   ;

letterrange
   : certainIdentifier (WS? MINUS WS? certainIdentifier)?
   ;

// `Name:` at the head of a line. The whitespace before the colon is a RUN, not nothing: `Later : stmt`
// and `Skip<tab>: stmt` are both legal VB6, and demanding the colon be adjacent to the name meant those
// lines parsed as a bare call followed by a separator — the label silently gone, and the failure surfacing
// somewhere else entirely as "Label not defined". Trailing colons are absorbed for the same reason
// (`Skip:: stmt` is legal).
//
// This rule is reachable two ways, deliberately. As a `lineHead` it takes a label that SHARES its line
// with a statement; as a `blockStmt` it takes one that stands alone on its line, including as the last
// thing in a procedure before `End Sub`. The two never compete: a label sharing its line cannot be a
// blockStmt because there is no separator after it, and a label alone on its line cannot be a lineHead
// because no statement follows it.
//
// `block` starts with a lineHead, and a block can start after a colon: `Case 1: Foo: Bar`. So where a label may stand is asked here,
// once, for every way to it. Without it each of those calls was read as a label and never made (#7969).
lineLabel
   : {AtLineHead() && !AtDoEvents()}? labelName WS? COLON (WS? COLON)*
   ;

// WHICH NAMES MAY BE A LABEL. This list is measured, one probe per word, and it is not derivable from
// anything — which is why it is a list and not a rule.
//
// `Reset:` is a label; `Randomize:` is the Randomize statement. `Beep:` is a label; `Stop:` is a syntax
// error. Both pairs are keywords whose statement form is complete with the keyword alone, so no structural
// property separates them. VB6's reserved-word list is simply not what anyone remembers it to be, and this
// is the second time in this corpus that guessing it cost a defect.
//
// It has to be narrow, because a label rule taking any `ambiguousIdentifier` is a WRONG-VALUE defect and
// not merely an over-acceptance. `ELSE` was an ambiguousKeyword (#7969), so such a rule ate the `Else:` of a block
// If as a label and swallows the entire else-branch into the Then-block — measured: `Else : B : C` ran
// NOTHING when the condition was false and ran the else-branch unconditionally when it was true, with no
// error either way. The same mechanism silently deleted `Stop:`, `Close:`, `Return:` and every other
// keyword that alone forms a statement.
//
// The rule behind the list, asked of all the words (#9121): any name is a label unless it's a reserved word. In brackets every
// name is one, `[DoEvents]:` too, and `GoTo Foo` finds `[Foo]:`.
labelName
   : IDENTIFIER
   | L_SQUARE_BRACKET (IDENTIFIER | ambiguousKeyword | ELSE | ELSEIF) + R_SQUARE_BRACKET
   | ACCESS
   | ALIAS
   | APPACTIVATE
   | APPEND
   | BEEP
   | BEGIN
   | BINARY
   | CHDIR
   | CHDRIVE
   | CLASS
   | COLLECTION
   | DELETESETTING
   | ERROR
   | FILECOPY
   | KILL
   | LIB
   | LINE
   | LOAD
   | MID
   | MKDIR
   | NAME
   | OBJECT
   | OUTPUT
   | RANDOM
   | READ
   | RESET
   | RMDIR
   | SAVEPICTURE
   | SAVESETTING
   | SENDKEYS
   | SETATTR
   | STEP
   | TEXT
   | TIME
   | UNLOAD
   | VERSION
   | WIDTH
   ;

// A NUMERIC line label — `10 Debug.Print 1`. Distinct from lineLabel because it takes no colon and is a
// prefix on the same line rather than a statement of its own. VB6 Language Reference: line numbers are
// 0-2147483647. Ported from the LSP server's grammar, which already had it; the interpreter's lacking it
// made every module using numeric labels fail to PARSE, taking the whole file down rather than one
// statement.
lineNumber
   : INTEGERLITERAL
   ;

// File metadata keeps signed numeric values without giving expression literals a leading sign.
signedLiteral
   : literal
   | (PLUS | MINUS) (INTEGERLITERAL | DOUBLELITERAL | OCTALLITERAL)
   ;

literal
   : HEXLITERAL
   | DATELITERAL
   | DOUBLELITERAL
   | INTEGERLITERAL
   | OCTALLITERAL
   | STRINGLITERAL
   | TRUE
   | FALSE
   | NOTHING
   | NULL
   | EMPTY_
   ;

publicPrivateVisibility
	: PRIVATE
	| PUBLIC
	;

publicPrivateGlobalVisibility
	: PRIVATE
	| PUBLIC
	| GLOBAL
	;

type
   : (baseType | complexType) (WS? LPAREN WS? RPAREN)?
   ;

typeHint
   : LONGLONGCHAR
   | AMPERSAND
   | AT
   | DOLLAR
   | {BangTypeHintAhead()}? EXCLAMATIONMARK
   | HASH
   | PERCENT
   ;

visibility
   : PRIVATE
   | PUBLIC
   | FRIEND
   | GLOBAL
   ;

// ambiguous keywords
// Else and ElseIf aren't here, for VB6 takes neither as a value, an argument or a declared name (measured, #7969). The lexer makes a name
// of one where VB6 does. While Else was here it was whatever could stand last in the statement before it on a single-line If: an argument
// in `If x Then Bar Else: Foo`, a value after `Print #1, "x";`, and Next's counter. What followed the colon then ran in the Then part.
ambiguousKeyword
   : ACCESS
   | ADDRESSOF
   | ALIAS
   | AND
   | ATTRIBUTE
   | APPACTIVATE
   | APPEND
   | AS
   | BEEP
   | BEGIN
   | BINARY
   | BOOLEAN
   | BYVAL
   | BYREF
   | BYTE
   | CALL
   | CASE
   | CLASS
   | CLOSE
   | CHDIR
   | CHDRIVE
   | COLLECTION
   | CONST
   | DATE
   | DECLARE
   | PTRSAFE
   | DEFBOOL
   | DEFBYTE
   | DEFCUR
   | DEFDBL
   | DEFDATE
   | DEFDEC
   | DEFINT
   | DEFLNGLNG
   | DEFLNGPTR
   | DEFLNG
   | DEFOBJ
   | DEFSNG
   | DEFSTR
   | DEFVAR
   | DELETESETTING
   | DIM
   | DO
   | DOUBLE
   | EACH
   | END
   | ENUM
   | EMPTY_
   | EQV
   | ERASE
   | NAME
   | ERROR
   | EVENT
   | FALSE
   | FILECOPY
   | FRIEND
   | FOR
   | FUNCTION
   | GET
   | GLOBAL
   | GOSUB
   | GOTO
   | IF
   | IMP
   | IMPLEMENTS
   | IN
   | INPUT
   | IS
   | INTEGER
   | KILL
   | LINE
   | LOAD
   | LOCK
   | LONG
   | LOOP
   | LEN
   | LET
   | LIB
   | LIKE
   | LSET
   | ME
   | MID
   | MKDIR
   | MOD
   | NAME
   | NEXT
   | NEW
   | NOT
   | NOTHING
   | NULL
   | OBJECT
   | ON
   | OPEN
   | OPTIONAL
   | OR
   | OUTPUT
   | PARAMARRAY
   | PRESERVE
   | PRINT
   | PRIVATE
   | PUBLIC
   | PUT
   | RANDOM
   | RANDOMIZE
   | RAISEEVENT
   | READ
   | REDIM
   | REM
   | RESET
   | RESUME
   | RETURN
   | RMDIR
   | RSET
   | SAVEPICTURE
   | SAVESETTING
   | SEEK
   | SELECT
   | SENDKEYS
   | SET
   | SETATTR
   | SHARED
   | SINGLE
   | SPC
   | STATIC
   | STEP
   | STOP
   | STRING
   | SUB
   | TAB
   | TEXT
   | THEN
   | TIME
   | TO
   | TRUE
   | TYPE
   | TYPEOF
   | UNLOAD
   | UNLOCK
   | UNTIL
   | VARIANT
   | VERSION
   | WEND
   | WHILE
   | WIDTH
   | WITH
   | WITHEVENTS
   | WRITE
   | XOR
   ;

forCounterIndex
   : WS? LPAREN WS? argsCall WS? RPAREN
   ;

// lexer rules --------------------------------------------------------------------------------

// A comment, in both of VB6's spellings.
//
// **This rule's POSITION is load-bearing.** It sits ahead of every keyword because ANTLR breaks an
// equal-length match by declaration order, and a bare `Rem` on its own line is matched at exactly three
// characters by three rules: COMMENT, the REM keyword, and IDENTIFIER. Whichever is declared first wins,
// and it has to be this one. Moving it back down among the other whitespace rules silently un-fixes the
// bare-Rem case — the corpus catches it, but the grammar should say so out loud.
//
// The `Rem` form takes NO separator. It used to require one (`REM ' '`, later `REM KWSEP`), on the
// documentation's wording "Rem followed by a space", and vb6.exe disagrees with the documentation:
// `Rem`, `Rem:`, `Rem=1`, `Rem'x` and `Rem"x"` are all comments. Rem is reserved, and it begins a comment
// the moment it stands as a whole word.
//
// Hence REMTAIL, which is the entire subtlety. What follows `Rem` must be something that cannot continue
// an identifier, or `RemX = 5` would lex as a comment and the assignment would VANISH — a wrong value,
// not a late error, which is the one outcome this project never accepts. With the guard, `RemX` matches
// COMMENT at three characters and IDENTIFIER at four, and the longer match wins.
//
// A trailing `_` genuinely extends a Rem comment onto the next line; that is measured, not assumed. It is
// how `Rem a remark _` followed by `End Sub` produces "Expected End Sub" from the real compiler.
//
// The rule no longer begins `WS?`, and it cannot. With a leading `WS?` the comment may start one
// character EARLY, at the space in `Dim RemX`, and match " Rem" — four characters, which beats the WS
// token's one and re-creates the exact vanishing-assignment this rule exists to prevent. The REMTAIL
// guard cannot save it, because the guard only decides how far the match runs, not where it starts.
// Nothing is lost: NEWLINE already ends in `WS?`, so a comment's indentation has been eaten
// before this rule is ever reached, and a space before a trailing comment is a WS token that blockSep
// and the `WS?` in every statement rule already tolerate.
COMMENT
   : ( '\'' (LINE_CONTINUATION | ~ ('\n' | '\r'))*
     | COLON? REM (REMTAIL (LINE_CONTINUATION | ~ ('\n' | '\r'))*)?
     ) -> channel(HIDDEN)
   ;

// The first character of a Rem comment's text: anything that cannot continue an identifier. Kept in step
// with LETTERORDIGIT by hand — ANTLR cannot negate a fragment reference, so the set has to be repeated.
fragment REMTAIL
   : LINE_CONTINUATION
   | ~ [a-zA-Z0-9_ƒˆŠŒŽšœžŸªµºÀ-ÖØ-öø-ÿẽĩũẼĨŨ\r\n]
   ;

// keywords

ACCESS
   : A C C E S S
   ;


ADDRESSOF
   : A D D R E S S O F
   ;


ALIAS
   : A L I A S
   ;


AND
   : A N D
   ;


ATTRIBUTE
   : A T T R I B U T E
   ;


APPACTIVATE
   : A P P A C T I V A T E
   ;


APPEND
   : A P P E N D
   ;


AS
   : A S
   ;


BEEP
   : B E E P
   ;


BEGIN
   : B E G I N
   ;


BEGINPROPERTY
   : B E G I N P R O P E R T Y
   ;


BINARY
   : B I N A R Y
   ;


BOOLEAN
   : B O O L E A N
   ;


BYVAL
   : B Y V A L
   ;


BYREF
   : B Y R E F
   ;


BYTE
   : B Y T E
   ;


CALL
   : C A L L
   ;


CASE
   : C A S E
   ;


CHDIR
   : C H D I R
   ;


CHDRIVE
   : C H D R I V E
   ;


CLASS
   : C L A S S
   ;


CLOSE
   : C L O S E
   ;


COLLECTION
   : C O L L E C T I O N
   ;


CONST
   : C O N S T
   ;


CURRENCY
   : C U R R E N C Y
   ;

DATE
   : D A T E
   ;


DECLARE
   : D E C L A R E
   ;

PTRSAFE
   : P T R S A F E
   ;


DEFBOOL
   : D E F B O O L
   ;


DEFBYTE
   : D E F B Y T E
   ;


DEFDATE
   : D E F D A T E
   ;


DEFDBL
   : D E F D B L
   ;


DEFDEC
   : D E F D E C
   ;


DEFCUR
   : D E F C U R
   ;


DEFINT
   : D E F I N T
   ;


DEFLNGLNG : D E F L N G L N G;
DEFLNGPTR : D E F L N G P T R;

DEFLNG
   : D E F L N G
   ;


DEFOBJ
   : D E F O B J
   ;


DEFSNG
   : D E F S N G
   ;


DEFSTR
   : D E F S T R
   ;


DEFVAR
   : D E F V A R
   ;


DELETESETTING
   : D E L E T E S E T T I N G
   ;


DIM
   : D I M
   ;


DO
   : D O
   ;


DOUBLE
   : D O U B L E
   ;


EACH
   : E A C H
   ;


ELSE
   : E L S E
   ;


ELSEIF
   : E L S E I F
   ;


END_ENUM
   : E N D KWSEP E N U M
   ;


END_FUNCTION
   : E N D KWSEP F U N C T I O N
   ;


END_IF
   : E N D KWSEP I F
   ;


END_PROPERTY
   : E N D KWSEP P R O P E R T Y
   ;


END_SELECT
   : E N D KWSEP S E L E C T
   ;


END_SUB
   : E N D KWSEP S U B
   ;


END_TYPE
   : E N D KWSEP T Y P E
   ;


END_WITH
   : E N D KWSEP W I T H
   ;


END
   : E N D
   ;


ENDPROPERTY
   : E N D P R O P E R T Y
   ;


EMPTY_
   : E M P T Y
   ;


ENUM
   : E N U M
   ;


EQV
   : E Q V
   ;


ERASE
   : E R A S E
   ;


ERROR
   : E R R O R
   ;


EVENT
   : E V E N T
   ;

CONTINUE_DO
    : C O N T I N U E ' ' D O
    ;

EXIT_DO
   : E X I T KWSEP D O
   ;


EXIT_FOR
   : E X I T KWSEP F O R
   ;


EXIT_FUNCTION
   : E X I T KWSEP F U N C T I O N
   ;


EXIT_PROPERTY
   : E X I T KWSEP P R O P E R T Y
   ;


EXIT_SUB
   : E X I T KWSEP S U B
   ;


FALSE
   : F A L S E
   ;


FILECOPY
   : F I L E C O P Y
   ;


FRIEND
   : F R I E N D
   ;


FOR
   : F O R
   ;


FUNCTION
   : F U N C T I O N
   ;


GET
   : G E T
   ;


GLOBAL
   : G L O B A L
   ;


GOSUB
   : G O S U B
   ;


GOTO
   : G O T O
   ;


IF
   : I F
   ;


IMP
   : I M P
   ;


IMPLEMENTS
   : I M P L E M E N T S
   ;


IN
   : I N
   ;


INPUT
   : I N P U T
   ;


IS
   : I S
   ;


INTEGER
   : I N T E G E R
   ;


KILL
   : K I L L
   ;


LOAD
   : L O A D
   ;


LOCK
   : L O C K
   ;


LONG
   : L O N G
   ;


LOOP
   : L O O P
   ;


LEN
   : L E N
   ;


LET
   : L E T
   ;


LIB
   : L I B
   ;


LIKE
   : L I K E
   ;


LINE_INPUT
   : L I N E KWSEP I N P U T
   ;


LOCK_READ
   : L O C K KWSEP R E A D
   ;


LOCK_WRITE
   : L O C K KWSEP W R I T E
   ;


LOCK_READ_WRITE
   : L O C K KWSEP R E A D KWSEP W R I T E
   ;


LSET
   : L S E T
   ;


MACRO_IF
   : HASH I F
   ;


MACRO_ELSEIF
   : HASH E L S E I F
   ;


MACRO_ELSE
   : HASH E L S E
   ;


MACRO_END_IF
   : HASH E N D KWSEP I F
   ;


ME
   : M E
   ;


MID
   : M I D
   ;


MKDIR
   : M K D I R
   ;


MOD
   : M O D
   ;


NAME
   : N A M E
   ;


NEXT
   : N E X T
   ;


NEW
   : N E W
   ;


NOT
   : N O T
   ;


NOTHING
   : N O T H I N G
   ;


NULL
   : N U L L
   ;

OBJECT
   : O B J E C T
   ;

ON
   : O N
   ;


ON_ERROR
   : O N KWSEP E R R O R
   ;


ON_LOCAL_ERROR
   : O N KWSEP L O C A L KWSEP E R R O R
   ;


OPEN
   : O P E N
   ;


OPTIONAL
   : O P T I O N A L
   ;


OPTION_BASE
   : O P T I O N KWSEP B A S E
   ;


OPTION_EXPLICIT
   : O P T I O N KWSEP E X P L I C I T
   ;


OPTION_COMPARE
   : O P T I O N KWSEP C O M P A R E
   ;


OPTION_PRIVATE_MODULE
   : O P T I O N KWSEP P R I V A T E KWSEP M O D U L E
   ;


OR
   : O R
   ;


OUTPUT
   : O U T P U T
   ;


PARAMARRAY
   : P A R A M A R R A Y
   ;


PRESERVE
   : P R E S E R V E
   ;


PRINT
   : P R I N T
   ;


PRIVATE
   : P R I V A T E
   ;


PROPERTY_GET
   : P R O P E R T Y KWSEP G E T
   ;


PROPERTY_LET
   : P R O P E R T Y KWSEP L E T
   ;


PROPERTY_SET
   : P R O P E R T Y KWSEP S E T
   ;


PUBLIC
   : P U B L I C
   ;


PUT
   : P U T
   ;


RANDOM
   : R A N D O M
   ;


RANDOMIZE
   : R A N D O M I Z E
   ;


RAISEEVENT
   : R A I S E E V E N T
   ;


READ
   : R E A D
   ;


READ_WRITE
   : R E A D KWSEP W R I T E
   ;


REDIM
   : R E D I M
   ;


REM
   : R E M
   ;


RESET
   : R E S E T
   ;


RESUME
   : R E S U M E
   ;


RETURN
   : R E T U R N
   ;


RMDIR
   : R M D I R
   ;


RSET
   : R S E T
   ;


CIRCLE
   : C I R C L E
   ;

PSET
   : P S E T
   ;

LINE
   : L I N E
   ;

SCALE
   : S C A L E
   ;

SAVEPICTURE
   : S A V E P I C T U R E
   ;


SAVESETTING
   : S A V E S E T T I N G
   ;


SEEK
   : S E E K
   ;


SELECT
   : S E L E C T
   ;


SENDKEYS
   : S E N D K E Y S
   ;


SET
   : S E T
   ;


SETATTR
   : S E T A T T R
   ;


SHARED
   : S H A R E D
   ;


SINGLE
   : S I N G L E
   ;


SPC
   : S P C
   ;


STATIC
   : S T A T I C
   ;


STEP
   : S T E P
   ;


STOP
   : S T O P
   ;


STRING
   : S T R I N G
   ;


SUB
   : S U B
   ;


TAB
   : T A B
   ;


TEXT
   : T E X T
   ;


THEN
   : T H E N
   ;


TIME
   : T I M E
   ;


TO
   : T O
   ;


TRUE
   : T R U E
   ;


TYPE
   : T Y P E
   ;


TYPEOF
   : T Y P E O F
   ;


UNLOAD
   : U N L O A D
   ;


UNLOCK
   : U N L O C K
   ;


UNTIL
   : U N T I L
   ;


VARIANT
   : V A R I A N T
   ;


VERSION
   : V E R S I O N
   ;


WEND
   : W E N D
   ;


WHILE
   : W H I L E
   ;


WIDTH
   : W I D T H
   ;


WITH
   : W I T H
   ;


WITHEVENTS
   : W I T H E V E N T S
   ;


WRITE
   : W R I T E
   ;


XOR
   : X O R
   ;

// symbols

AMPERSAND
   : '&'
   ;


ASSIGN
   : ':='
   ;


AT
   : '@'
   ;


COLON
   : ':'
   ;


COMMA
   : ','
   ;


DIV
   : '/'
   ;

IDIV
   : '\\'
   ;


DOLLAR
   : '$'
   ;


DOT
   : '.'
   ;


EQ
   : '='
   ;


// #7225: keep comment and string introducers and the four otherwise unlexed characters inside a bang key.
// Keys that need no such token keep their existing tokenization.
// #7252: the first closing bracket ends the key, including between quotes (oracle PR #7682).
BRACKETED_BANG_KEY
   : '![' (~[[\]\r\n \t'"?`|~] ~[[\]\r\n'"?`|~]*)? ['"?`|~] ~[[\]\r\n]* ']'
   ;


EXCLAMATIONMARK
   : '!'
   ;


GEQ
   : '>='
   ;


GT
   : '>'
   ;


HASH
   : '#'
   ;


LEQ
   : '<='
   ;

LBRACE
	: '{'
	;


LPAREN
   : '('
   ;


LT
   : '<'
   ;


MINUS
   : '-'
   ;


MINUS_EQ
   : '-='
   ;


MULT
   : '*'
   ;


NEQ
   : '<>'
   ;


PERCENT
   : '%'
   ;


PLUS
   : '+'
   ;


PLUS_EQ
   : '+='
   ;


LONGLONGCHAR
   : '^' {IsVba64 && WordEndsBeforeToken()}?
   ;


POW
   : '^'
   ;


RBRACE
	: '}'
	;


RPAREN
   : ')'
   ;


SEMICOLON
   : ';'
   ;


L_SQUARE_BRACKET
   : '['
   ;


R_SQUARE_BRACKET
   : ']'
   ;

// literals

STRINGLITERAL
   : '"' (~ ["\r\n] | '""')* '"'
   ;


// Saved UserControl text may have no closing quote; the bag omits that entry (#4741).
// Keep it as data in the designer header, while code still gets the existing lexical error.
// The token takes its line end, and the next line's indentation as NEWLINE does, so the predicate is reached only
// where a line ends inside an open string. Placed
// straight after the loop, it was reached after every character of every string literal, and ANTLR caches no DFA
// edge computed through a predicate: string-heavy source lexed about 78 times slower (#2676's class, #4741 review).
DESIGNER_UNTERMINATED_STRING
   : '"' (~ ["\r\n] | '""')* ('\r'? '\n' | '\r') [ \t]* {InDesignerHeader()}?
   ;


// A date-shaped token, not arbitrary text between hashes (#1146). The latter swallowed whole file
// statements, e.g. `Line Input #1, s: Print #2, s`, and even `Close #1, #2`.
// A separator needs a component after it: `#1, #` and `#1, 2, #` are not dates. Keep the real
// ambiguity: vb6.exe reads `#1, 2#` as a date even after Print, not as a file number and a Double.
// This only delimits the token; it does not validate calendar dates. Mirrored in the LSP lexer.
DATELITERAL
   : HASH [ \t]* DATECOMPONENT (DATESEPARATOR DATECOMPONENT)+ ([ \t]* DATEMERIDIEM)? [ \t]* HASH
   | HASH [ \t]* [0-9]+ [ \t]* DATEMERIDIEM [ \t]* HASH
   ;

fragment DATECOMPONENT
   : [0-9]+
   | DATENAME DOT?
   ;

fragment DATENAME
   // VB6 accepts prefixes of at least three letters, e.g. Janu and Februar, as well as Weds.
   : J A N (U (A (R Y?)?)?)? | F E B (R (U (A (R Y?)?)?)?)?
   | M A R (C H?)? | A P R (I L?)? | M A Y | J U N E? | J U L Y? | A U G (U (S T?)?)?
   | S E P (T (E (M (B (E R?)?)?)?)?)? | O C T (O (B (E R?)?)?)?
   | N O V (E (M (B (E R?)?)?)?)? | D E C (E (M (B (E R?)?)?)?)?
   | S U N (D (A Y?)?)? | M O N (D (A Y?)?)? | T U E (S (D (A Y?)?)?)?
   | W E D (S | N (E (S (D (A Y?)?)?)?)?)? | T H U (R (S (D (A Y?)?)?)?)?
   | F R I (D (A Y?)?)? | S A T (U (R (D (A Y?)?)?)?)?
   ;

fragment DATESEPARATOR : [ \t/.,:\-]+;
fragment DATEMERIDIEM : (A | P) M?;


HEXLITERAL
   : '&H' [0-9A-F] + (AMPERSAND | PERCENT | LONGLONGSUFFIX)?
   ;


// D is an exponent marker as E is, in either case: vb6.exe compiles 2.5D2 and 1d3, each a Double unless a suffix types
// it (measured, #1611). A .frx offset such as `:0D2C` is unaffected: FRX_OFFSET takes its colon too, so it is the
// longer match there. A literal may end in its point, `5.` or `5.E1`, as vb6.exe compiles it (measured, #1615); `5..5`
// is then two literals side by side, which the parser refuses, as vb6.exe does.
// Leading signs are operators (#1073); exponent signs remain part of the literal.
INTEGERLITERAL
   : ('0' .. '9') + (('e' | 'E' | 'd' | 'D') (PLUS | MINUS)? INTEGERLITERAL)* (HASH | AMPERSAND | EXCLAMATIONMARK | AT | PERCENT | LONGLONGSUFFIX)?
   ;


DOUBLELITERAL
   : (('0' .. '9') + DOT ('0' .. '9')* | DOT ('0' .. '9') +) (('e' | 'E' | 'd' | 'D') (PLUS | MINUS)? ('0' .. '9') +)* (HASH | AMPERSAND | EXCLAMATIONMARK | AT | PERCENT)?
   ;


// The # of `#f`. The name is read with it, so that #ifile isn't #If and a name, and handed back, so that whatever can follow a name
// follows this one too: `#a.b(1).c`, `#f% + 1` (#8787). Its predecessor kept the name, and nothing could.
FILENUMBER
   : HASH LETTER LETTERORDIGIT* { HandBackAllButTheHash(); } -> type(HASH)
   ;

OCTALLITERAL
   : '&O' [0-7] + (AMPERSAND | PERCENT)?
   ;

// misc
// A companion-binary offset in a DESIGNER file: `Picture = "Form1.frx":0000`.
//
// It used to be `COLON [0-9A-F]+`, which is live in ordinary code too — and A-F are hex digits, so
// `Debug.Print "A":Debug.Print "B"` lexed `:D` as an offset and swallowed the statement separator. The
// same for `:b`, `:a`, `:F` and `Skip:Debug`. That single token was responsible for most of what the
// conformance corpus reported as label and separator failures.
//
// A DESIGNER property-bag key — `_ExtentX`, `_ExtentY`, `_Version`. VB6 writes these into the Begin block
// of every ActiveX control, and they are deliberately NOT VB6 identifiers: a name may not begin with an
// underscore, which is exactly what makes them safe as property-bag keys that cannot collide with user
// code. One lexer serves both halves of a .frm, so they need a token of their own.
//
// Outside designer property lines, the parser takes this token only in bracketed member names
// or as `[_NewEnum]`. A lone `_` does not match this token, because the key needs a name after it.
DESIGNER_KEY
   : '_' LETTERORDIGIT +
   ;

BRACKETED_UNDERSCORE
   : '_' {InputStream.LA(-2) == '[' && InputStream.LA(1) == ']'}?
   ;


// Narrowed to a leading DIGIT and at least four hex digits in total. VB6's zero-padding guarantees the
// length. `:Debug`, `:b` and `:1a` no longer match; `:0000` and `:1A2B` still do.
// Letter-led offsets begin at 0xA000 (#6382). In a designer property, cp_SingleProperty accepts the
// colon and the following token as saved text for the form reader.
FRX_OFFSET
	: COLON [0-9] [0-9A-F] [0-9A-F] [0-9A-F]+
	;

GUID
	: LBRACE [0-9A-F]+ MINUS [0-9A-F]+ MINUS [0-9A-F]+ MINUS [0-9A-F]+ MINUS [0-9A-F]+ RBRACE
	;

// identifier

// NOTE — a known divergence lives here, deliberately unfixed. A VB6 identifier may CONTAIN an underscore
// but may not BEGIN with one: `_ab`, a lone `_`, and even the bracketed `[_a]` are all rejected by
// vb6.exe. LETTER includes the underscore because it is a legal continuation character, which quietly
// made it a legal first character too, and a lone `_` matching IDENTIFIER is what lets `x = 1 +_` parse
// here — the malformed continuation becomes an addition against a variable named `_`.
//
// Excluding it was tried and REVERTED, because it is not a self-contained fix. `_` on its own line, as
// ` _` between two statements, is legal VB6, and NEWLINE (ending in `WS?`) has already eaten the
// space by the time LINE_CONTINUATION (`[ \t]+ '_' …`) would need it — so with `_` no longer an
// identifier those lines stop parsing. The trade was one false acceptance bought for two false
// rejections, which is the wrong direction. Fixing it properly means settling how NEWLINE and
// LINE_CONTINUATION share the whitespace between them, and that belongs to the continuation-vs-identifier
// group, not here.
IDENTIFIER
   : LETTER LETTERORDIGIT*
   ;

// whitespace, line breaks, comments, ...

// A continuation between word fragments must separate names rather than concatenate them (#224).
// The old word-boundary checks sat at the RIGHT edge. ANTLR evaluates a predicate at a lexer rule's left edge at the start of
// every token, and caches no DFA edge it computed through one, so the first check, once written there, made the
// whole lexer about 350 times slower (#2676).
// #6603: a continuation can supply required whitespace after punctuation too, as in `) _` / `As Long`.
// Fold consecutive continuations and the next line's indentation into a single WS token.
CONTINUATION_WHITESPACE
   : LINE_CONTINUATION+ [ \t]* {EmitContinuationWhitespace();}
   ;

// A whitespace RUN before the underscore, and any whitespace after it. This used to demand exactly one
// space and nothing trailing, which rejected shapes that are everywhere in real VB6 — a tab before the
// underscore, and the multi-space alignment people use to line their continuations up. A rejected
// continuation is not a lost statement, it is a lost MODULE, which made this among the most damaging gaps
// the conformance corpus found. At least one space is still required: an underscore with none before it
// is a syntax error in VB6 too. Measured against vb6.exe; see corpus/continuation-and-separator.
fragment LINE_CONTINUATION
   : [ \t]+ '_' [ \t]* ('\r'? '\n' | '\r')
   ;

// The separator INSIDE a multi-word keyword: End Sub, Exit For, On Error, Option Explicit.
//
// It used to be a single literal space, which refused two things VB6 accepts: extra spaces or a tab
// between the words, and a LINE CONTINUATION between them. `End _` / `Sub` is legal VB6 and was a
// parse failure here, which costs the whole module rather than one statement.
//
// The two words have to be part of one token. Referencing LINE_CONTINUATION here keeps its text
// inside the keyword, just as when the continuation was on the hidden channel.
fragment KWSEP
   : ( [ \t] | LINE_CONTINUATION ) +
   ;


// A newline only. The colon alternative moved to the parser rule `blockSep` — see the note there for
// why it could not stay: `COLON ' '` required a space after the colon, and widening it to a bare colon
// would consume the token `lineLabel` needs to be a label at all.
// A newline — and any CONTINUATION-ONLY lines that follow it.
//
// The trailing `WS?` eats the next line's indentation, which is what stopped LINE_CONTINUATION
// (`[ \t]+ '_' …`) from ever seeing the space it needs at the start of a line. That mattered because
// ` _` alone on an indented line is legal VB6 while `_` in column one is not — two files differing by two
// space characters, measured — and once the indentation is gone the lexer cannot tell them apart.
//
// Rather than give the whitespace back, which reaches every rule that assumed a newline swallows
// indentation, the newline now absorbs the whole continuation-only line itself. That is exactly what such
// a line MEANS: a continuation joins its line to the next, and joining an empty line to the next yields
// the next line, so `\n _\n` is one line boundary and nothing else. The leading `WS` in that group is
// mandatory, which is what keeps a column-one `_` unmatched and therefore refused, as VB6 refuses it.
// The inner terminator is a line break OR end-of-file, so that a dangling ` _` as the very last line of a
// file is still absorbed — measured legal, and it is what a text editor leaves behind. It must not be
// merely OPTIONAL: with nothing required after the underscore, ` _ _` and ` _ x` are absorbed as far as
// the underscore and the rest is read as an ordinary statement. Both are syntax errors in VB6 — nothing
// may follow a continuation on its line — so the alternative has to name EOF rather than shrug.
//
// A line ends at CRLF, a lone LF or a lone CR, here and in LINE_CONTINUATION, as VB6's do: a lone CR ends a statement,
// a continuation and a comment alike (measured, #1426). A form's code reaches the interpreter as it was read.
NEWLINE
   : WS? ('\r'? '\n' | '\r') (WS '_' [ \t]* ('\r'? '\n' | '\r' | EOF))* WS?
   ;


WS
   : [ \t] +
   ;

// letters

// What may START an identifier. NOT the underscore: a VB6 name may CONTAIN one but may never begin with
// one, and `_` alone is not a name at all. It used to be here, and the cost was not cosmetic — a lone `_`
// matching IDENTIFIER is what let `x = 1 +_` parse, the malformed continuation completing as arithmetic
// against a variable named `_` instead of failing. Twelve corpus cases turned on this one character.
//
// Removing it only works alongside NEWLINE giving up its trailing whitespace; see the note there. On its
// own it converts two legal cases into false rejections, which is why an earlier attempt was reverted.
fragment LETTER
   : [a-zA-ZƒˆŠŒŽšœžŸªµºÀ-ÖØ-öø-ÿẽĩũẼĨŨ]
   ;


fragment LETTERORDIGIT
   : [a-zA-Z0-9_ƒˆŠŒŽšœžŸªµºÀ-ÖØ-öø-ÿẽĩũẼĨŨ]
   ;

// case insensitive chars

fragment A
   : ('a' | 'A')
   ;


fragment B
   : ('b' | 'B')
   ;


fragment C
   : ('c' | 'C')
   ;


fragment D
   : ('d' | 'D')
   ;


fragment E
   : ('e' | 'E')
   ;


fragment F
   : ('f' | 'F')
   ;


fragment G
   : ('g' | 'G')
   ;


fragment H
   : ('h' | 'H')
   ;


fragment I
   : ('i' | 'I')
   ;


fragment J
   : ('j' | 'J')
   ;


fragment K
   : ('k' | 'K')
   ;


fragment L
   : ('l' | 'L')
   ;


fragment M
   : ('m' | 'M')
   ;


fragment N
   : ('n' | 'N')
   ;


fragment O
   : ('o' | 'O')
   ;


fragment P
   : ('p' | 'P')
   ;


fragment Q
   : ('q' | 'Q')
   ;


fragment R
   : ('r' | 'R')
   ;


fragment S
   : ('s' | 'S')
   ;


fragment T
   : ('t' | 'T')
   ;


fragment U
   : ('u' | 'U')
   ;


fragment V
   : ('v' | 'V')
   ;


fragment W
   : ('w' | 'W')
   ;


fragment X
   : ('x' | 'X')
   ;


fragment Y
   : ('y' | 'Y')
   ;


fragment Z
   : ('z' | 'Z')
   ;

fragment LONGLONGSUFFIX
   : '^' {IsVba64}?
   ;
