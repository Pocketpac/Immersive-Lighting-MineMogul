param(
    [Parameter(Mandatory = $true)]
    [string]$GamePath
)

$ErrorActionPreference = 'Stop'

$game = (Resolve-Path -LiteralPath $GamePath).Path
$managed = Join-Path $game 'MineMogul_Data\Managed'
$bepinex = Join-Path $game 'BepInEx\core'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'

$assemblies = @(
    'Assembly-CSharp.dll'
    'MineMogul.Box3D.dll'
    'UnityEngine.dll'
    'UnityEngine.CoreModule.dll'
    'UnityEngine.InputLegacyModule.dll'
    'UnityEngine.PhysicsModule.dll'
    'UnityEngine.TextRenderingModule.dll'
    'UnityEngine.UI.dll'
    'UnityEngine.UIModule.dll'
    'Unity.Postprocessing.Runtime.dll'
    'netstandard.dll'
)
$references = @($assemblies | ForEach-Object { Join-Path $managed $_ })
$references += Join-Path $bepinex 'BepInEx.dll'
$references += Join-Path $bepinex '0Harmony.dll'

foreach ($required in @($compiler) + $references) {
    if (!(Test-Path -LiteralPath $required -PathType Leaf)) {
        throw "Required file is missing at $required"
    }
}

$output = New-Item -ItemType Directory -Force (Join-Path $PSScriptRoot 'build')
$dll = Join-Path $output.FullName 'MineScreenLighting.dll'
$source = Join-Path $PSScriptRoot 'ImmersiveLighting.cs'
& $compiler /nologo /target:library "/out:$dll" ($references | ForEach-Object { "/r:$_" }) $source
if ($LASTEXITCODE -ne 0) {
    throw "Compilation failed with exit code $LASTEXITCODE"
}
