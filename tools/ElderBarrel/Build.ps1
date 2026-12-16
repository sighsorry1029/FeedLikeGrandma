# Reuse a closed FLG editor project. The project is a local cache, never a shipping input.
param(
    [string]$Project = "$env:LOCALAPPDATA\FeedLikeGrandma\Unity6000.0.61f1",
    [string]$Blender = 'C:\Program Files\Blender Foundation\Blender 5.3\blender.exe',
    [string]$Unity = 'C:\Program Files\Unity\Hub\Editor\6000.0.61f1\Editor\Unity.exe',
    [string]$Managed = 'C:\Program Files (x86)\Steam\steamapps\common\Valheim\valheim_Data\Managed',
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
    '{"dependencies":{}}' | Set-Content -LiteralPath "$Project\Packages\manifest.json" -Encoding Ascii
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
# Only the local editor needs the original Unity behaviours and their dependencies.
# The bundle lists prefabs and art explicitly. Never package the Managed DLLs.
$manifestPath = Join-Path $Project 'Packages\manifest.json'
$manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
$manifest.dependencies | Add-Member NoteProperty 'com.unity.ugui' '2.0.0' -Force
foreach ($module in 'ai','animation','assetbundle','audio','cloth','imageconversion','imgui','jsonserialize',
    'particlesystem','physics','physics2d','screencapture','tilemap','ui','uielements','unitywebrequest',
    'unitywebrequesttexture','unitywebrequestwww','video','vr','xr') {
    $manifest.dependencies | Add-Member NoteProperty "com.unity.modules.$module" '1.0.0' -Force
}
$manifest | ConvertTo-Json -Depth 16 | Set-Content -LiteralPath $manifestPath -Encoding Ascii
$refs = New-Item -ItemType Directory -Path "$Project\Assets\ValheimReferences" -Force
foreach ($name in 'assembly_valheim','assembly_googleanalytics','assembly_guiutils','assembly_postprocessing',
    'assembly_sunshafts','assembly_utils','com.rlabrecque.steamworks.net','gui_framework','MagicaClothV2',
    'Newtonsoft.Json','PlayFab','PlayFabParty','SoftReferenceableAssets','Splatform','Unity.Burst','Unity.Burst.Unsafe',
    'Unity.Collections','Unity.Collections.LowLevel.ILSupport','Unity.InputSystem','Unity.Mathematics') {
    $src = Join-Path $Managed "$name.dll"
    $dst = Join-Path $refs.FullName "$name.dll"
    if (!(Test-Path -LiteralPath $dst) -or (Get-FileHash -LiteralPath $src).Hash -ne (Get-FileHash -LiteralPath $dst).Hash) {
        Copy-Item -LiteralPath $src -Destination $dst
    }
}
Copy-Item -LiteralPath "$PSScriptRoot\BuildElderBarrel.cs" -Destination "$art\Editor"
Copy-Item -LiteralPath "$PSScriptRoot\Elder.shader","$PSScriptRoot\Snow.shader","$source\ElderBarrel.fbx","$source\ElderIcon.png","$source\PlainIcon.png","$source\Elder.png" -Destination $art
$arguments = @('-batchmode','-nographics','-quit','-disable-assembly-updater','-projectPath',('"{0}"' -f $Project),'-executeMethod','BuildElderBarrel.Run','-logFile',('"{0}\unity.log"' -f $source))
$proc = Start-Process -FilePath $Unity -WindowStyle Hidden -PassThru -ArgumentList $arguments
$proc.WaitForExit()
$bundle = Join-Path $Project 'ElderOutput\flg_elder_barrel'
if ($proc.ExitCode -or !(Test-Path -LiteralPath $bundle -PathType Leaf) -or
    !(Select-String -LiteralPath "$source\unity.log" -SimpleMatch 'Verified standalone Feed Barrel prefabs')) {
    throw "Unity failed. See $source\unity.log"
}
Copy-Item -LiteralPath $bundle -Destination "$PSScriptRoot\..\..\assets\flg_elder_barrel" -Force
Get-Item -LiteralPath $bundle | Select-Object FullName,Length
