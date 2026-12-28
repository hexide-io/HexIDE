// $antlr-format alignTrailingComments true, columnLimit 150, maxEmptyLinesToKeep 1, reflowComments false, useTab false
// $antlr-format allowShortRulesOnASingleLine true, allowShortBlocksOnASingleLine true, minEmptyLines 0, alignSemicolons ownLine
// $antlr-format alignColons trailing, singleLineOverrulesHangingColon true, alignLexerCommands true, alignLabels true, alignTrailers true

lexer grammar VisualBasic6Lexer;

options {
    caseInsensitive = true;
}

@members {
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
        if (Interpreter is not PhysicalLineSimulator)
            Interpreter = new PhysicalLineSimulator(this);
        var token = base.NextToken();
        if (token.Type != WS) NoteEndOfName(token);
        previousTokenType = token.Type;
        return token;
    }

    private void HandBackAllButTheHash()
    {
        InputStream.Seek(TokenStartCharIndex + 1);
        Column = TokenStartColumn + 1;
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
            Skip();
        else
            Type = WS;
    }

    // ANTLR counts only LF itself. Count a lone CR too, including in skipped continuations/comments.
    private sealed class PhysicalLineSimulator(VisualBasic6Lexer lexer)
        : LexerATNSimulator(lexer, _ATN, VisualBasic6Lexer.decisionToDFA, VisualBasic6Lexer.sharedContextCache)
    {
        public override void Consume(ICharStream input)
        {
            var loneCr = input.LA(1) == '\r' && input.LA(2) != '\n';
            base.Consume(input);
            if (loneCr)
            {
                Line++;
                Column = 0;
            }
        }
    }
}

// A comment, in both of VB6's spellings. Mirrored from the interpreter's grammar; the fuller note is
// there. Two things about it are load-bearing and easy to undo by tidying:
//
//   * Its POSITION, ahead of every keyword. ANTLR breaks an equal-length match by declaration order, and
//     a bare `Rem` is matched at exactly three characters by COMMENT, by REM and by IDENTIFIER. This one
//     has to be declared first or a bare `Rem` line stops being a comment.
//   * The absence of a leading `WS?`. With it, the rule can start one character EARLY — at the space in
//     `Dim RemX` — and match " Rem", which beats the WS token and makes the assignment vanish.
//
// The `Rem` form takes no separator: `Rem`, `Rem:`, `Rem=1`, `Rem'x` and `Rem"x"` are all comments,
// measured against vb6.exe. REMTAIL is what stops it eating `RemX`.
COMMENT:
    (
        '\'' ( LINE_CONTINUATION | ~ ('\n' | '\r'))*
        | COLON? REM (REMTAIL ( LINE_CONTINUATION | ~ ('\n' | '\r'))*)?
    ) -> skip
;

// The first character of a Rem comment's text: anything that cannot continue an identifier. Kept in step
// with LETTERORDIGIT by hand — ANTLR cannot negate a fragment reference.
fragment REMTAIL options { caseInsensitive = false; }:
    LINE_CONTINUATION | ~ [a-zA-Z0-9_ƒˆŠŒŽšœžŸªµºÀ-ÖØ-öø-ÿẽĩũẼĨŨ\r\n]
;

// keywords

ACCESS: 'ACCESS';

ADDRESSOF: 'ADDRESSOF';

ALIAS: 'ALIAS';

AND: 'AND';

ATTRIBUTE: 'ATTRIBUTE';

APPACTIVATE: 'APPACTIVATE';

APPEND: 'APPEND';

AS: 'AS';

BEEP: 'BEEP';

BEGIN: 'BEGIN';

BEGINPROPERTY: 'BEGINPROPERTY';

BINARY: 'BINARY';

BOOLEAN: 'BOOLEAN';

BYVAL: 'BYVAL';

BYREF: 'BYREF';

BYTE: 'BYTE';

CALL: 'CALL';

CASE: 'CASE';

CHDIR: 'CHDIR';

CHDRIVE: 'CHDRIVE';

CLASS: 'CLASS';

CLOSE: 'CLOSE';

COLLECTION: 'COLLECTION';

CONST: 'CONST';

DATE: 'DATE';

DECLARE: 'DECLARE';

PTRSAFE: 'PTRSAFE';

DEFBOOL: 'DEFBOOL';

DEFBYTE: 'DEFBYTE';

DEFDATE: 'DEFDATE';

DEFDBL: 'DEFDBL';

DEFDEC: 'DEFDEC';

DEFCUR: 'DEFCUR';

DEFINT: 'DEFINT';

DEFLNG: 'DEFLNG';

DEFLNGLNG: 'DEFLNGLNG';

DEFLNGPTR: 'DEFLNGPTR';

DEFOBJ: 'DEFOBJ';

DEFSNG: 'DEFSNG';

DEFSTR: 'DEFSTR';

DEFVAR: 'DEFVAR';

DELETESETTING: 'DELETESETTING';

DIM: 'DIM';

DO: 'DO';

DOUBLE: 'DOUBLE';

EACH: 'EACH';

ELSE: 'ELSE';

ELSEIF: 'ELSEIF';

END_ENUM: 'END' KWSEP 'ENUM';

END_FUNCTION: 'END' KWSEP 'FUNCTION';

END_IF: 'END' KWSEP 'IF';

END_PROPERTY: 'END' KWSEP 'PROPERTY';

END_SELECT: 'END' KWSEP 'SELECT';

END_SUB: 'END' KWSEP 'SUB';

END_TYPE: 'END' KWSEP 'TYPE';

END_WITH: 'END' KWSEP 'WITH';

END: 'END';

ENDPROPERTY: 'ENDPROPERTY';

ENUM: 'ENUM';

EMPTY_: 'EMPTY';

EQV: 'EQV';

ERASE: 'ERASE';

ERROR: 'ERROR';

EVENT: 'EVENT';

EXIT_DO: 'EXIT' KWSEP 'DO';

EXIT_FOR: 'EXIT' KWSEP 'FOR';

EXIT_FUNCTION: 'EXIT' KWSEP 'FUNCTION';

EXIT_PROPERTY: 'EXIT' KWSEP 'PROPERTY';

EXIT_SUB: 'EXIT' KWSEP 'SUB';

FALSE: 'FALSE';

FILECOPY: 'FILECOPY';

FRIEND: 'FRIEND';

FOR: 'FOR';

FUNCTION: 'FUNCTION';

GET: 'GET';

GLOBAL: 'GLOBAL';

GOSUB: 'GOSUB';

GOTO: 'GOTO';

IF: 'IF';

IMP: 'IMP';

IMPLEMENTS: 'IMPLEMENTS';

IN: 'IN';

INPUT: 'INPUT';

IS: 'IS';

INTEGER: 'INTEGER';

KILL: 'KILL';

LOAD: 'LOAD';

LOCK: 'LOCK';

LONG: 'LONG';

LOOP: 'LOOP';

LEN: 'LEN';

LET: 'LET';

LIB: 'LIB';

LIKE: 'LIKE';

LINE_INPUT: 'LINE' KWSEP 'INPUT';

LOCK_READ: 'LOCK' KWSEP 'READ';

LOCK_WRITE: 'LOCK' KWSEP 'WRITE';

LOCK_READ_WRITE: 'LOCK' KWSEP 'READ' KWSEP 'WRITE';

LSET: 'LSET';

MACRO_IF: HASH 'IF';

MACRO_ELSEIF: HASH 'ELSEIF';

MACRO_ELSE: HASH 'ELSE';

MACRO_END_IF: HASH 'END' KWSEP 'IF';

ME: 'ME';

MID: 'MID';

MKDIR: 'MKDIR';

MOD: 'MOD';

NAME: 'NAME';

NEXT: 'NEXT';

NEW: 'NEW';

NOT: 'NOT';

NOTHING: 'NOTHING';

NULL_: 'NULL';

OBJECT: 'OBJECT';

ON: 'ON';

ON_ERROR: 'ON' KWSEP 'ERROR';

ON_LOCAL_ERROR: 'ON' KWSEP 'LOCAL' KWSEP 'ERROR';

OPEN: 'OPEN';

OPTIONAL: 'OPTIONAL';

OPTION_BASE: 'OPTION' KWSEP 'BASE';

OPTION_EXPLICIT: 'OPTION' KWSEP 'EXPLICIT';

OPTION_COMPARE: 'OPTION' KWSEP 'COMPARE';

OPTION_PRIVATE_MODULE: 'OPTION' KWSEP 'PRIVATE' KWSEP 'MODULE';

OR: 'OR';

OUTPUT: 'OUTPUT';

PARAMARRAY: 'PARAMARRAY';

PRESERVE: 'PRESERVE';

PRINT: 'PRINT';

PRIVATE: 'PRIVATE';

PROPERTY_GET: 'PROPERTY' KWSEP 'GET';

PROPERTY_LET: 'PROPERTY' KWSEP 'LET';

PROPERTY_SET: 'PROPERTY' KWSEP 'SET';

PUBLIC: 'PUBLIC';

PUT: 'PUT';

RANDOM: 'RANDOM';

RANDOMIZE: 'RANDOMIZE';

RAISEEVENT: 'RAISEEVENT';

READ: 'READ';

READ_WRITE: 'READ' KWSEP 'WRITE';

REDIM: 'REDIM';

REM: 'REM';

RESET: 'RESET';

RESUME: 'RESUME';

RETURN: 'RETURN';

RMDIR: 'RMDIR';

RSET: 'RSET';

CIRCLE: 'CIRCLE';
PSET: 'PSET';
LINE: 'LINE';

SCALE: 'SCALE';

SAVEPICTURE: 'SAVEPICTURE';

SAVESETTING: 'SAVESETTING';

SEEK: 'SEEK';

SELECT: 'SELECT';

SENDKEYS: 'SENDKEYS';

SET: 'SET';

SETATTR: 'SETATTR';

SHARED: 'SHARED';

SINGLE: 'SINGLE';

SPC: 'SPC';

STATIC: 'STATIC';

STEP: 'STEP';

STOP: 'STOP';

STRING: 'STRING';

SUB: 'SUB';

TAB: 'TAB';

TEXT: 'TEXT';

THEN: 'THEN';

TIME: 'TIME';

TO: 'TO';

TRUE: 'TRUE';

TYPE: 'TYPE';

TYPEOF: 'TYPEOF';

UNLOAD: 'UNLOAD';

UNLOCK: 'UNLOCK';

UNTIL: 'UNTIL';

VARIANT: 'VARIANT';

VERSION: 'VERSION';

WEND: 'WEND';

WHILE: 'WHILE';

WIDTH: 'WIDTH';

WITH: 'WITH';

WITHEVENTS: 'WITHEVENTS';

WRITE: 'WRITE';

XOR: 'XOR';

// symbols

AMPERSAND: '&';

ASSIGN: ':=';

AT: '@';

COLON: ':';

COMMA: ',';

IDIV : '\\';
DIV  : '/';

DOLLAR: '$';

DOT: '.';

EQ: '=';

// #7225: keep comment and string introducers and the four otherwise unlexed characters inside a bang key.
// Keys that need no such token keep their existing tokenization.
// #7252: the first closing bracket ends the key, including between quotes (oracle PR #7682).
BRACKETED_BANG_KEY: '![' (~[[\]\r\n \t'"?`|~] ~[[\]\r\n'"?`|~]*)? ['"?`|~] ~[[\]\r\n]* ']';

EXCLAMATIONMARK: '!';

GEQ: '>=';

GT: '>';

HASH: '#';

LEQ: '<=';

LBRACE: '{';

LPAREN: '(';

LT: '<';

MINUS: '-';

MINUS_EQ: '-=';

MULT: '*';

NEQ: '<>';

PERCENT: '%';

PLUS: '+';

PLUS_EQ: '+=';

POW: '^';

RBRACE: '}';

RPAREN: ')';

SEMICOLON: ';';

L_SQUARE_BRACKET: '[';

R_SQUARE_BRACKET: ']';

// literals

STRINGLITERAL: '"' (~ ["\r\n] | '""')* '"';

// Delimit dates rather than swallowing arbitrary text between file-number hashes (#1146).
// A trailing separator is not a date component: `Close #1, #2` must keep both file numbers.
// `#1, 2#` IS a date, even after Print, as vb6.exe measured. Mirrored in the interpreter grammar.
DATELITERAL:
    HASH [ \t]* DATECOMPONENT (DATESEPARATOR DATECOMPONENT)+ ([ \t]* DATEMERIDIEM)? [ \t]* HASH
    | HASH [ \t]* [0-9]+ [ \t]* DATEMERIDIEM [ \t]* HASH
;

fragment DATECOMPONENT:
    [0-9]+
    | DATENAME DOT?
;

fragment DATENAME:
    // Prefixes of at least three letters, including Janu and Februar; Weds is accepted too.
    'JAN' ('U' ('A' ('R' 'Y'?)?)?)? | 'FEB' ('R' ('U' ('A' ('R' 'Y'?)?)?)?)?
    | 'MAR' ('C' 'H'?)? | 'APR' ('I' 'L'?)? | 'MAY' | 'JUN' 'E'? | 'JUL' 'Y'? | 'AUG' ('U' ('S' 'T'?)?)?
    | 'SEP' ('T' ('E' ('M' ('B' ('E' 'R'?)?)?)?)?)? | 'OCT' ('O' ('B' ('E' 'R'?)?)?)?
    | 'NOV' ('E' ('M' ('B' ('E' 'R'?)?)?)?)? | 'DEC' ('E' ('M' ('B' ('E' 'R'?)?)?)?)?
    | 'SUN' ('D' ('A' 'Y'?)?)? | 'MON' ('D' ('A' 'Y'?)?)? | 'TUE' ('S' ('D' ('A' 'Y'?)?)?)?
    | 'WED' ('S' | 'N' ('E' ('S' ('D' ('A' 'Y'?)?)?)?)?)? | 'THU' ('R' ('S' ('D' ('A' 'Y'?)?)?)?)?
    | 'FRI' ('D' ('A' 'Y'?)?)? | 'SAT' ('U' ('R' ('D' ('A' 'Y'?)?)?)?)?
;

fragment DATESEPARATOR: [ \t/.,:\-]+;
fragment DATEMERIDIEM: ('A' | 'P') 'M'?;

// A `^` straight after a number is the LongLong type character unless a digit follows, so `5^ + 1` and `5^-1` read as
// 64-bit VBA7 reads them (measured, #4383: 6 and 4). `2^3` stays exponentiation, as VB6 and 32-bit VBA read it: 64-bit
// VBA7 refuses it as a syntax error (#4383), but the server can't know a file's bitness, so it accepts it.
COLORLITERAL: '&H' [0-9A-F]+ ( AMPERSAND | PERCENT | POW {InputStream.LA(1) < '0' || InputStream.LA(1) > '9'}? )?;

// Clean-room: '%' (Integer) added to the numeric type-declaration suffix set (VB6 Language
// Reference, Type Declaration Characters). Not derived from any other grammar.
// Clean-room: 'D' added as an exponent marker beside 'E', as DOUBLELITERAL already had it; vb6.exe compiles 1D3 as
// 1000, a Double (measured, #1611). Not derived from any other grammar.
// Clean-room: signed whole-number exponents match the interpreter (measured, #482), oracle
// a-d-exponent-in-a-source-literal.md, "A signed exponent, and a lowercase e".
INTEGERLITERAL: [0-9]+ (('E' | 'D') (PLUS | MINUS)? INTEGERLITERAL)* ( HASH | AMPERSAND | EXCLAMATIONMARK | AT | PERCENT | POW {InputStream.LA(1) < '0' || InputStream.LA(1) > '9'}?)?;

// Clean-room: a literal may end in its point, `5.` or `5.D1`; vb6.exe compiles each as a Double (measured, #1615). Not
// derived from any other grammar.
DOUBLELITERAL:
    ([0-9]+ DOT [0-9]* | DOT [0-9]+) (('E' | 'D') (PLUS | MINUS)? [0-9]+)* (HASH | AMPERSAND | EXCLAMATIONMARK | AT)?
;

// A variable can carry its type character, as in `Open ... As #f%` (#6606).
// The # of `#f`. The name is read with it, so that #ifile isn't #If and a name, and handed back, so that whatever can follow a name
// follows this one too: `#a.b(1).c`, `#f% + 1` (#8787).
FILENUMBER: HASH LETTER LETTERORDIGIT* { HandBackAllButTheHash(); } -> type(HASH);

OCTALLITERAL: '&O' [0-7]+ ( AMPERSAND | PERCENT | POW {InputStream.LA(1) < '0' || InputStream.LA(1) > '9'}? )?;

// A DESIGNER property-bag key - `_ExtentX`, `_ExtentY`, `_Version`. VB6 writes these into the Begin block
// of every ActiveX control, and they are deliberately NOT VB6 identifiers: a name may not begin with an
// underscore, which is what makes them safe as keys user code cannot collide with. One lexer serves both
// halves of a .frm, so they need a token of their own. Outside designer property lines, the parser takes
// this token only in bracketed member names or as `[_NewEnum]`. Mirrored from the interpreter's grammar.
DESIGNER_KEY: '_' LETTERORDIGIT+;
BRACKETED_UNDERSCORE: '_' {InputStream.LA(-2) == '[' && InputStream.LA(1) == ']'}?;

// misc
// A companion-binary offset in a DESIGNER file (`"Form1.frx":0000`). Narrowed from `COLON [0-9A-F]+`,
// which was live in ordinary code and — because A-F are hex digits — lexed the `:D` of
// `Debug.Print "A":Debug.Print "B"` as an offset, swallowing the statement separator. Mirrored from the
// interpreter's grammar; see the fuller note there.
// Letter-led offsets begin at 0xA000. The parser accepts them only in designer property lines (#6382).
FRX_OFFSET: COLON [0-9] [0-9A-F] [0-9A-F] [0-9A-F]+;

GUID: LBRACE [0-9A-F]+ MINUS [0-9A-F]+ MINUS [0-9A-F]+ MINUS [0-9A-F]+ MINUS [0-9A-F]+ RBRACE;

// identifier

IDENTIFIER: LETTER LETTERORDIGIT*;

// whitespace, line breaks, comments, ...

// A lone CR ends a line, as it does in the interpreter's grammar and in VB6 (measured, #1426). The server took it
// first, for externally edited files (#1052).
fragment LINE_END: '\r' '\n'? | '\n';

// A continuation between word fragments must separate names rather than concatenate them (#224).
// The old word-boundary checks sat at the RIGHT edge; the interpreter's grammar says why (#2676).
// #6603: fold consecutive continuations and the next line's indentation into a single WS token.
CONTINUATION_WHITESPACE
   : LINE_CONTINUATION+ [ \t]* {EmitContinuationWhitespace();}
   ;

// A whitespace RUN before the underscore, and any whitespace after it — mirrored from the interpreter's
// grammar, where the conformance corpus showed the one-space form rejects a tab before the underscore and
// the multi-space alignment real VB6 is full of. Kept identical on purpose: GrammarParityTests exists
// because the two halves disagreeing about what VB6 is reaches users as an editor that accepts what the
// interpreter refuses, or the reverse.
fragment LINE_CONTINUATION: [ \t]+ '_' [ \t]* LINE_END;

// The separator INSIDE a multi-word keyword. Mirrored from the interpreter's grammar: a single literal
// space refused both an aligning run of spaces and a line continuation between the two words, and
// `End _` / `Sub` is legal VB6. The keyword token still absorbs the continuation itself, as it did
// when a continuation outside it would have been skipped.
fragment KWSEP: ([ \t] | LINE_CONTINUATION)+;

// A newline only. The colon alternative moved to the parser rule `blockSep` — see the note there. It
// could not stay here: `COLON ' '` demanded a space after the colon, and widening it to a bare colon
// consumes the token lineLabel needs to be a label at all.
// A newline, and any CONTINUATION-ONLY lines that follow it. The trailing `WS?` eats the next line's
// indentation, which is what stopped LINE_CONTINUATION from ever seeing the space it needs at the start of
// a line — and ` _` alone on an INDENTED line is legal VB6 while `_` in column one is not, two files
// differing by two space characters. Rather than give the whitespace back, which reaches every rule that
// assumed a newline swallows indentation, the newline absorbs the continuation-only line itself: joining
// an empty line to the next yields the next line, so this is one boundary and nothing else. The leading
// `WS` in the group is mandatory, which is what keeps a column-one `_` unmatched and refused. The inner
// terminator is a line break OR end-of-file so a dangling ` _` as the last line is absorbed too — it must
// not be merely optional, or ` _ _` and ` _ x` get absorbed as far as the underscore and the rest is read
// as a statement, and both are syntax errors in VB6. Mirrored from the interpreter's grammar.
NEWLINE: WS? LINE_END (WS '_' [ \t]* (LINE_END | EOF))* WS?;

WS: [ \t]+;

// letters

// What may START an identifier — NOT the underscore. A VB6 name may contain one but may never begin with
// one, and `_` alone is not a name at all. Keeping it here is what let `x = 1 +_` parse: the malformed
// continuation completed as arithmetic against a variable named `_` instead of failing. Only safe
// alongside the NEWLINE change above; see the note there. Mirrored from the interpreter's grammar.
// List both cases explicitly so ANTLR cannot fold a measured letter outside Windows-1252 (e.g. µ to Μ).
fragment LETTER options { caseInsensitive = false; }: [a-zA-ZƒˆŠŒŽšœžŸªµºÀ-ÖØ-öø-ÿẽĩũẼĨŨ];

fragment LETTERORDIGIT options { caseInsensitive = false; }: [a-zA-Z0-9_ƒˆŠŒŽšœžŸªµºÀ-ÖØ-öø-ÿẽĩũẼĨŨ];
