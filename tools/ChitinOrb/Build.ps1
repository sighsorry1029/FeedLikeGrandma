param(
    [string]$Blender = 'C:\Program Files\Blender Foundation\Blender 5.3\blender.exe',
    [string]$Unity = 'C:\Program Files\Unity\Hub\Editor\6000.0.61f1\Editor\Unity.exe'
)
$ErrorActionPreference = 'Stop'
$project = Join-Path ([IO.Path]::GetTempPath()) ("FLG-ChitinBuild-" + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path "$project\Assets\Editor", "$project\Packages", "$project\ProjectSettings" | Out-Null
Write-Output "Building chitin orb in $project"
$argsBlender = @('--background', '--factory-startup', '--python-exit-code', '1',
    '--python', ('"{0}\Model.py"' -f $PSScriptRoot), '--', ('"{0}\Source"' -f $project))
$process = Start-Process -FilePath $Blender -WindowStyle Hidden -PassThru -ArgumentList $argsBlender `
    -RedirectStandardOutput "$project\model.log" -RedirectStandardError "$project\model-errors.log"
$process.WaitForExit()
if ($process.ExitCode -ne 0) { throw "Model generation failed. See $project\model-errors.log" }
Copy-Item -LiteralPath "$PSScriptRoot\BuildChitinOrb.cs" -Destination "$project\Assets\Editor"
Copy-Item -LiteralPath "$PSScriptRoot\OrbSpirit.shader","$PSScriptRoot\OrbGel.shader","$PSScriptRoot\OrbChitin.shader" -Destination "$project\Assets"
foreach ($file in 'Orb.fbx','Chitin.png','Icon.png','SeaGlass.png','Flow.png') {
    Copy-Item -LiteralPath "$project\Source\$file" -Destination "$project\Assets"
}
'm_EditorVersion: 6000.0.61f1' | Set-Content "$project\ProjectSettings\ProjectVersion.txt" -Encoding Ascii
'{"dependencies":{"com.unity.modules.assetbundle":"1.0.0","com.unity.modules.physics":"1.0.0"}}' | Set-Content "$project\Packages\manifest.json" -Encoding Ascii
$arguments = @('-batchmode','-nographics','-quit','-projectPath',('"{0}"' -f $project),
    '-executeMethod','BuildChitinOrb.Run','-logFile',('"{0}\build.log"' -f $project))
$process = Start-Process -FilePath $Unity -WindowStyle Hidden -PassThru -ArgumentList $arguments
$process.WaitForExit()
$bundle = Join-Path $project 'Output\flg_chitin_orb'
if ($process.ExitCode -ne 0 -or !(Test-Path -LiteralPath $bundle -PathType Leaf)) {
    throw "Unity build failed. See $project\build.log"
}
$assets = New-Item -ItemType Directory -Path "$PSScriptRoot\..\..\assets" -Force
Copy-Item -LiteralPath $bundle -Destination $assets.FullName -Force
Write-Output "Editable source: $project\Source\Chitin-Orb.blend"
