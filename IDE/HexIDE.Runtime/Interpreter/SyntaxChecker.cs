using System.IO;
using Antlr4.Runtime;
using Antlr4.Runtime.Atn;
using Antlr4.Runtime.Misc;

namespace HexIDE.Runtime.Interpreter;

public partial class SyntaxChecker : IAntlrErrorListener<IToken>, IAntlrErrorListener<int>
{
    public void SyntaxError(TextWriter output, IRecognizer recognizer, IToken offendingSymbol, int line, int charPositionInLine,
        string msg, RecognitionException e)
    {
        var diagnostic = ParseFailureMessage.Classify(recognizer, line);
        throw new VBCompileErrorException(diagnostic.Message)
        {
            Line = diagnostic.Line,
            ParserDetail = $"Parser: {SyntaxErrorText.Of(msg)} in line {line}:{charPositionInLine}\nOffending symbol: {offendingSymbol.Text}"
        };
    }

    public void SyntaxError(TextWriter output, IRecognizer recognizer, int offendingSymbol, int line, int charPositionInLine,
        string msg, RecognitionException e)
    {
        var diagnostic = ParseFailureMessage.Classify(recognizer, line);
        throw new VBCompileErrorException(diagnostic.Message)
        {
            Line = diagnostic.Line,
            ParserDetail = $"Parser: {SyntaxErrorText.Of(msg)} in line {line}:{charPositionInLine}"
        };
    }

    public void Run(string code) => ParseStack.Run(() =>
    {
        var inputStream = new AntlrInputStream(new StringReader(code));
        var lexer = new VB6Lexer(inputStream);
        lexer.RemoveErrorListeners();
        lexer.AddErrorListener(this);
        var parser = new VB6Parser(NextCounterList.Tokens(lexer));
        parser.RemoveErrorListeners();
        parser.AddParseListener(new ParseDepthGuard());   // reject pathological nesting as a compile error, not a crash

        ParseDepthGuard.CheckNesting(parser);
        parser.PredictArgumentListsInLl();
        parser.Interpreter.PredictionMode = PredictionMode.SLL;
        parser.ErrorHandler = new BailErrorStrategy();
        try
        {
            parser.startRule();
        }
        catch (ParseCanceledException)
        {
            parser.Reset();
            parser.RemoveParseListeners();
            parser.AddParseListener(new ParseDepthGuard());
            parser.AddErrorListener(this);
            parser.Interpreter.PredictionMode = PredictionMode.LL;
            parser.ErrorHandler = new DefaultErrorStrategy();
            parser.startRule();
        }
        return true;
    });
}
