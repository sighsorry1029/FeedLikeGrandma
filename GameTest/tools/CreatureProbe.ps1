# Validation hosts intentionally quit during BepInEx startup, before the menu.
# Their terminal PASS line is the result. A normal Unity exit is not expected.
function Invoke-CreatureProbe {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$GameTest,
        [Parameter(Mandatory)][string]$ScriptDirectory,
        [Parameter(Mandatory)][string]$Name,
        [Parameter(Mandatory)][ValidateSet('Client','Server')][string]$Role,
        [Parameter(Mandatory)][ValidatePattern('^[A-Za-z][A-Za-z0-9_]*$')][string]$Mod,
        [Parameter(Mandatory)][ValidatePattern('^[A-Za-z][A-Za-z0-9_-]*$')][string]$Marker,
        [Parameter(Mandatory)][string]$MarkerValue,
        [Parameter(Mandatory)][ValidatePattern('^-[A-Za-z0-9_-]+$')][string]$Flag,
        [string]$ModDll,
        [string]$Options = '',
        [string]$RequiredHash,
        [string]$Pass = 'PASS startup',
        [hashtable]$Dependencies = @{},
        [switch]$PrepareOnly,
        [switch]$ManagerFirst,
        [scriptblock]$Fixtures,
        [scriptblock]$BuildOptions
    )
    $ErrorActionPreference = 'Stop'
    Set-StrictMode -Version Latest
    . (Join-Path $GameTest 'tools\Scenario.ps1')
    . (Join-Path $GameTest 'tools\CreatureWorld.ps1')
    $session = Enter-ValheimScenario -GameTest $GameTest -Name $Name -Mode $Role
    try {
        $root = $session.$Role
        $log = Join-Path $session.LogRoot $Role
        $save = Join-Path $session.SaveRoot $Role
        $plugins = Join-Path $root 'BepInEx\plugins'
        if ($Role -eq 'Client') {
            $target = 'valheim'
            $render = '-force-d3d11'
        } else {
            $target = 'valheim_server'
            $render = '-nographics'
        }
        $managed = Join-Path $root ($target + '_Data\Managed')
        $inputGame = Get-Content -LiteralPath "$log\scenario.json" -Raw -Encoding UTF8 | ConvertFrom-Json
        $expected = $inputGame.assemblySha256
        if ((Get-FileHash -LiteralPath "$managed\assembly_valheim.dll").Hash -ne $expected -or
            (Get-FileHash -LiteralPath (Join-Path $inputGame.source ($target + '_Data\Managed\assembly_valheim.dll'))).Hash -ne $expected) {
            throw 'The prepared game does not match the selected installation.'
        }
        if ((Get-ChildItem -LiteralPath $plugins -Force) -or
            (Get-ChildItem -LiteralPath "$root\BepInEx\patchers" -Force)) { throw 'Unexpected test plugin or patcher.' }
        if ((Get-ChildItem -LiteralPath $root -File -Force | Where-Object Name -Match '^(steam|party|xgaming)') -or
            (Get-ChildItem -LiteralPath "$root\$($target)_Data\Plugins" -Recurse -File -Force |
                Where-Object Name -NotIn 'libonigwrap.dll','lib_burst_generated.dll')) {
            throw 'Unexpected native transport in offline probe.'
        }

        $project = Join-Path $ScriptDirectory 'OfflineProbe.csproj'
        $build = Join-Path $log 'build.log'
        # Client and Server can be leased independently. They never share obj.
        & dotnet build $project -c Debug -p:DeployToGame=false -p:NuGetAudit=false --nologo `
            "-p:Server=$managed" "-p:Core=$root\BepInEx\core" "-p:ManagerFirst=$($ManagerFirst.IsPresent)" `
            "-p:BaseOutputPath=bin/$Role/" "-p:BaseIntermediateOutputPath=obj/$Role/" *> $build
        if ($LASTEXITCODE -ne 0) { throw "Probe compilation failed. $build" }
        $probe = Join-Path $ScriptDirectory "bin\$Role\Debug\net48\OfflineProbe.dll"
        $probeHash = Copy-CreaturePlugin $probe "$plugins\OfflineProbe.dll"
        if ($PrepareOnly) { Write-Host "Prepared $Name $root. Build log $build"; return }
        if (!$ModDll) { $ModDll = $session.Dll }
        $source = (Get-Item -LiteralPath $ModDll).FullName
        if ($RequiredHash -and (Get-FileHash -LiteralPath $source).Hash -ne $RequiredHash) {
            throw 'Unexpected previous build.'
        }
        $hashes = @{}
        foreach ($entry in $Dependencies.GetEnumerator()) {
            if ($entry.Key -notin 'CreatureManager','CustomCreatures') { throw 'Unexpected dependency.' }
            $dll = (Get-Item -LiteralPath $entry.Value).FullName
            $hashes[$entry.Key] = Copy-CreaturePlugin $dll "$plugins\$($entry.Key).dll"
        }
        $hash = Copy-CreaturePlugin $source "$plugins\$Mod.dll"
        if ($RequiredHash -and $hash -ne $RequiredHash) { throw 'Previous build changed while staging.' }
        if ($Fixtures) { & $Fixtures $log $ScriptDirectory }
        if ($BuildOptions) { $Options += ' ' + (& $BuildOptions $hash) }
        [IO.File]::WriteAllText((Join-Path $log $Marker),$MarkerValue)
        $report = Join-Path $log 'probe-result.txt'
        $launch = "$Flag -vtmProbe $($session.Id) $render -batchmode -nosound -public 0 -savedir ""$save"" -logfile ""$log\player.log"" $Options"
        @{ name=$Name; role=$Role; assembly=$expected; probe=$probeHash; mod=$hash; dependencies=$hashes
           managerFirst=$ManagerFirst.IsPresent; arguments=$launch } | ConvertTo-Json | Set-Content -LiteralPath "$log\inputs.json" -Encoding UTF8
        Write-Host "$Name $($session.Id) logs $log"
        $proc = Start-Process -FilePath "$root\$target.exe" -WindowStyle Hidden -WorkingDirectory $root -ArgumentList $launch -PassThru
        try {
            if (!$proc.WaitForExit(60000)) { throw "Isolated probe timed out. $log" }
        } finally {
            try { if (!$proc.HasExited) { $proc.Kill(); $proc.WaitForExit() } }
            finally { $proc.Dispose() }
        }
        if (!(Test-Path -LiteralPath $report -PathType Leaf) -or
            !(Select-String -LiteralPath $report -Pattern ('^' + [regex]::Escape($Pass))) -or
            (Select-String -LiteralPath $report -Pattern '^(ERROR|FAIL)\b')) { throw "Offline probe failed. $log" }
        return [pscustomobject]@{ Log=$log; Report=$report; Hash=$hash; Dependencies=$hashes; Assembly=$expected }
    } finally { Exit-ValheimScenario -Session $session }
}
