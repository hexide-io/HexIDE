using System.Text;

namespace HexIDE.Runtime.Tests;

internal static class NestedPictureBoxForm
{
    // #5937's safety bound counts the form as 1; PictureN is at depth N.
    internal static string Source(int depth)
    {
        var source = new StringBuilder("VERSION 5.00\r\nBegin VB.Form Form1\r\nClientHeight = 3000\r\nClientWidth = 3000\r\n");
        for (var level = 2; level <= depth; level++)
            source.Append($"Begin VB.PictureBox Picture{level}\r\nHeight = 1500\r\nWidth = 1500\r\n");
        for (var level = 1; level <= depth; level++)
            source.Append("End\r\n");
        return source.Append("Attribute VB_Name = \"Form1\"\r\n").ToString();
    }
}
