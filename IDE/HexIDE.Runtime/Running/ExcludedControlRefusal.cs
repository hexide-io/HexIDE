using System;

namespace HexIDE.Runtime.Running;

// A refusal whose every line is a control HexIDE leaves out by design. Kept distinct so the IDE frames it as something
// HexIDE doesn't run, not as something it doesn't implement yet (#7025). A refusal that also names a control HexIDE will
// model stays a plain NotImplementedException, since part of it is still "yet". No control is left out by design now:
// Internet Explorer's WebBrowser was the only one until #6995 planned to host it. Whether to keep this is #7446.
internal sealed class ExcludedControlRefusal(string message) : NotImplementedException(message);
