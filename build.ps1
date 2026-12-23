param(
    [string]$ClassicDir = 'G:\DUSK HD',
    [string]$HdDir = 'G:\DUSK HD\DLC\DUSK HD',
    [string]$CscPath = 'C:\Users\GUGU\AppData\Local\Doubao\User Data\Default\.doubao\agent_mode\workspace\tools\roslyn\tasks\net472\csc.exe',
    [string]$Source = (Join-Path $PSScriptRoot 'src\DuskGuide.cs'),
    [string]$WorkRoot = 'C:\DuskModTest',
    [switch]$Install
)

$ErrorActionPreference = 'Stop'

if (-not (Test-Path -LiteralPath $CscPath)) { throw "找不到 Roslyn 编译器：$CscPath" }
if (-not (Test-Path -LiteralPath $Source)) { throw "找不到源文件：$Source" }

$refFiles = @(
    'mscorlib.dll',
    'System.dll',
    'System.Core.dll',
    'UnityEngine.dll',
    'UnityEngine.CoreModule.dll',
    'UnityEngine.PhysicsModule.dll',
    'UnityEngine.IMGUIModule.dll',
    'UnityEngine.TextRenderingModule.dll',
    'Assembly-CSharp.dll'
)

function Build-Variant {
    param(
        [string]$Name,
        [string]$GameDir,
        [string]$OutDir
    )

    $managed = Join-Path $GameDir 'Dusk_Data\Managed'
    $bepInExDll = Join-Path $GameDir 'BepInEx\core\BepInEx.dll'
    if (-not (Test-Path -LiteralPath $managed)) { throw "找不到 Managed 目录：$managed" }
    if (-not (Test-Path -LiteralPath $bepInExDll)) { throw "找不到 BepInEx.dll：$bepInExDll" }

    # Roslyn csc.exe 对含空格/中文的命令行与响应文件路径解析有缺陷，统一复制到无空格路径编译。
    $srcDir = Join-Path $WorkRoot 'src'
    $refDir = Join-Path $WorkRoot "refs\$Name"
    $outRoot = Join-Path $WorkRoot 'out'
    $variantOut = Join-Path $outRoot $Name
    New-Item -ItemType Directory -Force -Path $srcDir, $refDir, $variantOut, $OutDir | Out-Null

    $sourceName = Split-Path -Leaf $Source
    Copy-Item -LiteralPath $Source -Destination (Join-Path $srcDir $sourceName) -Force

    foreach ($file in $refFiles) {
        $src = Join-Path $managed $file
        if (-not (Test-Path -LiteralPath $src)) { throw "找不到引用 DLL：$src" }
        Copy-Item -LiteralPath $src -Destination (Join-Path $refDir $file) -Force
    }
    $bepSrc = $bepInExDll
    if (-not (Test-Path -LiteralPath $bepSrc)) {
        $bepSrc = Join-Path $GameDir 'BepInEx\plugins\BepInEx.dll'
    }
    if (-not (Test-Path -LiteralPath $bepSrc)) { throw "找不到 BepInEx.dll：$GameDir" }
    Copy-Item -LiteralPath $bepSrc -Destination (Join-Path $refDir 'BepInEx.dll') -Force

    $dllName = 'DuskNearestGuide.dll'
    $outDll = Join-Path $variantOut $dllName
    $rspPath = Join-Path $WorkRoot "build_$Name.rsp"

    $lines = New-Object System.Collections.Generic.List[string]
    $lines.Add('-nostdlib+')
    $lines.Add('-nologo')
    $lines.Add('-target:library')
    $lines.Add('-langversion:latest')
    $lines.Add('-optimize+')
    $lines.Add("-out:$outDll")
    foreach ($file in $refFiles) {
        $lines.Add("-r:$(Join-Path $refDir $file)")
    }
    $lines.Add("-r:$(Join-Path $refDir 'BepInEx.dll')")
    $lines.Add((Join-Path $srcDir $sourceName))
    Set-Content -LiteralPath $rspPath -Value $lines -Encoding ASCII

    & $CscPath "@$rspPath"
    if ($LASTEXITCODE -ne 0) { throw "$Name 编译失败（csc exit $LASTEXITCODE）" }
    if (-not (Test-Path -LiteralPath $outDll)) { throw "$Name 编译未生成 DLL：$outDll" }

    Copy-Item -LiteralPath $outDll -Destination (Join-Path $OutDir $dllName) -Force
    if ($Install) {
        $pluginDir = Join-Path $GameDir 'BepInEx\plugins'
        New-Item -ItemType Directory -Force -Path $pluginDir | Out-Null
        Copy-Item -LiteralPath $outDll -Destination (Join-Path $pluginDir $dllName) -Force
        Write-Host "[$Name] 已编译并安装到 $(Join-Path $pluginDir $dllName)"
    } else {
        Write-Host "[$Name] 已编译到 $(Join-Path $OutDir $dllName)"
    }
}

$projectRoot = $PSScriptRoot
Build-Variant -Name 'classic' -GameDir $ClassicDir -OutDir (Join-Path $projectRoot 'bin\classic')
Build-Variant -Name 'hd' -GameDir $HdDir -OutDir (Join-Path $projectRoot 'bin\hd')
Write-Host '全部完成。'