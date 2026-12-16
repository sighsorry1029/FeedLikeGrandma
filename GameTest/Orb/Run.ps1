#Requires -Version 5.1
[CmdletBinding(DefaultParameterSetName='Visual')]
param(
    [Parameter(ParameterSetName='Headless',Mandatory)][switch]$Headless,
    [Parameter(ParameterSetName='Effects',Mandatory)][switch]$Effects,
    [Parameter(ParameterSetName='Barrel',Mandatory)][switch]$Barrel,
    [Parameter(ParameterSetName='Barrel')][string]$PreviousItems,
    [Parameter(ParameterSetName='Barrel')][string]$NpcGoesLiveDll,
    [Parameter(ParameterSetName='Barrel')][string]$ItemDataManagerHostDll,
    [Parameter(ParameterSetName='Hammer',Mandatory)][switch]$Hammer,
    [Parameter(ParameterSetName='Hammer')][string]$DataForgeDll,
    [Parameter(ParameterSetName='Hammer')][string]$LayoutDirectory,
    [Parameter(ParameterSetName='Hammer')][ValidatePattern('^[a-zA-Z0-9_]+(,[a-zA-Z0-9_]+)*$')][string]$ExpectedTags='misc,storage,food',
    [Parameter(ParameterSetName='Visual')][switch]$Film,
    [string]$Dll,
    [switch]$PrepareOnly,
    [ValidateRange(30,1800)][int]$Timeout=420
)
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
$gt=Split-Path -Parent $PSScriptRoot
. (Join-Path $gt 'tools\Scenario.ps1')
. (Join-Path $gt 'tools\CreatureWorld.ps1')
$case=$PSCmdlet.ParameterSetName
$session=Enter-ValheimScenario -GameTest $gt -Name OrbWorld -Mode Client
try {
    $root=$session.Client
    $log=Join-Path $session.LogRoot Client
    $save=Join-Path $session.SaveRoot Client
    $plugins=Join-Path $root 'BepInEx\plugins'
    $manifest=Get-Content -LiteralPath (Join-Path $log 'scenario.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    $assembly='valheim_Data\Managed\assembly_valheim.dll'
    foreach($folder in $root,$manifest.source){
        if((Get-FileHash -LiteralPath (Join-Path $folder $assembly)).Hash -ne $manifest.assemblySha256){
            throw 'Client assembly mismatch.'
        }
    }
    if((Get-ChildItem -LiteralPath $plugins -Force) -or (Get-ChildItem -LiteralPath (Join-Path $root 'BepInEx\patchers') -Force)){
        throw 'Unexpected plugins or patchers in the test session.'
    }
    if(!$Dll){$Dll=$session.Dll}
    $inputDll=(Get-Item -LiteralPath $Dll).FullName
    $build=Join-Path $log 'build.log'
    $project=Join-Path $PSScriptRoot 'WorldHost.csproj'
    & dotnet build $project -c Debug -p:DeployToGame=false -p:NuGetAudit=false "-p:GameTestClient=$root" --nologo *> $build
    if($LASTEXITCODE){throw "Orb host build failed. See $build"}
    $hostDll=Join-Path $PSScriptRoot 'bin\Debug\net48\WorldHost.dll'
    $hostHash=Copy-CreaturePlugin $hostDll (Join-Path $plugins 'WorldHost.dll')
    $modHash=Copy-CreaturePlugin $inputDll (Join-Path $plugins 'FeedLikeGrandma.dll')
    if($NpcGoesLiveDll){
        $npcHash=Copy-CreaturePlugin (Get-Item -LiteralPath $NpcGoesLiveDll).FullName (Join-Path $plugins 'NPCGoesLive.dll')
    }
    if($ItemDataManagerHostDll){
        $provider=Get-Item -LiteralPath $ItemDataManagerHostDll
        $providerHash=Copy-CreaturePlugin $provider.FullName (Join-Path $plugins $provider.Name)
    }
    if($PreviousItems){
        Copy-Item -LiteralPath $PreviousItems -Destination (Join-Path $session.CaptureRoot 'previous-items.dat')
    }
    if($LayoutDirectory -and !$DataForgeDll){throw 'LayoutDirectory requires DataForgeDll.'}
    if($DataForgeDll){
        $forgeHash=Copy-CreaturePlugin (Get-Item -LiteralPath $DataForgeDll).FullName (Join-Path $plugins 'DataForge.dll')
        if($LayoutDirectory){
            $config=New-Item -ItemType Directory -Path (Join-Path $root 'BepInEx\config\DataForge')
            foreach($name in 'hammerLayout.reference.yml','hammerLayout.on.yml','hammerLayout.off.yml'){
                Copy-Item -LiteralPath (Join-Path $LayoutDirectory $name) -Destination $config.FullName
            }
        }
    }
    $playerLog=Join-Path $log 'player.log'
    $render=switch($case){
        'Headless' {'-nographics -nosound'}
        'Effects'  {'-force-d3d11 -screen-width 960 -screen-height 540'}
        'Visual'   {'-force-d3d11 -screen-width 960 -screen-height 540 -nosound'}
        'Barrel'   {'-force-d3d11 -screen-width 960 -screen-height 540 -nosound'}
        'Hammer'   {'-force-d3d11 -screen-width 1280 -screen-height 720 -nosound'}
    }
    $launch="-batchmode -public 0 $render -savedir ""$save"" -logfile ""$playerLog"" -flgworld $($session.Id) -orbCase $case"
    if($Film){$launch+=' -creatureCapture'}
    if($Hammer){$launch+=" -barrelTags $ExpectedTags"}
    if($DataForgeDll){$launch+=' -withDataForge'}
    if($NpcGoesLiveDll){$launch+=' -withNpcGoesLive'}
    if($ItemDataManagerHostDll){$launch+=' -withItemDataManager'}
    $evidence=@("FeedLikeGrandma $modHash run=$($session.Id)","Scenario OrbWorld $case","Args $launch",
                "Client assembly_valheim $($manifest.assemblySha256)","Host $hostHash")
    if($DataForgeDll){$evidence+="DataForge $forgeHash layouts=$LayoutDirectory"}
    if($NpcGoesLiveDll){$evidence+="NPCGoesLive $npcHash"}
    if($ItemDataManagerHostDll){$evidence+="$($provider.Name) $providerHash"}
    $evidence | Set-Content -LiteralPath (Join-Path $log 'creature-input.txt') -Encoding UTF8
    if($PrepareOnly){Write-Host "Orb host compiled. No game started. $log";return}
    $proc=Start-Process -FilePath (Join-Path $root 'valheim.exe') -WindowStyle Hidden -WorkingDirectory $root -ArgumentList $launch -PassThru
    try {
        if(!$proc.WaitForExit($Timeout*1000)){throw "Orb $case timeout. See $log"}
        $status=$proc.ExitCode
    } finally {
        try {
            if(!$proc.HasExited){$proc.Kill();$proc.WaitForExit()}
            $generated=Join-Path $root 'BepInEx\LogOutput.log'
            if([IO.File]::Exists($generated)){Copy-Item -LiteralPath $generated -Destination (Join-Path $log 'bepinex.log')}
        } finally {$proc.Dispose()}
    }
    $report=Join-Path $log 'world.log'
    if(![IO.File]::Exists($report)){throw "Missing world report. See $playerLog"}
    Get-Content -LiteralPath $report -Tail 12 -Encoding UTF8 | Out-Host
    if($status -ne 0 -or !(Select-String -LiteralPath $report -Pattern "^PASS OrbWorld $case$") -or
       !(Select-String -LiteralPath $report -Pattern '^COMPLETE world errors=0 ')){
        throw "Orb $case failed. See $report"
    }
    [pscustomobject]@{Id=$session.Id;Case=$case;Report=$report;Captures=$session.CaptureRoot}
} finally {Exit-ValheimScenario -Session $session}
