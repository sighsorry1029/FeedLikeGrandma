[CmdletBinding()]
param(
    [ValidateSet('Client','Server','Pair')][string]$Mode='Client',
    [string]$Dll,
    [ValidateLength(0,160)][string]$Prefab='',
    [switch]$Capture,
    [ValidateRange(10,1800)][int]$Timeout=300,
    [switch]$ListScenarios,
    [string]$Scenario,
    [hashtable]$Options,
    [string]$OptionsBase64
)
# 이 폴더의 프로젝트만 사용한다. 설치본과 캐시, 실행 잠금은 매니저가 관리한다.
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
if($ListScenarios -or $Scenario){
    . (Join-Path $PSScriptRoot 'tools\Scenario.ps1')
    if($ListScenarios){Get-ValheimScenario -GameTest $PSScriptRoot;return}
    foreach($argName in 'Mode','Dll','Prefab','Capture','Timeout'){
        if($PSBoundParameters.ContainsKey($argName)){throw "Use -Options for scenario arguments ($argName)."}
    }
    Invoke-ValheimScenario -GameTest $PSScriptRoot -Name $Scenario -Options $Options -OptionsBase64 $OptionsBase64
    return
}
if($Options -or $OptionsBase64){throw 'Specify -Scenario with -Options.'}
if((Split-Path -Leaf (Split-Path -Parent $PSScriptRoot)) -eq 'LoadtimeProfiler'){
    throw 'LoadTimeProfiler is a preloader patcher. Use -Scenario UnitySmoke.'
}
$states=@{}
$session=$null
$exitCode=1

$hostFile='ValheimGameTestHost.dll'
$utf8=[Text.UTF8Encoding]::new($false)

function Initialize-SmokeRole([string]$Role) {
    $root=$session.$Role
    if([IO.Path]::GetFullPath($root) -ne (Join-Path $PSScriptRoot "runtime\$Role")){throw '실행 폴더가 일치하지 않습니다.'}
    $data=if($Role -eq 'Client'){'valheim_Data'}else{'valheim_server_Data'}
    $exe=Join-Path $root ($data.Replace('_Data','.exe'))
    $plugins=Join-Path $root 'BepInEx\plugins'
    $tracking=Join-Path $root 'BepInEx\vtm-stage.json'
    $save=Join-Path $saveRoot $Role
    $log=Join-Path $logRoot $Role
    [void][IO.Directory]::CreateDirectory($log)
    [void][IO.Directory]::CreateDirectory($save)
    $states[$Role]=[pscustomobject]@{Role=$Role;Runtime=$root;Exe=$exe;Log=$log;Save=$save;Process=$null}
    $game=Join-Path $root "$data\Managed\assembly_valheim.dll"
    "mode=$Mode role=$Role port=$($session.Port) id=$id","mod=$modName sha256=$modHash","assembly_valheim=$((Get-FileHash -LiteralPath $game).Hash)" |
        Set-Content -Encoding UTF8 -LiteralPath (Join-Path $log 'input.txt')
    if(Get-ChildItem -LiteralPath (Join-Path $root "$data\Plugins") -Recurse -Force -File |
        Where-Object Name -NotIn 'libonigwrap.dll','lib_burst_generated.dll'){throw "예상하지 않은 네이티브 라이브러리 $root"}
    if(Get-ChildItem -LiteralPath $root -File -Force | Where-Object Name -Match '^(steam|party|xgaming)'){throw '온라인 전송 라이브러리 발견'}
    $previous=if([IO.File]::Exists($tracking)){[IO.File]::ReadAllText($tracking) | ConvertFrom-Json}else{$null}
    foreach($entry in Get-ChildItem -LiteralPath $plugins -Force){
        if(!$previous -or $entry.PSIsContainer -or $entry.Name -notin $hostFile,$modName -or
            (Get-FileHash -LiteralPath $entry.FullName).Hash -ne $previous.($entry.Name)){
            throw "이전 테스트에서 복사한 DLL과 다릅니다. 파일을 보존했습니다. $($entry.FullName)"
        }
    }
    $work=Join-Path $PSScriptRoot "tools\obj\$Role"
    $project=Join-Path $PSScriptRoot 'tools\ValheimGameTestHost.csproj'
    $build=Join-Path $log 'build.log'
    & dotnet build $project -c Debug --nologo -p:DeployToGame=false -p:NuGetAudit=false "-p:Role=$Role" "-p:Runtime=$root" "-p:BaseIntermediateOutputPath=$work/work/" "-p:OutputPath=$work/out/" *> $build
    if($LASTEXITCODE -ne 0){throw "검사 호스트 컴파일 실패 $build"}
    $hostDll=Join-Path $work "out\$hostFile"
    $expected=@{$hostFile=(Get-FileHash -LiteralPath $hostDll).Hash; $modName=$modHash}
    foreach($source in $hostDll,$modPath){
        $name=[IO.Path]::GetFileName($source)
        $destination=Join-Path $plugins $name
        [IO.File]::Copy($source,$destination,$true)
        if((Get-FileHash -LiteralPath $destination).Hash -ne $expected[$name]){throw "DLL 해시 불일치 $destination"}
    }
    [IO.File]::WriteAllText($tracking, ($expected | ConvertTo-Json), $utf8)
    $picture=if($Capture){'yes'}else{'no'}
    [IO.File]::WriteAllLines((Join-Path $log 'request.txt'),[string[]]@($Mode,$session.Port,$nonce,$modName,$Prefab,$picture),$utf8)
}

function Start-SmokeRole([string]$Role) {
    $state=$states[$Role]
    $graphics=if($Role -eq 'Server'){'-nographics'}else{'-force-d3d11 -screen-width 960 -screen-height 540'}
    $playerLog=Join-Path $state.Log 'player.log'
    $arguments="-batchmode -nosound -public 0 $graphics -vtm $id -savedir ""$($state.Save)"" -logfile ""$playerLog"""
    if($Role -eq 'Server'){$arguments+=" -port $($session.Port)"}
    $state.Process=Start-Process -FilePath $state.Exe -WorkingDirectory $state.Runtime -ArgumentList $arguments -WindowStyle Hidden -PassThru
    Write-Host "$Role PID $($state.Process.Id)   $($state.Log)"
}

function Wait-SmokeRole([string]$Role,[switch]$UntilReady) {
    $state=$states[$Role]
    $proc=$state.Process
    while(!$proc.WaitForExit(250)){
        if($session.Lease.HasExited){throw '매니저 실행 잠금이 예기치 않게 종료됐습니다.'}
        if($UntilReady -and [IO.File]::Exists((Join-Path $state.Log 'ready'))){return}
        if($Role -eq 'Client' -and $Mode -eq 'Pair' -and $states.Server.Process.HasExited){throw '연결 검사 중 서버가 먼저 종료됐습니다.'}
        if($clock.Elapsed.TotalSeconds -gt $Timeout){throw [TimeoutException]::new("$Role 검사 제한 시간 초과 ($Timeout 초)")}
    }
    $report=Join-Path $state.Log 'world.log'
    if($UntilReady -or $proc.ExitCode -ne 0 -or ![IO.File]::Exists($report) -or
        !(Select-String -LiteralPath $report -Pattern '^COMPLETE status=PASS errors=0 ')){
        if([IO.File]::Exists($report)){Get-Content -LiteralPath $report -Encoding UTF8 -Tail 10 | Out-Host}
        throw "$Role 실행 실패. 종료 코드 $($proc.ExitCode). 로그 $($state.Log)"
    }
    Get-Content -LiteralPath $report -Encoding UTF8 | Out-Host
}

try {
    if($Capture -and $Mode -eq 'Server'){throw '화면 저장은 Client 또는 Pair에서만 가능합니다.'}
    if($Prefab -match '[\r\n\x00]'){throw '프리팹 이름에 줄바꿈을 넣을 수 없습니다.'}
    $Mode=[Globalization.CultureInfo]::InvariantCulture.TextInfo.ToTitleCase($Mode.ToLowerInvariant())
    . (Join-Path $PSScriptRoot 'tools\Runtime.ps1')
    $session=Enter-ValheimTest -GameTest $PSScriptRoot -Mode $Mode
    $id=[string]$session.Id
    if($id -notmatch '^[A-Za-z0-9_-]{1,80}$'){throw '잘못된 실행 ID입니다.'}
    $nonce=[Guid]::NewGuid().ToString('N')
    if(!$Dll){$Dll=$session.Dll}
    if(!(Test-Path -LiteralPath $Dll -PathType Leaf)){throw "Debug DLL을 찾지 못했습니다. 프로젝트를 먼저 빌드하세요. $Dll"}
    $modPath=(Get-Item -LiteralPath $Dll).FullName
    $modName=[IO.Path]::GetFileName($modPath)
    if($modName -notlike '*.dll' -or $modName -eq $hostFile){throw '대상 플러그인 DLL을 지정하세요.'}
    $modHash=(Get-FileHash -LiteralPath $modPath).Hash
    $saveRoot=Join-Path $PSScriptRoot "saves\$id"
    $logRoot=Join-Path $PSScriptRoot "logs\$id"
    $captureRoot=Join-Path $PSScriptRoot "captures\$id"
    foreach($folder in $saveRoot,$logRoot,$captureRoot){
        if(Test-Path -LiteralPath $folder){throw "이미 사용한 실행 경로 $folder"}
        [void][IO.Directory]::CreateDirectory($folder)
    }
    Write-Host "GameTest $Mode   $id   $modName   $modHash"
    if($Mode -ne 'Client'){Initialize-SmokeRole Server}
    if($Mode -ne 'Server'){Initialize-SmokeRole Client}
    $clock=[Diagnostics.Stopwatch]::StartNew()
    if($Mode -ne 'Client'){Start-SmokeRole Server}
    if($Mode -eq 'Pair'){Wait-SmokeRole Server -UntilReady}
    if($Mode -ne 'Server'){
        Start-SmokeRole Client
        Wait-SmokeRole Client
        if($Capture){
            $png=Join-Path $captureRoot 'client.png'
            if(!(Test-Path -LiteralPath $png -PathType Leaf) -or (Get-Item -LiteralPath $png).Length -lt 128){throw '캡처 파일이 없습니다.'}
            Write-Host "PNG $png"
        }
    }
    if($Mode -eq 'Pair'){[IO.File]::WriteAllText((Join-Path $states.Server.Log 'finish'),$id)}
    if($Mode -ne 'Client'){Wait-SmokeRole Server}
    $exitCode=0
}
catch [TimeoutException] { $exitCode=124; [Console]::Error.WriteLine($_.Exception.Message) }
catch { [Console]::Error.WriteLine($_.Exception.Message) }
finally {
    try {
        foreach($state in $states.Values){
            if(!$state.Process){continue}
            try {
                if(!$state.Process.HasExited){$state.Process.Kill();$state.Process.WaitForExit()}
                $bep=Join-Path $state.Runtime 'BepInEx\LogOutput.log'
                if(Test-Path -LiteralPath $bep -PathType Leaf){
                    $savedLog=Join-Path $state.Log 'bepinex.log'
                    Copy-Item -LiteralPath $bep -Destination $savedLog
                    # 모드가 호스트보다 먼저 초기화될 때의 오류도 별도로 확인한다.
                    $unexpected=Select-String -LiteralPath $savedLog -Pattern '^\[(Error|Fatal)\s*:' | Where-Object {
                        $state.Role -ne 'Server' -or $_.Line -notmatch '^\[Error\s*:\s*Unity Log\]\s*(AsyncResourceUpload failed\.|This custom render path shader|Could not find material Hidden/Video|Could not find video decode shader)'
                    }
                    if($unexpected){
                        [Console]::Error.WriteLine("BepInEx 오류 발견 $savedLog")
                        if($exitCode -eq 0){$exitCode=1}
                    }
                }
            } catch { $exitCode=1; [Console]::Error.WriteLine($_.Exception.Message) }
            finally { $state.Process.Dispose() }
        }
    }
    finally { if($null -ne $session){Exit-ValheimTest -Session $session} }
}
exit $exitCode
