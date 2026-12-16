# 전투, 등장 조건, 연동, 영상 등 모드별 검사에 쓰는 클라이언트 실행기.
# 게임 준비와 정리는 Scenario.ps1에서 담당한다. 기존 검사 코드는 validation에 둔다.
function Copy-CreaturePlugin {
    param([string]$Source, [string]$Destination)
    $hash=(Get-FileHash -LiteralPath $Source -Algorithm SHA256).Hash
    [IO.File]::Copy($Source,$Destination,$false)
    if((Get-FileHash -LiteralPath $Destination -Algorithm SHA256).Hash -ne $hash){
        throw "검사 플러그인 복사 중 파일이 바뀌었습니다. $Source"
    }
    return $hash
}

function Invoke-CreatureWorld {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$GameTest,
        [Parameter(Mandatory)][string]$ScriptDirectory,
        [Parameter(Mandatory)][string]$Mod,
        [Parameter(Mandatory)][string]$Dll,
        [Parameter(Mandatory)][string]$WorldFlag,
        [ValidateSet('World','Slope','Mobile')][string]$Name='World',
        [string]$CaseFile='WorldCases.cs',
        [string]$ReportPrefix='world',
        [string]$SummaryPattern='^SUMMARY ',
        [string]$AdditionalPattern,
        [string]$ManagerFlag='-withcm',
        [string]$AudioFlag='-nosound',
        [string]$Options='',
        [switch]$Graphics,
        [switch]$BootOnly,
        [switch]$Vanilla,
        [switch]$WithCreatureManager,
        [switch]$PrepareOnly,
        [ValidateRange(1,2147483)][int]$Timeout=300
    )
    $ErrorActionPreference='Stop'
    Set-StrictMode -Version Latest
    . (Join-Path $GameTest 'tools\Scenario.ps1')
    $session=Enter-ValheimScenario -GameTest $GameTest -Name $Name -Mode Client
    try {
        $root=$session.Client
        $id=$session.Id
        $logDir=Join-Path $session.LogRoot 'Client'
        $save=Join-Path $session.SaveRoot 'Client'
        $report=Join-Path $logDir 'world.log'
        $playerLog=Join-Path $logDir 'player.log'
        $bepLog=Join-Path $logDir 'bepinex.log'
        $plugins=Join-Path $root 'BepInEx\plugins'
        $assembly=Join-Path $root 'valheim_Data\Managed\assembly_valheim.dll'
        $inputGame=Get-Content -LiteralPath "$logDir\scenario.json" -Raw -Encoding UTF8 | ConvertFrom-Json
        $expected=$inputGame.assemblySha256
        if((Get-FileHash -LiteralPath $assembly).Hash -ne $expected -or
           (Get-FileHash -LiteralPath (Join-Path $inputGame.source 'valheim_Data\Managed\assembly_valheim.dll')).Hash -ne $expected){
            throw 'The prepared game does not match the selected installation.'
        }
        if(Get-ChildItem -LiteralPath $plugins -Force){throw "Unexpected plugin in $plugins"}
        if(Get-ChildItem -LiteralPath (Join-Path $root 'BepInEx\patchers') -Force){throw 'Unexpected patcher.'}
        if($PrepareOnly){return}
        if($WithCreatureManager -and $Vanilla){throw 'Use a mod trial for CreatureManager.'}

        $hostName=$Name+'Host'
        $project=Join-Path $ScriptDirectory "$hostName.csproj"
        $build=Join-Path $logDir 'build.log'
        & dotnet build $project -c Debug -p:DeployToGame=false -p:NuGetAudit=false "-p:BootOnly=$($BootOnly.IsPresent)" "-p:GameTestClient=$root" --nologo *> $build
        if($LASTEXITCODE -ne 0){throw "검사 호스트 빌드 실패 $build"}
        $hostDll=Join-Path $ScriptDirectory "bin\Debug\net48\$hostName.dll"
        $hostHash=Copy-CreaturePlugin $hostDll (Join-Path $plugins 'WorldHost.dll')
        $cases=if($BootOnly){'boot'}else{(Get-FileHash -LiteralPath (Join-Path $ScriptDirectory $CaseFile)).Hash}
        if(!$Vanilla){
            $inputDll=(Get-Item -LiteralPath $Dll).FullName
            $hash=Copy-CreaturePlugin $inputDll (Join-Path $plugins "$Mod.dll")
        }elseif($BootOnly){$hash='vanillaprobe'}else{$hash='vanillaScout'}
        $managerHash='none'
        if($WithCreatureManager){
            $manager='C:\Program Files (x86)\Steam\steamapps\common\Valheim\BepInEx\plugins\CreatureManager.dll'
            $managerHash=Copy-CreaturePlugin $manager (Join-Path $plugins 'CreatureManager.dll')
            $Options+=" $ManagerFlag"
        }
        $evidence=@("Client assembly_valheim $expected","Host $hostHash","Cases $cases","CreatureManager $managerHash")
        # ZNet.UpdatePlayerList skips the local player under -nographics.
        # That freezes UpdateNetTime in a solo world and stalls timed attacks.
        # Enable the actual client device, keeping frame capture opt-in.
        if($Graphics){$Options+=' -creatureCapture'}
        $render=if($Graphics -or !$BootOnly){'-force-d3d11 -screen-width 960 -screen-height 540'}else{'-nographics'}
        $launch="-batchmode -public 0 $render $AudioFlag -savedir ""$save"" -logfile ""$playerLog"" $WorldFlag $id $Options"
        $inputInfo=@("$Mod $hash run=$id","Scenario $Name","Args $launch")+$evidence
        $inputInfo | Set-Content -LiteralPath (Join-Path $logDir 'creature-input.txt') -Encoding UTF8
        Write-Host "World $id $Mod $hash CreatureManager $managerHash"
        Write-Host "Logs $logDir"
        $exe=Join-Path $root 'valheim.exe'
        $proc=Start-Process -FilePath $exe -WindowStyle Hidden -WorkingDirectory $root -ArgumentList $launch -PassThru
        try {
            if(!$proc.WaitForExit($Timeout*1000)){throw [TimeoutException]::new("Timeout $id")}
            $status=$proc.ExitCode
        } finally {
            try {
                if(!$proc.HasExited){$proc.Kill();$proc.WaitForExit()}
                $generated=Join-Path $root 'BepInEx\LogOutput.log'
                if([IO.File]::Exists($generated)){Copy-Item -LiteralPath $generated -Destination $bepLog}
            } finally { $proc.Dispose() }
        }
        if(![IO.File]::Exists($report)){throw "검사 보고서가 없습니다. $playerLog"}
        if($BootOnly){$ReportPrefix='boot'}
        $copy=Join-Path $logDir ($ReportPrefix+'-'+$hash.Substring(0,12)+'-'+$id+'.txt')
        Copy-Item -LiteralPath $report -Destination $copy
        Add-Content -LiteralPath $copy -Value $evidence -Encoding UTF8
        Get-Content -LiteralPath $report -Tail 24 -Encoding UTF8 | Out-Host
        if($status -ne 0 -or !(Select-String -LiteralPath $report -Pattern '^COMPLETE world errors=0 ')){
            throw "World host failed, inspect $playerLog"
        }
        if(!$BootOnly -and !(Select-String -LiteralPath $report -Pattern $SummaryPattern)){
            throw "World assertion failed. Inspect $copy"
        }
        if($AdditionalPattern -and !(Select-String -LiteralPath $report -Pattern $AdditionalPattern)){
            throw "Additional check failed. Inspect $copy"
        }
        if($WithCreatureManager -and $ManagerFlag -eq '-brineCM' -and
            !(Select-String -LiteralPath $bepLog -SimpleMatch 'Connected to the CreatureManager combat API.')){
            throw "No CreatureManager connection confirmed. Inspect $bepLog"
        }
        Write-Host "Report $copy"
        return [pscustomobject]@{Id=$id;Report=$copy;Log=$report;Captures=$session.CaptureRoot}
    } finally { Exit-ValheimScenario -Session $session }
}
