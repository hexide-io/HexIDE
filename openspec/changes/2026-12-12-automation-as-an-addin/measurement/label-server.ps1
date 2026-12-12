# The Windows pipe as design section 2 creates it: CreateNamedPipeW with a descriptor granting only the current user's SID,
# a mandatory integrity label at -Level (no write up, no read up; omit with -Level none), PIPE_REJECT_REMOTE_CLIENTS and
# FILE_FLAG_FIRST_PIPE_INSTANCE. Accepts connections for -Seconds, writing one line per accepted client. Windows only.
param([string]$Name, [string]$Level = 'HI', [int]$Seconds = 20)
Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
public static class LabelledPipe
{
    [StructLayout(LayoutKind.Sequential)] struct SecurityAttributes { public int nLength; public IntPtr lpSecurityDescriptor; public int bInheritHandle; }
    [DllImport("advapi32", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern bool ConvertStringSecurityDescriptorToSecurityDescriptorW(string sddl, int revision, out IntPtr descriptor, IntPtr size);
    [DllImport("kernel32", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern SafePipeHandle CreateNamedPipeW(string name, uint openMode, uint pipeMode, uint maxInstances, uint outBuffer, uint inBuffer, uint timeout, ref SecurityAttributes attributes);
    public static SafePipeHandle Create(string name, string sddl, bool first)
    {
        IntPtr descriptor;
        if (!ConvertStringSecurityDescriptorToSecurityDescriptorW(sddl, 1, out descriptor, IntPtr.Zero))
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        var attributes = new SecurityAttributes { nLength = Marshal.SizeOf<SecurityAttributes>(), lpSecurityDescriptor = descriptor };
        // PIPE_ACCESS_DUPLEX | FILE_FLAG_OVERLAPPED [| FILE_FLAG_FIRST_PIPE_INSTANCE]; PIPE_TYPE_BYTE | PIPE_REJECT_REMOTE_CLIENTS
        uint openMode = 0x3 | 0x40000000 | (first ? 0x00080000u : 0u);
        var handle = CreateNamedPipeW(@"\\.\pipe\" + name, openMode, 0x8, 255, 4096, 4096, 0, ref attributes);
        if (handle.IsInvalid) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        return handle;
    }
}
'@
$sid = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value
# The host's own descriptor (WindowsAutomationPipe.DescriptorFor): owner and group the user, a protected DACL granting only
# the user, and the label unless -Level none.
$sddl = "O:$($sid)G:$($sid)D:P(A;;GA;;;$sid)" + $(if ($Level -ne 'none') { "S:(ML;;NWNR;;;$Level)" } else { '' })
$deadline = (Get-Date).AddSeconds($Seconds)
$first = $true
while ((Get-Date) -lt $deadline) {
    try { $handle = [LabelledPipe]::Create($Name, $sddl, $first) }
    catch { "create failed: $($_.Exception.InnerException.Message)"; break }
    $first = $false
    $pipe = [System.IO.Pipes.NamedPipeServerStream]::new('InOut', $true, $false, $handle)
    $wait = $pipe.WaitForConnectionAsync()
    if ($wait.Wait([int][Math]::Max(1, ($deadline - (Get-Date)).TotalMilliseconds))) { "accepted a client" }
    $pipe.Dispose()
}
