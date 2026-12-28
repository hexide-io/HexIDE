using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// <c>Error$</c> of the error that Err holds is that error's own description (#8836). Every row was measured on vb6.exe SP6, native code and
/// p-code: docs/vb6-fidelity-oracle/strcomp-strconv-environ-switch-and-error.md.
/// </summary>
public class ErrorTextTests : BaseVBTestFixture
{
    [Theory]
    [InlineData("Err.Raise 1234, \"Me\", \"Mine\"", "Error$(1234) & \"|\" & Error(1234) & \"|\" & Error$(Err) & \"|\" & Error$(Err.Number) & \"|\" & Error$", "Mine|Mine|Mine|Mine|Mine")]
    [InlineData("Err.Raise 53, \"Me\", \"Mine\"", "Error$(53) & \"|\" & Error$(Err) & \"|\" & Error$(54)", "Mine|Mine|Bad file mode")]
    [InlineData("Err.Raise 53, \"Me\", \"Mine\"", "Error$(53.2) & \"|\" & Error$(\"53\")", "Mine|Mine")]
    [InlineData("Err.Raise 1234, \"Me\", \"Mine\"", "Error$(53) & \"|\" & Error$(1235)", "File not found|Application-defined or object-defined error")]
    [InlineData("Err.Raise 1234, \"Me\", \"Mine\"\nErr.Clear", "Error$(1234) & \"|\" & Error$(0)", "Application-defined or object-defined error|")]
    [InlineData("Err.Raise 53\nErr.Description = \"Changed\"", "Error$(53) & \"|\" & Error$", "Changed|Changed")]
    [InlineData("Err.Raise 53\nErr.Description = \"\"", "\"[\" & Error$(53) & \"|\" & Error$ & \"]\"", "[|]")]
    [InlineData("Err.Number = 53", "\"[\" & Error$(53) & \"|\" & Error$ & \"|\" & Err.Description & \"]\"", "[File not found|File not found|]")]
    [InlineData("Err.Number = 53\nErr.Description = \"Set\"", "Error$(53) & \"|\" & Error$", "Set|Set")]
    [InlineData("Err.Description = \"Only\"", "\"[\" & Error$(0) & \"|\" & Error$ & \"|\" & Err.Number & \"]\"", "[||0]")]
    [InlineData("Err.Raise vbObjectError + 5, \"Me\", \"Mine\"", "Error$(Err.Number) & \"|\" & Error$(Err)", "Mine|Mine")]
    [InlineData("i = 1 / 0", "Error$(11) & \"|\" & Error$(Err) & \"|\" & Error$", "Division by zero|Division by zero|Division by zero")]
    [InlineData("Err.Raise 53, \"Me\", \"Mine\"", "Text(53)", "Mine")]
    public async Task Errors_text_is_the_one_that_Err_holds(string error, string expression, string expected)
    {
        await Run($"""
            Private Function Text(ByVal n As Long) As String
                Text = Error$(n)
            End Function
            Sub Go()
                Dim i As Integer
                On Error Resume Next
                {error}
                Debug.Print {expression}
            End Sub
            Go
            """);

        AssertDebugLog([new Vb6Value(expected)]);
    }
}
