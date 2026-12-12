# Measures task 2.11's open item: does a second user, logged on interactively, get into this user's automation pipe?
# Creates a throwaway standard user, serves the pipe as this user, connects as the other one, then deletes the user and its
# profile. The password is random, never printed, and dies with the user.
param([string]$Measurement)
$ErrorActionPreference = 'Stop'
$user = 'hexide-probe-2u'
$work = Join-Path $env:PUBLIC 'hexide-probe-2u'   # the all-users Public folder, which the second user can write
$pwsh = (Get-Command pwsh).Source
New-Item -ItemType Directory -Force $work | Out-Null
Copy-Item (Join-Path $Measurement 'pipe-client.ps1') $work
icacls $work /grant '*S-1-5-32-545:(OI)(CI)M' | Out-Null   # BUILTIN\Users may write results here

$bytes = [byte[]]::new(24); [Security.Cryptography.RandomNumberGenerator]::Fill($bytes)
$secret = ConvertTo-SecureString ([Convert]::ToBase64String($bytes) + 'a1!') -AsPlainText -Force
if (Get-LocalUser -Name $user -ErrorAction SilentlyContinue) { Remove-LocalUser -Name $user }
$account = New-LocalUser -Name $user -Password $secret -AccountNeverExpires -Description 'HexIDE #6843 measurement, delete'
Add-LocalGroupMember -Group (Get-LocalGroup -SID 'S-1-5-32-545') -Member $user
$credential = [pscredential]::new(".\$user", $secret)

function Measure-As([string]$label, [string]$level, [scriptblock]$client) {
    $name = "hexide-2u-$([guid]::NewGuid().ToString('N').Substring(0, 8))"
    $serverOut = Join-Path $env:TEMP "$name.server.txt"
    $server = Start-Process $pwsh -ArgumentList @('-NoProfile', '-File', (Join-Path $Measurement 'label-server.ps1'), '-Name', $name,
        '-Level', $level, '-Seconds', '25') -RedirectStandardOutput $serverOut -PassThru -WindowStyle Hidden
    Start-Sleep -Seconds 4
    $result = & $client $name
    $server.WaitForExit(40000) | Out-Null
    $accepted = (Get-Content $serverOut -ErrorAction SilentlyContinue | Select-String 'accepted').Count
    Remove-Item $serverOut -ErrorAction SilentlyContinue
    "$label (server label: $level): $result; server accepted $accepted"
}

$asOther = {
    param($name, $mode)
    $out = Join-Path $work "$name.$mode.txt"
    # Windows PowerShell 5.1: PowerShell 7 is a Store install here, which only this user's profile can reach.
    $p = Start-Process "$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe" -Credential $credential -LoadUserProfile `
            -WorkingDirectory $work -PassThru -WindowStyle Hidden -ArgumentList @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', (Join-Path $work 'pipe-client.ps1'), '-Name', $name, '-Out', $out)
        $p.WaitForExit(30000) | Out-Null
    (Get-Content $out -Raw -ErrorAction SilentlyContinue) -replace '\s+', ' '
}

try {
    $whoOther = Start-Process "$env:SystemRoot\System32\whoami.exe" -ArgumentList '/groups' -Credential $credential `
        -LoadUserProfile -WorkingDirectory $work -PassThru -WindowStyle Hidden -RedirectStandardOutput (Join-Path $work 'groups.txt')
    $whoOther.WaitForExit(15000) | Out-Null
    $groups = Get-Content (Join-Path $work 'groups.txt')
    "second user's logon: interactive group $(@($groups | Select-String 'NT AUTHORITY\\INTERACTIVE').Count -gt 0); " +
        "label $(($groups | Select-String 'Mandatory Label\\(\S+ \S+ \S+)').Matches[0].Groups[1].Value)"

    Measure-As 'this user, plain client' 'none' {
        param($name) $o = Join-Path $env:TEMP "$name.self.txt"
        & $pwsh -NoProfile -File (Join-Path $Measurement 'pipe-client.ps1') -Name $name -Out $o
        (Get-Content $o -Raw) -replace '\s+', ' '; Remove-Item $o }
    Measure-As 'second user, plain client' 'none' { param($name) & $asOther $name 'client' }
    Measure-As 'second user, plain client' 'HI' { param($name) & $asOther $name 'client' }
}
finally {
    Remove-LocalUser -SID $account.SID
    Get-CimInstance Win32_UserProfile | Where-Object { $_.SID -eq $account.SID.Value } | Remove-CimInstance
    Remove-Item -Recurse -Force $work
    "cleanup: user present $([bool](Get-LocalUser -Name $user -ErrorAction SilentlyContinue)); " +
        "profile present $([bool](Get-CimInstance Win32_UserProfile | Where-Object { $_.SID -eq $account.SID.Value })); " +
        "folder present $(Test-Path $work)"
}
