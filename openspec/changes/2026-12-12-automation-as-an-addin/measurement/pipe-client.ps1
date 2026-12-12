# Opens a pipe the way a client on another machine would (no current-user option), through the given host:
# "." is local, "127.0.0.1" goes through the SMB redirector, as a remote client does. Writes the outcome, with this
# process's integrity level, to -Out, so it also works from a process whose console can't be read (runas).
param([string]$Name, [string]$PipeHost = '.', [string]$Out)
$integrity = (& "$env:SystemRoot\System32\whoami.exe" /groups | Select-String 'Mandatory Label\\(\S+ \S+ \S+)').Matches |
    ForEach-Object { $_.Groups[1].Value } | Select-Object -First 1
try {
    $client = [System.IO.Pipes.NamedPipeClientStream]::new($PipeHost, $Name, [System.IO.Pipes.PipeDirection]::InOut)
    $client.Connect(4000)
    $result = 'connected'
    $client.Dispose()
}
catch { $result = "refused: $($_.Exception.GetType().Name): $($_.Exception.Message)" }
"host=$PipeHost integrity=$integrity $result" | Set-Content -Path $Out
