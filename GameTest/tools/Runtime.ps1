#Requires -Version 5.1
# Hold a CLI connection for the whole test. The desktop manager can stay closed.
function Open-ValheimLease {
    [CmdletBinding()]
    param([Parameter(Mandatory)][ValidateSet('session','guard','scenario')][string]$Command,
        [Parameter(Mandatory)][string]$Root,[Parameter(Mandatory)][string]$Option,[string]$Profile)
    $cli=Join-Path $HOME 'RiderProjects\ValheimTestManager\app\vtm.exe'
    if(!(Test-Path -LiteralPath $cli -PathType Leaf)){throw "Valheim Test Manager CLI not found: $cli"}
    $full=[IO.Path]::GetFullPath($Root).TrimEnd('\')
    if($full.Contains('"') -or $Option -notmatch '^(Client|Server|Pair|-?\d+)$'){throw 'Invalid test path or mode.'}
    $psi=[Diagnostics.ProcessStartInfo]::new()
    $psi.FileName=$cli
    $psi.Arguments=$Command+' "'+$full+'" '+$Option
    if($Command -eq 'scenario'){
        if($Profile -notmatch '^[a-zA-Z0-9+/]+=*$'){throw 'Invalid scenario request.'}
        $psi.Arguments+=' '+$Profile
    }
    $psi.UseShellExecute=$false
    $psi.CreateNoWindow=$true
    $psi.WindowStyle=[Diagnostics.ProcessWindowStyle]::Hidden
    $psi.RedirectStandardInput=$true
    $psi.RedirectStandardOutput=$true
    $psi.RedirectStandardError=$true
    $psi.StandardOutputEncoding=[Text.Encoding]::UTF8
    $psi.StandardErrorEncoding=[Text.Encoding]::UTF8
    $proc=[Diagnostics.Process]::Start($psi)
    try {
        $line=$proc.StandardOutput.ReadLine()
        if(!$line){throw $proc.StandardError.ReadToEnd()}
        $result=$line | ConvertFrom-Json
        if(!$result.Id -or $proc.HasExited){throw 'Failed to acquire an isolated Valheim test session.'}
        $result | Add-Member -NotePropertyName Lease -NotePropertyValue $proc
        return $result
    } catch {
        $proc.StandardInput.Close()
        $proc.Dispose()
        throw
    }
}
function Enter-ValheimTest {
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$GameTest,[Parameter(Mandatory)][ValidateSet('Client','Server','Pair')][string]$Mode)
    if((Split-Path -Leaf $GameTest) -ne 'GameTest'){throw 'Expected GameTest folder.'}
    Open-ValheimLease -Command session -Root (Split-Path -Parent $GameTest) -Option $Mode
}
function Enter-ValheimRuntimeGuard {
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Runtime,[int]$Port=-1)
    Open-ValheimLease -Command guard -Root $Runtime -Option ([string]$Port)
}
function Exit-ValheimTest {
    [CmdletBinding()]
    param([Parameter(Mandatory)]$Session)
    $proc=$Session.Lease
    try {
        $proc.StandardInput.Close()
        if(!$proc.WaitForExit(5000)){throw 'The test session is still closing.'}
        if($proc.ExitCode -ne 0){throw 'The session lock process was interrupted.'}
    } finally { $proc.Dispose() }
}
