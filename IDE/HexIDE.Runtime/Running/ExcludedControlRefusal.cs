using System;

namespace HexIDE.Runtime.Running;

// A refusal whose every line is a control HexIDE leaves out by design, such as Internet Explorer's WebBrowser (#1081). Kept
// distinct so the IDE frames it as something HexIDE doesn't run, not as something it doesn't implement yet (#7025). A refusal
// that also names a control HexIDE will model stays a plain NotImplementedException, since part of it is still "yet".
internal sealed class ExcludedControlRefusal(string message) : NotImplementedException(message);
