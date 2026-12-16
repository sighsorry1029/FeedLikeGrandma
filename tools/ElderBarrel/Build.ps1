# Reuse a closed FLG editor project. The project is a local cache, never a shipping input.
param(
    [string]$Project = "$env:LOCALAPPDATA\FeedLikeGrandma\Unity6000.0.61f1",
    [string]$Blender = 'C:\Program Files\Blender Foundation\Blender 5.3\blender.exe',
    [string]$Unity = 'C:\Program Files\Unity\Hub\Editor\6000.0.61f1\Editor\Unity.exe',
    [switch]$ModelOnly,
    [switch]$ReuseModel
)
$ErrorActionPreference = 'Stop'
$lock = Join-Path $Project 'Temp\UnityLockfile'
if (Test-Path -LiteralPath $lock) {
    # A failed batch job can leave an unlocked file. Unity handles that file on launch.
    try { [IO.File]::Open($lock, 'Open', 'Read', 'None').Dispose() }
    catch { throw 'Close this Unity project before building.' }
}
if (!(Test-Path -LiteralPath $Project)) {
    New-Item -ItemType Directory -Path "$Project\ProjectSettings","$Project\Packages" | Out-Null
    'm_EditorVersion: 6000.0.61f1' | Set-Content -LiteralPath "$Project\ProjectSettings\ProjectVersion.txt" -Encoding Ascii
    '{"dependencies":{"com.unity.modules.assetbundle":"1.0.0","com.unity.modules.physics":"1.0.0"}}' | Set-Content -LiteralPath "$Project\Packages\manifest.json" -Encoding Ascii
}
if (!(Select-String -LiteralPath "$Project\ProjectSettings\ProjectVersion.txt" -Pattern '^m_EditorVersion: 6000\.0\.61f1$')) {
    throw 'Unexpected Unity version.'
}
$source = Join-Path $Project 'ElderSource'
$art = Join-Path $Project 'Assets\ElderBarrel'
New-Item -ItemType Directory -Path "$art\Editor",$source -Force | Out-Null
if (!$ReuseModel) {
    $arguments = @('--background','--factory-startup','--python-exit-code','1','--python',('"{0}\Model.py"' -f $PSScriptRoot),'--',('"{0}"' -f $source))
    $proc = Start-Process -FilePath $Blender -WindowStyle Hidden -PassThru -ArgumentList $arguments -RedirectStandardOutput "$source\model.log" -RedirectStandardError "$source\errors.log"
    $proc.WaitForExit()
    if ($proc.ExitCode) { throw "Model failed. See $source\model.log and errors.log" }
    Write-Output "Editable scene $source\ElderBarrel.blend"
}
if ($ModelOnly) { return }
Copy-Item -LiteralPath "$PSScriptRoot\BuildElderBarrel.cs" -Destination "$art\Editor"
Copy-Item -LiteralPath "$PSScriptRoot\Elder.shader","$source\ElderBarrel.fbx","$source\ElderIcon.png","$source\PlainIcon.png","$source\Elder.png" -Destination $art
$arguments = @('-batchmode','-nographics','-quit','-projectPath',('"{0}"' -f $Project),'-executeMethod','BuildElderBarrel.Run','-logFile',('"{0}\unity.log"' -f $source))
$proc = Start-Process -FilePath $Unity -WindowStyle Hidden -PassThru -ArgumentList $arguments
$proc.WaitForExit()
$bundle = Join-Path $Project 'ElderOutput\flg_elder_barrel'
if ($proc.ExitCode -or !(Test-Path -LiteralPath $bundle -PathType Leaf)) { throw "Unity failed. See $source\unity.log" }
Copy-Item -LiteralPath $bundle -Destination "$PSScriptRoot\..\..\assets\flg_elder_barrel" -Force
Get-Item -LiteralPath $bundle | Select-Object FullName,Length
