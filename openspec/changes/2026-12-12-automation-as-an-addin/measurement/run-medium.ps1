# Starts a command at medium integrity from an elevated (High) PowerShell: duplicates this process's token, lowers
# its integrity label to Medium (S-1-16-8192) and starts the command with CreateProcessWithTokenW. Used to check whether
# a non-elevated process of the same user can reach a pipe an elevated process created. Windows only; run elevated.
param([Parameter(Mandatory)][string]$CommandLine)
Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class MediumIntegrity
{
    [StructLayout(LayoutKind.Sequential)] struct SidAndAttributes { public IntPtr Sid; public uint Attributes; }
    [StructLayout(LayoutKind.Sequential)] struct TokenMandatoryLabel { public SidAndAttributes Label; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct StartupInfo
    {
        public int cb; public string lpReserved; public string lpDesktop; public string lpTitle;
        public int dwX, dwY, dwXSize, dwYSize, dwXCountChars, dwYCountChars, dwFillAttribute, dwFlags;
        public short wShowWindow, cbReserved2; public IntPtr lpReserved2, hStdInput, hStdOutput, hStdError;
    }
    [StructLayout(LayoutKind.Sequential)] struct ProcessInformation { public IntPtr hProcess, hThread; public int dwProcessId, dwThreadId; }
    [DllImport("advapi32", SetLastError = true)] static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);
    [DllImport("advapi32", SetLastError = true)] static extern bool DuplicateTokenEx(IntPtr token, uint access, IntPtr attributes, int level, int type, out IntPtr duplicate);
    [DllImport("advapi32", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool ConvertStringSidToSid(string sid, out IntPtr psid);
    [DllImport("advapi32", SetLastError = true)] static extern bool SetTokenInformation(IntPtr token, int infoClass, ref TokenMandatoryLabel info, int length);
    [DllImport("advapi32", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool CreateProcessWithTokenW(IntPtr token, int logonFlags, string app, string commandLine, int flags, IntPtr env, string dir, ref StartupInfo si, out ProcessInformation pi);
    [DllImport("kernel32")] static extern IntPtr GetCurrentProcess();
    [DllImport("kernel32")] static extern uint WaitForSingleObject(IntPtr handle, uint ms);

    public static int Run(string commandLine)
    {
        IntPtr token, duplicate, sid;
        if (!OpenProcessToken(GetCurrentProcess(), 0x2 | 0x8 | 0x80 | 0x1, out token)) return -Marshal.GetLastWin32Error();
        if (!DuplicateTokenEx(token, 0x2000000, IntPtr.Zero, 2, 1, out duplicate)) return -Marshal.GetLastWin32Error();
        if (!ConvertStringSidToSid("S-1-16-8192", out sid)) return -Marshal.GetLastWin32Error();
        var label = new TokenMandatoryLabel { Label = new SidAndAttributes { Sid = sid, Attributes = 0x20 } };
        if (!SetTokenInformation(duplicate, 25, ref label, Marshal.SizeOf(label) + 12)) return -Marshal.GetLastWin32Error();
        var si = new StartupInfo { cb = Marshal.SizeOf<StartupInfo>() };
        if (!CreateProcessWithTokenW(duplicate, 0, null, commandLine, 0x08000000, IntPtr.Zero, null, ref si, out var pi))
            return -Marshal.GetLastWin32Error();
        WaitForSingleObject(pi.hProcess, 30000);
        return pi.dwProcessId;
    }
}
'@
[MediumIntegrity]::Run($CommandLine)
