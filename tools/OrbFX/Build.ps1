param(
    [Parameter(Mandatory = $true)][string]$AudioDirectory,
    [string]$Unity = 'C:\Program Files\Unity\Hub\Editor\6000.0.61f1\Editor\Unity.exe'
)
$ErrorActionPreference = 'Stop'
$project = Join-Path ([IO.Path]::GetTempPath()) ("FLG-OrbFX-" + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path "$project\Assets\Editor", "$project\Packages", "$project\ProjectSettings" | Out-Null
Copy-Item -LiteralPath "$PSScriptRoot\BuildOrbFX.cs" -Destination "$project\Assets\Editor"
Copy-Item -Path "$AudioDirectory\*.wav" -Destination "$project\Assets"
'm_EditorVersion: 6000.0.61f1' | Set-Content "$project\ProjectSettings\ProjectVersion.txt" -Encoding Ascii
@'
{
  "dependencies": {
    "com.unity.modules.assetbundle": "1.0.0",
    "com.unity.modules.audio": "1.0.0",
    "com.unity.modules.particlesystem": "1.0.0"
  }
}
'@ | Set-Content "$project\Packages\manifest.json" -Encoding Ascii
Write-Output "Building effects in $project"
$arguments = @('-batchmode', '-quit', '-projectPath', ('"{0}"' -f $project),
    '-executeMethod', 'BuildOrbFX.Run', '-logFile', ('"{0}\build.log"' -f $project))
$process = Start-Process -FilePath $Unity -WindowStyle Hidden -PassThru -ArgumentList $arguments
$process.WaitForExit()
$bundle = Join-Path $project 'Output\flg_orb_fx'
if ($process.ExitCode -ne 0 -or !(Test-Path -LiteralPath $bundle -PathType Leaf)) {
    throw "Unity build failed. See $project\build.log"
}
$assets = New-Item -ItemType Directory -Path "$PSScriptRoot\..\..\assets" -Force
Copy-Item -LiteralPath $bundle -Destination $assets.FullName -Force
Write-Output "Built $bundle"
