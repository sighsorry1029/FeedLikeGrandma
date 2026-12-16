#Requires -Version 5.1
$runtimeHelper=Join-Path $PSScriptRoot 'Runtime.ps1'
if(!(Test-Path -LiteralPath $runtimeHelper) -and (Split-Path -Leaf (Split-Path -Parent $PSScriptRoot)) -eq 'Skeleton'){
    $runtimeHelper=Join-Path $PSScriptRoot '..\..\tools\Runtime.ps1'
}
. $runtimeHelper

function Enter-ValheimScenario {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$GameTest,
        [Parameter(Mandatory)][ValidatePattern('^[a-zA-Z][a-zA-Z0-9_-]{0,63}$')][string]$Name,
        [Parameter(Mandatory)][ValidateSet('Client','Server','Pair')][string]$Mode,
        [switch]$Native,[switch]$MutableData,
        [ValidateRange(0,65532)][int]$Port=0,
        [string]$ClientSource,[string]$ServerSource,[string]$Loader,[string]$CorePath
    )
    $gt=[IO.Path]::GetFullPath($GameTest).TrimEnd('\')
    if((Split-Path -Leaf $gt) -ne 'GameTest'){throw "Expected a GameTest directory: $gt"}
    $request=@{Name=$Name;Native=$Native.IsPresent;MutableData=$MutableData.IsPresent;Port=$Port}
    foreach($key in 'ClientSource','ServerSource','Loader','CorePath'){
        $location=Get-Variable -Name $key -ValueOnly
        if($location){
            $request[$key]=(Resolve-Path -LiteralPath $location -ErrorAction Stop).ProviderPath
        }
    }
    $payload=[Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes(($request|ConvertTo-Json -Compress)))
    $lease=Open-ValheimLease -Command scenario -Root (Split-Path -Parent $gt) -Option $Mode -Profile $payload
    try {
        if($lease.GameTest -ne $gt -or $lease.Id -notmatch '^\d{8}-\d{6}-[0-9a-f]{10}$'){throw 'Incorrect scenario lease.'}
        $lease | Add-Member -NotePropertyMembers @{
            Name=$Name; Mode=$Mode; SaveRoot=(Join-Path $gt "saves\$($lease.Id)")
            CaptureRoot=(Join-Path $gt "captures\$($lease.Id)"); LogRoot=(Join-Path $gt "logs\$($lease.Id)")
        }
        Write-Host "GameTest $Name / $Mode   $($lease.Id)   $($lease.LogRoot)"
        return $lease
    } catch {
        $lease.Lease.StandardInput.Close()
        $lease.Lease.Dispose()
        throw
    }
}

function Exit-ValheimScenario {
    [CmdletBinding()]
    param([Parameter(Mandatory)]$Session,[Diagnostics.Process]$Process)
    $lease=$Session.Lease
    try {
        $lease.StandardInput.Close()
        # The CLI retains ownership of both role and port reservations until all
        # games at these exact paths exit, even if this PowerShell caller exits.
        if($Process -and !$Process.HasExited){return}
        if(!$lease.WaitForExit(30000)){throw 'GameTest still holds this session. Check the running game and its logs.'}
        if($lease.ExitCode -ne 0){throw "GameTest restore failed: $($lease.StandardError.ReadToEnd())"}
    } finally { $lease.Dispose() }
}

function Get-ValheimScenario {
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$GameTest)
    $cli=Join-Path $HOME 'RiderProjects\ValheimTestManager\app\vtm.exe'
    $result=& $cli scenarios (Split-Path -Parent $GameTest)
    if($LASTEXITCODE -ne 0){throw 'Failed to read the scenario catalog.'}
    $catalog=($result -join [Environment]::NewLine) | ConvertFrom-Json
    foreach($entry in $catalog){$entry}
}

function Invoke-ValheimScenario {
    [CmdletBinding()]
    param([string]$GameTest,[string]$Name,[hashtable]$Options,[string]$OptionsBase64)
    $items=@(Get-ValheimScenario -GameTest $GameTest)
    $target=@($items|Where-Object Name -EQ $Name)
    if($target.Count -ne 1 -or !$target[0].Available){throw "Test not available: $Name. Use -ListScenarios."}
    $item=$target[0]
    if(!$Options){$Options=@{}}
    if($OptionsBase64){
        if($Options.Count){throw 'Specify one source of scenario arguments.'}
        $json=[Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($OptionsBase64))
        if(!$json.Trim().StartsWith('{')){throw 'Scenario options must be a JSON object.'}
        $values=$json|ConvertFrom-Json -ErrorAction Stop
        foreach($field in $values.PSObject.Properties){$Options.Add($field.Name,$field.Value)}
    }
    foreach($paramName in $item.Required){
        if(!$Options[$paramName]){throw "Required option: $paramName"}
    }
    $file=Join-Path (Split-Path -Parent $GameTest) $item.Script
    $cmd=Get-Command -Name $file -CommandType ExternalScript -ErrorAction Stop
    foreach($key in $Options.Keys){if(!$cmd.Parameters.ContainsKey($key)){throw "Unknown option for $Name -$key"}}
    # Use PowerShell's normal parameter binding including switches and arrays.
    # Never evaluate a command line composed from option values.
    # Preserve the entry script's normal strict-mode policy.
    Set-StrictMode -Off
    & $file @Options
}
