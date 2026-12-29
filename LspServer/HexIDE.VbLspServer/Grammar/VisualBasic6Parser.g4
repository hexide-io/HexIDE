/*
 * Copyright (C) 2017, Ulrich Wolffgang <ulrich.wolffgang@proleap.io> All rights reserved.
 *
 * This software may be modified and distributed under the terms of the MIT license. See the LICENSE
 * file for details.
 */

/*
 * Visual Basic 6.0 Grammar for ANTLR4
 *
 * This is a Visual Basic 6.0 grammar, which is part of the Visual Basic 6.0 parser at
 * https://github.com/uwol/vb6parser.
 *
 * The grammar is derived from the Visual Basic 6.0 language reference
 * http://msdn.microsoft.com/en-us/library/aa338033%28v=vs.60%29.aspx and has been tested with MSDN
 * VB6 statements as well as several Visual Basic 6.0 code repositories.
 */

// $antlr-format alignTrailingComments true, columnLimit 150, minEmptyLines 1, maxEmptyLinesToKeep 1, reflowComments false, useTab false
// $antlr-format allowShortRulesOnASingleLine false, allowShortBlocksOnASingleLine true, alignSemicolons hanging, alignColons hanging

parser grammar VisualBasic6Parser;

options {
    tokenVocab = VisualBasic6Lexer;
}

@members {
    // Cache the merges SLL's conflict check repeats. Without it nested calls cost about 15 times more for each level
    // (#6207), and predicting their argument lists in LL instead cost every call on every parse (#6960).
    internal void CacheSllConflictMerges() =>
        Interpreter = HexIDE.VbLspServer.CachedSllPrediction.For(this, Interpreter);

    // `DoEvents:` runs DoEvents, any number of times in a procedure. It's the one reserved word that the lexer gives as a name (measured, #9121).
    private bool AtDoEvents() => TokenStream.LT(1) is { Type: IDENTIFIER } name && name.Text.Equals("DoEvents", StringComparison.OrdinalIgnoreCase);

    private bool LetterLedFrxOffsetAhead()
    {
        if (TokenStream.LT(2).Text is not { Length: >= 4 } offset) return false;
        foreach (var digit in offset)
            if (!char.IsAsciiHexDigit(digit)) return false;
        return true;
    }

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
            {
                if (character == '[') return false;
                if (!char.IsLetterOrDigit(character) && character != '_')
                    needsBrackets = true;
            }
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
    : WS? NEWLINE* (moduleHeader NEWLINE+)? moduleReferences? NEWLINE* controlProperties? NEWLINE* moduleConfig? NEWLINE* moduleAttributes? NEWLINE*
        (moduleOptions | moduleBody (WS? {ModuleEndCommentAfterColon()}? COLON)?)? (WS? NEWLINE)* WS?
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
    : VERSION WS doubleLiteral (WS CLASS)?
    ;

moduleConfig
    : BEGIN NEWLINE+ moduleConfigElement+ END NEWLINE+
    ;

// The trailing WS? is not cosmetic. VB6 writes a decoded comment after the value in almost every header
// it generates -- `MultiUse = -1  'True` -- and COMMENT is on the hidden channel, so what reaches the
// parser is the whitespace in front of it. NEWLINE absorbs leading whitespace itself, but only when a
// newline actually follows it, so the spaces before a comment are tokenized as WS and the rule has to
// accept them. Without this, every .cls VB6 ever wrote fails to parse at line 3.
moduleConfigElement
    : ambiguousIdentifier WS? EQ WS? literal WS? NEWLINE
    ;

moduleAttributes
    : (attributeStmt blockSep)+
    ;

moduleOptions
    : (moduleOption blockSep)+
    ;

moduleOption
    : OPTION_BASE WS integerLiteral     # optionBaseStmt
    | OPTION_COMPARE WS (BINARY | TEXT) # optionCompareStmt
    | OPTION_EXPLICIT                   # optionExplicitStmt
    | OPTION_PRIVATE_MODULE             # optionPrivateModuleStmt
    ;

moduleBody
    : moduleBodyElement (blockSep moduleBodyElement)*
    ;

moduleBodyElement
    : moduleBlock
    | moduleOption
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
    | controlProperties
    ;

// The trailing WS? is the designer-block half of the same thing moduleConfigElement documents:
// `Enabled = 0   'False` leaves whitespace in front of a hidden comment.
cp_SingleProperty
    // A letter-led offset lexes as COLON followed by IDENTIFIER or the keyword DEFDEC (#6382).
    : WS? (
        DESIGNER_KEY (LPAREN INTEGERLITERAL RPAREN)? (DOT ambiguousIdentifier (LPAREN INTEGERLITERAL RPAREN)?)*
        | ambiguousIdentifier COLON INTEGERLITERAL
        | ambiguousIdentifier LPAREN INTEGERLITERAL RPAREN ambiguousIdentifier LPAREN INTEGERLITERAL RPAREN
        | implicitCallStmt_InStmt
        | graphicsKeywordName
    ) WS? EQ WS? '$'? cp_PropertyValue
      (FRX_OFFSET | {LetterLedFrxOffsetAhead()}? COLON (IDENTIFIER | DEFDEC))? WS? NEWLINE+
    ;

cp_PropertyName
    : (OBJECT DOT)? ambiguousIdentifier (LPAREN literal RPAREN)? (
        DOT ambiguousIdentifier (LPAREN literal RPAREN)?
    )*
    ;

cp_PropertyValue
    : DOLLAR? (
        literal
        | LBRACE ambiguousIdentifier RBRACE
        | (POW | PLUS | PERCENT)+ (ambiguousIdentifier | LBRACE ambiguousIdentifier RBRACE)
    )
    ;

cp_NestedProperty
    : WS? BEGINPROPERTY WS (ambiguousIdentifier | graphicsKeywordName) (LPAREN integerLiteral RPAREN)? (WS GUID)? NEWLINE+ (
        cp_Properties+
    )? ENDPROPERTY NEWLINE+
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
    : ATTRIBUTE WS implicitCallStmt_InStmt WS? EQ WS? literal (WS? COMMA WS? literal)*
    ;

block
    : colonSep? (emptyLineNumber blockSep)* lineHead? blockStmt
      ( colonSep blockStmt
      | lineSep (emptyLineNumber blockSep)* lineHead? blockStmt
      )*
      (lineSep trailingLineNumbers)?
    | trailingLineNumbers
    ;

// A number can be the last line of a body, or its only line (#5835). Leave the final separator for the closer.
trailingLineNumbers
    : emptyLineNumber (lineSep emptyLineNumber)*
    ;

// What may stand at the head of a LINE, before the first statement on it. Reachable only after a
// `lineSep` - a separator containing a real line break - and never after a `colonSep`, because VB6 allows
// a label only at a line head: `Skip: x = 1` is legal and `z = 1: Here: z = 2` is READ AS A CALL
// ("Sub or Function not defined"). A head reachable after a colon would invent a jump target the program
// does not have. Order is measured: `10 Skip: stmt` is legal, `Skip: 10 stmt` is a syntax error.
// Mirrored from the interpreter's grammar.
lineHead
    : lineNumber WS? COLON? WS? (lineLabel WS?)?
    | lineLabel WS?
    ;

// A separator made only of colons: still the same line.
colonSep
    : (WS? COLON WS?)+
    ;

// A separator containing at least one real line break. The only place a lineHead may follow.
lineSep
    : (WS? COLON WS?)* WS? NEWLINE WS? (WS? (NEWLINE | COLON) WS?)*
    ;

// A line number with NO statement after it on the line. `10` alone is a legal jump target, and so is
// `10 Rem a remark` once the remark is a comment - both leave a number with an empty line behind it.
// Without this the number is an "extraneous input" and the whole procedure fails to parse. It labels the
// NEXT executable statement. Mirrored from the interpreter's grammar.
emptyLineNumber
    : lineNumber WS? COLON? WS?
    ;

// A statement separator: a newline, a colon, or a run of them. Mirrored from the interpreter's
// grammar, where the conformance corpus showed the old lexer rule (a colon counted only when a
// SPACE followed it) rejected `a = 1:b = 2`, `a::b`, a trailing colon and a colon before Else — all
// ordinary VB6. It cannot live in NEWLINE: widening that to swallow a bare colon deletes the token
// lineLabel needs to be a label at all, so separating statements belongs to the parser.
blockSep
    : (WS? (NEWLINE | COLON) WS?)+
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
    | lsetStmt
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
    | rsetStmt
   | lineStmt
    | savepictureStmt
    | saveSettingStmt
    | seekStmt
    | selectCaseStmt
    | sendkeysStmt
    | setattrStmt
    | setStmt
    | stopStmt
    | timeStmt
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
    : DATE WS? EQ WS? valueStmt
    ;

// `Lib WS? "x"` / `Alias WS? "x"` - measured, not reasoned; see the note on selectCaseStmt.
declareStmt
    : (visibility WS)? DECLARE WS (PTRSAFE WS)? (FUNCTION typeHint? | SUB) WS ambiguousIdentifier typeHint? WS LIB WS? STRINGLITERAL (
        WS ALIAS WS? STRINGLITERAL
    )? (WS? argList)? (WS asTypeClause)?
    ;

deftypeStmt
    : (
        DEFBOOL
        | DEFBYTE
        | DEFINT
        | DEFLNG
        | DEFLNGLNG
        | DEFLNGPTR
        | DEFCUR
        | DEFSNG
        | DEFDBL
        | DEFDEC
        | DEFDATE
        | DEFSTR
        | DEFOBJ
        | DEFVAR
    ) WS letterrange (WS? COMMA WS? letterrange)*
    ;

deleteSettingStmt
    : DELETESETTING WS valueStmt (WS? COMMA WS? valueStmt (WS? COMMA WS? valueStmt)?)?
    ;

doLoopStmt
    : DO blockSep (block blockSep)? LOOP
    | DO WS (WHILE | UNTIL) WS valueStmt blockSep ( block blockSep)? LOOP
    | DO blockSep (block blockSep)? LOOP WS (WHILE | UNTIL) WS valueStmt
    ;

endStmt
    : END
    ;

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

filecopyStmt
    : FILECOPY WS valueStmt WS? COMMA WS? valueStmt
    ;

// `For _ Each` - WS? between the two keywords; see the note on selectCaseStmt.
forEachStmt
    : FOR WS? EACH WS (element=ambiguousIdentifier typeHint? | counterWith=withForCounter | counterMember=memberForCounter) WS IN WS collection=implicitCallStmt_InStmt
       {!System.Array.Exists(new[] { "Nothing", "True", "False", "Null", "Empty" }, keyword => string.Equals($collection.text, keyword, System.StringComparison.OrdinalIgnoreCase))}? blockSep (block blockSep)? NEXT (
        WS (ambiguousIdentifier | nextMember=memberForCounter | nextWith=withForCounter)
    )?
    ;

forNextStmt
    : FOR WS (iCS_S_VariableOrProcedureCall typeHint? (WS asTypeClause)? | counterWith=withForCounter | counterMember=memberForCounter)
        WS? EQ WS? valueStmt WS TO WS valueStmt (WS STEP WS valueStmt)? blockSep (block blockSep)?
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
    : (visibility WS)? (STATIC WS)? FUNCTION WS ambiguousIdentifier typeHint? (WS? argList)? (
        WS asTypeClause
    )? blockSep (block blockSep)? END_FUNCTION
    ;

getStmt
    : GET WS fileNumber WS? COMMA WS? valueStmt? WS? COMMA WS? valueStmt
    ;

goSubStmt
    : GOSUB WS valueStmt
    ;

goToStmt
    : GOTO WS valueStmt
    ;

// One branch of a SINGLE-LINE If: a colon-joined run of statements, all belonging to the branch.
// Mirrored from the interpreter's grammar. Measured against vb6.exe, because the naive reading is wrong
// in the dangerous direction: in `If False Then A : B` VB6 runs NEITHER statement - the whole joined
// tail is the Then branch. A colon may also sit immediately before Else, so the statement after a colon
// is optional. Newlines are deliberately not accepted; that is what separates this from the block form.
inlineIfBody
    : (WS? COLON WS?)* blockStmt (WS? COLON (WS? blockStmt)?)*
    ;

ifThenElseStmt
    // Clean-room: single-line If permits an empty Then (Then Else ...), a bare line number as an
    // implicit-GoTo target, and a single/nested body (VB6 Language Reference, If...Then...Else).
    // The else body is OPTIONAL: `If c Then x = 1 Else Rem nothing` is legal while `If c Then Rem
    // nothing` is a syntax error, and a comment is invisible to the parser either way - so the only way
    // to accept the first is to allow an empty else. A bare trailing `Else` is legal too, measured, which
    // is what makes this faithful rather than a widening. Mirrored from the interpreter's grammar.
    // `WS?` after THEN: `If True Then: Debug.Print "A"` is legal and was refused, because the mandatory
    // whitespace had nothing to match - inlineIfBody's own leading `(WS? COLON WS?)*` already admits the
    // colon. Safe by adjacency: `ThenX` lexes as one IDENTIFIER. Mirrored from the interpreter's grammar.
    : IF WS ifConditionStmt WS THEN WS?
      ((inlineIfBody | lineNumber) (WS? ELSE (WS? inlineIfBody | WS lineNumber)?)?
      | (COLON WS?)? ELSE (WS? inlineIfBody | WS lineNumber)?) # inlineIfThenElse
    | IF WS ifConditionStmt WS THEN WS? COLON WS? # inlineIfThenElse
    | ifBlockStmt ifElseIfBlockStmt* ifElseBlockStmt? END_IF             # blockIfThenElse
    ;

ifBlockStmt
    : IF WS ifConditionStmt WS THEN blockSep ifBlockBody?
    ;

// The LSP already accepts labelled End If via block/blockSep. Keep that recovery shape: unlike the
// interpreter it does not execute a bare call node, and preferring a trailing label here harms recovery
// after an incomplete member access (#223).
ifBlockBody
    : block blockSep
    ;

ifConditionStmt
    : valueStmt
    ;

ifElseIfBlockStmt
    : ELSEIF WS ifConditionStmt WS THEN (WS | NEWLINE)+ ifBlockBody?
    ;

ifElseBlockStmt
    : ELSE blockSep ifBlockBody?
    ;

implementsStmt
    : IMPLEMENTS WS ambiguousIdentifier
    ;

inputStmt
    : INPUT WS fileNumber (WS? COMMA WS? valueStmt)+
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
    : MACRO_IF WS ifConditionStmt WS THEN NEWLINE+ (moduleBody NEWLINE+)?
    ;

macroElseIfBlockStmt
    : MACRO_ELSEIF WS ifConditionStmt WS THEN NEWLINE+ (moduleBody NEWLINE+)?
    ;

macroElseBlockStmt
    : MACRO_ELSE NEWLINE+ (moduleBody NEWLINE+)?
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

// `Resume _ Next` - WS? between the two keywords; see the note on selectCaseStmt.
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
    : OPEN WS valueStmt WS FOR WS (APPEND | BINARY | INPUT | OUTPUT | RANDOM) (
        WS ACCESS WS (READ | WRITE | READ_WRITE)
    )? (WS (SHARED | LOCK_READ | LOCK_WRITE | LOCK_READ_WRITE))? WS AS WS fileNumber (
        WS LEN WS? EQ WS? valueStmt
    )?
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
    : (visibility WS)? (STATIC WS)? PROPERTY_GET WS ambiguousIdentifier typeHint? (WS? argList)? (
        WS asTypeClause
    )? blockSep (block blockSep)? END_PROPERTY
    ;

propertySetStmt
    : (visibility WS)? (STATIC WS)? PROPERTY_SET WS ambiguousIdentifier (WS? argList)? blockSep (
        block blockSep
    )? END_PROPERTY
    ;

propertyLetStmt
    : (visibility WS)? (STATIC WS)? PROPERTY_LET WS ambiguousIdentifier (WS? argList)? blockSep (
        block blockSep
    )? END_PROPERTY
    ;

putStmt
    : PUT WS fileNumber WS? COMMA WS? valueStmt? WS? COMMA WS? valueStmt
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
    : RESUME (WS (NEXT | ambiguousIdentifier | INTEGERLITERAL | COLORLITERAL | OCTALLITERAL))?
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
// invisible to it - the lexer has already skipped it. So the WS has to become optional.
//
// Optional is not a widening here. Two adjacent word-tokens cannot occur in the stream without something
// between them: `SelectCase` lexes as one IDENTIFIER, never as SELECT then CASE. So the only way the
// parser ever sees them adjacent is that a skipped token - a continuation - sat between them, which is
// exactly the case being admitted. Applied ONLY where both neighbours are word-tokens; the
// That argument does NOT reach the keyword-then-literal pairs (`Lib "x"`, `Alias "x"`), because a keyword
// and a string CAN abut with nothing between them. Those were measured instead, and the answer was better
// than the argument: vb6.exe compiles `Lib"kernel32"` with no separator at all, so WS? there is not a
// widening either - it is what VB6 does. Mirrored from the interpreter's grammar.
selectCaseStmt
    : SELECT WS? CASE WS valueStmt blockSep sC_Case* WS? END_SELECT
    ;

sC_Case
    : CASE WS sC_Cond WS? (COLON? NEWLINE* | blockSep) (block blockSep)?
    ;

// ELSE first, so that it is not interpreted as a variable call
sC_Cond
    : ELSE                                     # caseCondElse
    | sC_CondExpr (WS? COMMA WS? sC_CondExpr)* # caseCondExpr
    ;

sC_CondExpr
    : IS WS? comparisonOperator WS? valueStmt # caseCondExprIs
    | valueStmt                               # caseCondExprValue
    | valueStmt WS TO WS valueStmt            # caseCondExprTo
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
    : (visibility WS)? (STATIC WS)? SUB WS ambiguousIdentifier (WS? argList)? blockSep (
        block blockSep
    )? END_SUB
    ;

timeStmt
    : TIME WS? EQ WS? valueStmt
    ;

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
    : TYPEOF WS valueStmt<p=100> WS? IS WS type_
    ;

unloadStmt
    : UNLOAD WS valueStmt
    ;

unlockStmt
    : UNLOCK WS number=fileNumber (WS? COMMA WS? (start=valueStmt (WS TO WS end=valueStmt)? | TO WS end=valueStmt))?
    ;

// operator precedence is represented by rule order
valueStmt
    : literal                                                                  # vsLiteral
    | LPAREN WS? valueStmt (WS? COMMA WS? valueStmt)* WS? RPAREN               # vsStruct
    | NEW WS valueStmt                                                         # vsNew
    | typeOfStmt                                                               # vsTypeOf
    | ADDRESSOF WS valueStmt                                                   # vsAddressOf
    | implicitCallStmt_InStmt WS? ASSIGN WS? valueStmt                         # vsAssign
    | valueStmt WS? POW WS? valueStmt                                          # vsPow
    | (PLUS | MINUS) WS? valueStmt                                             # vsPlusMinus
    | valueStmt WS? (MULT | DIV) WS? valueStmt                                 # vsMultDiv
    | valueStmt WS? (IDIV) WS? valueStmt                                       # vsIDiv
    | valueStmt WS? MOD WS? valueStmt                                          # vsMod
    | valueStmt WS? (PLUS | MINUS) WS? valueStmt                               # vsAddSub
    | valueStmt WS? AMPERSAND WS? valueStmt                                    # vsAmp
    | valueStmt WS? (EQ | NEQ | LT | GT | LEQ | GEQ | LIKE | IS) WS? valueStmt # vsComp
    | NOT (WS valueStmt | LPAREN WS? valueStmt WS? RPAREN)                     # vsNot
    | valueStmt WS? AND WS? valueStmt                                          # vsAnd
    | valueStmt WS? OR WS? valueStmt                                           # vsOr
    | valueStmt WS? XOR WS? valueStmt                                          # vsXor
    | valueStmt WS? EQV WS? valueStmt                                          # vsEqv
    | valueStmt WS? IMP WS? valueStmt                                          # vsImp
    // A file number, which takes every operator with it: `#i + 1`. VbFileNumberSyntax says where VB6 has one (#8787).
    | HASH WS? valueStmt                                                       # vsFileNumber
    | implicitCallStmt_InStmt                                                  # vsICS
    | midStmt                                                                  # vsMid
    ;

variableStmt
    : (DIM | STATIC | visibility) WS variableListStmt
    ;

variableListStmt
    : variableSubStmt (WS? COMMA WS? variableSubStmt)*
    ;

variableSubStmt
    : (WITHEVENTS WS)? ambiguousIdentifier typeHint? (WS? LPAREN WS? (subscripts WS?)? RPAREN WS?)? (
        WS asTypeClause
    )?
    ;

whileWendStmt
    : WHILE WS valueStmt blockSep (block blockSep)? WEND
    ;

widthStmt
    : WIDTH WS fileNumber WS? COMMA WS? valueStmt
    ;

withStmt
    : WITH WS (NEW WS)? implicitCallStmt_InStmt blockSep (block blockSep)? END_WITH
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
    : CALL WS implicitCallStmt_InStmt? DOT WS? ambiguousIdentifier typeHint? (
        WS? LPAREN WS? (argsCall WS?)? RPAREN
    )?
    ;

implicitCallStmt_InBlock
    : iCS_B_ProcedureCall
    | iCS_B_MemberProcedureCall
    ;

// parantheses are forbidden in case of args variables cannot be called in blocks certainIdentifier
// instead of ambiguousIdentifier for preventing ambiguity with statement keywords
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
        | {TokenStream.LA(1) != PRINT && OrdinaryLineCallAhead()}? ambiguousIdentifier typeHint? ((WS | {TokenStream.LA(1) == LPAREN}?) argsCall)? dictionaryCallStmt?)
    ;

// Prefer bare names in SLL, without splitting calls or member chains (#3248).
implicitCallStmt_InStmt
    : {MemberPrintReceiverAhead($ctx) || MemberCallWithIndexedArgumentAhead($ctx) || StatementReceiverAhead($ctx, false)
      || RedimNameAhead($ctx) || OutputBareNameAhead(true)}? iCS_S_VariableOrProcedureCall
    | {StandaloneCallAhead($ctx) || StatementReceiverAhead($ctx, true)}? iCS_S_ProcedureOrArrayCall
    | {!IndexedWithBangOutputMemberAhead($ctx)}? iCS_S_DictionaryCall
    | iCS_S_MembersCall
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
    : (ambiguousIdentifier | baseType | iCS_S_NestedProcedureCall) typeHint? WS? (
        LPAREN WS? (argsCall WS?)? RPAREN
    )+ (dictionaryCallStmt dictionaryCallTail?)?
    ;

iCS_S_NestedProcedureCall
    : ambiguousIdentifier typeHint? WS? LPAREN WS? (argsCall WS?)? RPAREN
    ;

iCS_S_MembersCall
    : (iCS_S_VariableOrProcedureCall | iCS_S_ProcedureOrArrayCall)?
        ({!AtAdjacentPrintOutputDot($ctx) && !AtIndexedWithCallCalleeDot($ctx) && !AtStatementCalleeDot($ctx)}? iCS_S_MemberCall)+ dictionaryCallStmt?
    | {WithBangMemberAhead($ctx)}? iCS_S_DictionaryCall {TokenStream.LA(1) == DOT}? iCS_S_MemberCall+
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
    : (OPTIONAL WS)? ((BYVAL | BYREF) WS)? (PARAMARRAY WS)? ambiguousIdentifier typeHint? (
        WS? LPAREN WS? RPAREN
    )? (WS asTypeClause)? (WS? argDefaultValue)?
    ;

argDefaultValue
    : EQ WS? valueStmt
    ;

subscripts
    : subscript_ (WS? COMMA WS? subscript_)*
    ;

subscript_
    : (valueStmt WS TO WS)? valueStmt
    ;

// atomic rules ----------------------------------

ambiguousIdentifier
    : (IDENTIFIER | ambiguousKeyword)+
    | L_SQUARE_BRACKET (IDENTIFIER | ambiguousKeyword)+ R_SQUARE_BRACKET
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
    : AS WS (NEW WS)? type_ (WS fieldLength)?
    ;

baseType
    : BOOLEAN
    | BYTE
    | COLLECTION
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
    | ambiguousKeyword (ambiguousKeyword | IDENTIFIER)+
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
    : MULT WS? (integerLiteral | ambiguousIdentifier)
    ;

letterrange
    : certainIdentifier (WS? MINUS WS? certainIdentifier)?
    ;

// `Name:` at a line head. The whitespace before the colon is a RUN: `Later : stmt` and `Skip<tab>: stmt`
// are both legal VB6, and demanding adjacency meant those lines parsed as a bare call plus a separator,
// losing the label silently. Trailing colons are absorbed (`Skip:: stmt` is legal). Reachable both as a
// lineHead (sharing its line with a statement) and as a blockStmt (standing alone on its line); the two
// never compete. Mirrored from the interpreter's grammar.
lineLabel
    : {!AtDoEvents()}? labelName WS? COLON (WS? COLON)*
    ;

// WHICH NAMES MAY BE A LABEL - measured one probe per word, and not derivable from anything. `Reset:` is
// a label; `Randomize:` is the Randomize statement. `Beep:` is a label; `Stop:` is a syntax error. No
// structural property separates those pairs. It must be narrow: a label rule taking any
// ambiguousIdentifier eats the `Else:` of a block If (ELSE is an ambiguousKeyword) and swallows the whole
// else-branch into the Then-block - a wrong value, silently. In brackets every name is one, `[DoEvents]:`
// too (#9121). Mirrored from the interpreter's grammar.
labelName
    : IDENTIFIER
    | L_SQUARE_BRACKET (IDENTIFIER | ambiguousKeyword)+ R_SQUARE_BRACKET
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

literal
    : COLORLITERAL
    | DATELITERAL
    | doubleLiteral
    | integerLiteral
    | octalLiteral
    | STRINGLITERAL
    | TRUE
    | FALSE
    | NOTHING
    | NULL_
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

type_
    : (baseType | complexType) (WS? LPAREN WS? RPAREN)?
    ;

typeHint
    : AMPERSAND
    | AT
    | DOLLAR
    | {BangTypeHintAhead()}? EXCLAMATIONMARK
    | HASH
    | PERCENT
    | POW
    ;

visibility
    : PRIVATE
    | PUBLIC
    | FRIEND
    | GLOBAL
    ;

// ambiguous keywords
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
    | DEFLNG
    | DEFLNGLNG
    | DEFLNGPTR
    | DEFOBJ
    | DEFSNG
    | DEFSTR
    | DEFVAR
    | DELETESETTING
    | DIM
    | DO
    | DOUBLE
    | EACH
    | ELSE
    | ELSEIF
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
    | NULL_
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

integerLiteral
    : (PLUS | MINUS)* INTEGERLITERAL
    ;

octalLiteral
    : (PLUS | MINUS)* OCTALLITERAL
    ;

doubleLiteral
    : (PLUS | MINUS)* DOUBLELITERAL
    ;
// VB6 numeric line number: an unsigned integer at the start of a line, usable as a label /
// branch target (VB6 Language Reference: Line numbers, 0-2147483647). Clean-room: authored from
// the language reference + the local corpus; not derived from any other grammar.
lineNumber
    : INTEGERLITERAL
    ;

forCounterIndex
    : WS? LPAREN WS? argsCall WS? RPAREN
    ;
