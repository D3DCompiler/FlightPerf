<#
.SYNOPSIS
    FlightPerf 模拟飞行起降性能计算软件 - 离线构建脚本。

.DESCRIPTION
    使用 Windows 自带的 .NET Framework 4.8 编译器离线构建:
        C:\Windows\Microsoft.NET\Framework64\v4.0.30319\MSBuild.exe
    XAML 由 Microsoft.WinFx.targets + PresentationBuildTasks 编译为 BAML。
    X-Plane 插件用 MinGW-w64 的 g++ 编译(缺失时跳过)。

    产物:
        build\lib\FlightPerf.Core.dll        计算内核
        build\tests\FlightPerf.Tests.exe     离线自检测试
        build\app\FlightPerf.exe             主程序
        build\app\data\aircraft\*.xml        机型性能数据
        build\server\FlightPerf-Server.exe   本机服务(供 AviTab 浏览器调用)
        build\plugin\FlightPerf.xpl          X-Plane 插件

.PARAMETER Configuration
    Debug 或 Release(默认 Release)。

.PARAMETER Test
    构建并运行离线测试套件。

.PARAMETER Run
    构建完成后启动主程序。

.PARAMETER Clean
    删除 build 目录后退出。

.PARAMETER Pack
    生成可分发的安装包与 zip 到 dist\ 目录。

    powershell -ExecutionPolicy Bypass -File .\build.ps1 -Test -Pack
#>
[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')][string]$Configuration = 'Release',
    [switch]$Test,
    [switch]$Run,
    [switch]$Clean,
    [switch]$Pack
)

$ErrorActionPreference = 'Stop'

$root     = $PSScriptRoot
if (-not $root) { $root = Split-Path -Parent $MyInvocation.MyCommand.Definition }
$buildDir = Join-Path $root 'build'
$distDir  = Join-Path $root 'dist'
$coreProj = Join-Path $root 'src\FlightPerf.Core\FlightPerf.Core.csproj'
$appProj  = Join-Path $root 'src\FlightPerf.App\FlightPerf.App.csproj'
$testProj = Join-Path $root 'tests\FlightPerf.Tests\FlightPerf.Tests.csproj'
$serverProj = Join-Path $root 'src\FlightPerf.Server\FlightPerf.Server.csproj'
$setupProj  = Join-Path $root 'src\FlightPerf.Setup\FlightPerf.Setup.csproj'
$dataDir  = Join-Path $root 'data'

function Write-Step([string]$text) {
    Write-Host ''
    Write-Host ('=== ' + $text + ' ') -ForegroundColor Cyan -NoNewline
    Write-Host ('=' * [Math]::Max(1, 62 - $text.Length)) -ForegroundColor DarkCyan
}

function Write-Ok([string]$text)    { Write-Host ('  [OK]   ' + $text) -ForegroundColor Green }
function Write-Warn2([string]$text) { Write-Host ('  [WARN] ' + $text) -ForegroundColor Yellow }
function Write-Err2([string]$text)  { Write-Host ('  [FAIL] ' + $text) -ForegroundColor Red }

function Find-MSBuild {
    $candidates = New-Object System.Collections.Generic.List[string]
    if ($env:WINDIR) {
        $candidates.Add((Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\MSBuild.exe'))
        $candidates.Add((Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\MSBuild.exe'))
    }
    $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
    if (Test-Path -LiteralPath $vswhere) {
        $found = & $vswhere -latest -products * -requires Microsoft.Component.MSBuild -find 'MSBuild\**\Bin\MSBuild.exe'
        if ($found) { foreach ($f in $found) { $candidates.Add($f) } }
    }
    foreach ($c in $candidates) {
        if ($c -and (Test-Path -LiteralPath $c)) { return $c }
    }
    $cmd = Get-Command msbuild -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }
    throw 'MSBuild.exe not found. Please install .NET Framework 4.x.'
}

$msbuild = Find-MSBuild
Write-Host ''
Write-Host 'FlightPerf 离线构建' -ForegroundColor White
Write-Host ('  配置      : ' + $Configuration)
Write-Host ('  MSBuild   : ' + $msbuild)
Write-Host ('  工作目录  : ' + $root)

# ---------------------------------------------------------------- 编码自检
# .ps1 必须有 BOM、所有文本文件必须是合法 UTF-8。有问题直接中止,避免带病构建。
$encCheck = Join-Path $root 'tools\check_encoding.ps1'
if (Test-Path -LiteralPath $encCheck) {
    Write-Step '编码自检'
    & powershell -ExecutionPolicy Bypass -NoProfile -File $encCheck | Out-Null
    if ($LASTEXITCODE -ne 0) {
        Write-Err2 '编码自检未通过,已中止。运行 tools\check_encoding.ps1 查看详情。'
        exit 1
    }
    Write-Ok '编码自检通过'
}

if ($Clean) {
    Write-Step '清理'
    if (Test-Path -LiteralPath $buildDir) { Remove-Item -LiteralPath $buildDir -Recurse -Force }
    if (Test-Path -LiteralPath $distDir)  { Remove-Item -LiteralPath $distDir  -Recurse -Force }
    Write-Ok 'build 与 dist 已删除'
    return
}

function Invoke-Build([string]$project, [string]$label) {
    if (-not (Test-Path -LiteralPath $project)) { throw ('项目文件不存在: ' + $project) }
    Write-Step ('构建 ' + $label)
    $msbuildArgs = @(
        $project,
        ('/p:Configuration=' + $Configuration),
        '/nologo',
        '/verbosity:minimal',
        '/nodeReuse:false'
    )
    $output = & $msbuild @msbuildArgs 2>&1
    $code = $LASTEXITCODE
    foreach ($line in $output) {
        $s = [string]$line
        if ($s -match 'warning (MSB3644|MSB3270)') { continue }
        if ($s.Trim().Length -gt 0) { Write-Host ('  ' + $s.Trim()) }
    }
    if ($code -ne 0) {
        Write-Err2 ($label + ' 构建失败 (exit ' + $code + ')')
        throw ('构建失败: ' + $label)
    }
    Write-Ok ($label + ' 构建完成')
}

# ---------------------------------------------------------------- 构建内核
Invoke-Build $coreProj 'FlightPerf.Core (计算内核)'

# ---------------------------------------------------------------- 构建测试
$testOk = $true
if ($Test) {
    Invoke-Build $testProj 'FlightPerf.Tests (离线测试)'
    Write-Step '运行离线测试套件'
    $testExe = Join-Path $buildDir 'tests\FlightPerf.Tests.exe'
    & $testExe
    if ($LASTEXITCODE -ne 0) {
        $testOk = $false
        Write-Err2 ('测试未全部通过 (exit ' + $LASTEXITCODE + ')')
    } else {
        Write-Ok '测试全部通过'
    }
}

# ---------------------------------------------------------------- 构建主程序
# 先清空 app 输出目录:否则上一次构建留下的临时文件会被一并打进分发包。
$appOut = Join-Path $buildDir 'app'
if (Test-Path -LiteralPath $appOut) {
    Remove-Item -LiteralPath $appOut -Recurse -Force -ErrorAction SilentlyContinue
}
Invoke-Build $appProj 'FlightPerf.App (WPF 主程序)'

# ---------------------------------------------------------------- 部署数据
$appData = Join-Path $buildDir 'app\data\aircraft'
if (Test-Path -LiteralPath $dataDir) {
    if (Test-Path -LiteralPath (Join-Path $buildDir 'app\data')) {
        Remove-Item -LiteralPath (Join-Path $buildDir 'app\data') -Recurse -Force
    }
    New-Item -ItemType Directory -Path $appData -Force | Out-Null
    Copy-Item -Path (Join-Path $dataDir 'aircraft\*.xml') -Destination $appData -Force
    $n = (Get-ChildItem -LiteralPath $appData -Filter '*.xml').Count
    Write-Ok ($n.ToString() + ' 个机型数据文件已部署到 build\app\data\aircraft\')
} else {
    Write-Warn2 '未找到 data 目录,主程序将使用内置机型数据。'
}

# ---------------------------------------------------------------- 本机服务 (AviTab 集成)
Write-Step '构建 FlightPerf 本机服务'
Invoke-Build $serverProj 'FlightPerf.Server (本机服务)'
$serverOut = Join-Path $root 'build\server'
$webSrc = Join-Path $root 'src\FlightPerf.Server\web'
if (Test-Path $webSrc) {
    Copy-Item (Join-Path $webSrc '*') $serverOut -Recurse -Force
}
if (Test-Path (Join-Path $serverOut 'FlightPerf-Server.exe')) {
    Write-Ok 'FlightPerf-Server.exe (供座舱面板与网页版调用)'
} else {
    Write-Err2 '未生成 FlightPerf-Server.exe'
    exit 1
}

# ---------------------------------------------------------------- X-Plane 插件 (.xpl)
$gpp = 'C:\mingw64\bin\g++.exe'
if (Test-Path $gpp) {
    Write-Step '构建 FlightPerf X-Plane 插件 (.xpl)'
    $pluginOut = Join-Path $root 'build\plugin'
    New-Item -ItemType Directory -Path $pluginOut -Force | Out-Null
    $xpl = Join-Path $pluginOut 'FlightPerf.xpl'
    if (Test-Path $xpl) { Remove-Item $xpl -Force }
    $sdk = Join-Path $root 'third\SDK'
    $sdkInc = Join-Path $sdk 'CHeaders\XPLM'
    $sdkLib = Join-Path $sdk 'Libraries\Win'
    if (-not (Test-Path $sdkInc)) {
        Write-Warn2 '未找到 X-Plane SDK 头文件,跳过插件构建'
    } else {
        $gArgs = @('-O2','-m64','-shared','-std=c++17','-static','-static-libgcc','-static-libstdc++',
                   '-DIBM','-DXPLM200','-DXPLM210','-DXPLM300','-DXPLM301','-DXPLM303','-DXPLM400',
                   ('-I' + $sdkInc),
                   '-o',$xpl, (Join-Path $root 'src\FlightPerf.Plugin\FlightPerfPlugin.cpp'),
                   ('-L' + $sdkLib), '-lXPLM_64', '-lws2_32')
        & $gpp @gArgs 2>&1 | Out-Null
    }
    & $gpp @gArgs 2>&1 | Out-Null
    if (Test-Path $xpl) {
        $kb = [Math]::Round((Get-Item $xpl).Length / 1KB)
        Write-Ok ('FlightPerf.xpl (' + $kb + ' KB)')
    } else {
        Write-Err2 '编译 FlightPerf.xpl 失败'
        exit 1
    }
} else {
    Write-Warn2 '未找到 C:\mingw64\bin\g++.exe,跳过插件构建'
}

# ---------------------------------------------------------------- 签名

# ---------------------------------------------------------------- 解除阻止
$blocked = 0
Get-ChildItem -LiteralPath $buildDir -Recurse -File -ErrorAction SilentlyContinue | ForEach-Object {
    $z = Get-Content -LiteralPath $_.FullName -Stream Zone.Identifier -ErrorAction SilentlyContinue
    if ($null -ne $z) { Unblock-File -LiteralPath $_.FullName -ErrorAction SilentlyContinue; $blocked++ }
}
if ($blocked -gt 0) { Write-Ok ('已解除 ' + $blocked + ' 个文件的下载标记') }

# ---------------------------------------------------------------- 打包
# 说明文件不再放进 build\app:安装程序拿 build\app 当载荷,
# 放进去会被装到用户机器上。说明只在免安装 zip 里单独加入。
$readmeSrc = Join-Path $root 'tools\使用说明.txt'

if ($Pack) {
    Write-Step '打包分发'
    if (-not (Test-Path -LiteralPath $distDir)) { New-Item -ItemType Directory -Path $distDir -Force | Out-Null }

    # ---- 安装程序(推荐的分发方式)----
    if (Test-Path -LiteralPath $setupProj) {
        Invoke-Build $setupProj 'FlightPerf.Setup (安装程序)'
        $setupExe = Join-Path $distDir 'FlightPerf-Setup.exe'
        if (Test-Path -LiteralPath $setupExe) {
            Unblock-File -LiteralPath $setupExe -ErrorAction SilentlyContinue
            $sizeKb = [Math]::Round((Get-Item -LiteralPath $setupExe).Length / 1KB)
            Write-Ok ('dist\FlightPerf-Setup.exe (' + $sizeKb + ' KB,安装包 - 推荐)')
        }
    } else {
        Write-Warn2 '未找到安装程序工程,跳过'
    }

    # ---- 免安装 zip(备选)----
    # .xpl 单独放在压缩包根目录,方便直接拖进 X-Plane;
    # 插件运行还需要的服务/内核/数据放在「X-Plane插件」文件夹里。
    $zip = Join-Path $distDir 'FlightPerf.zip'
    if (Test-Path -LiteralPath $zip) { Remove-Item -LiteralPath $zip -Force }
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [System.IO.Compression.ZipFile]::CreateFromDirectory(
        (Join-Path $buildDir 'app'), $zip,
        [System.IO.Compression.CompressionLevel]::Optimal, $false)

    $za = [System.IO.Compression.ZipFile]::Open($zip, [System.IO.Compression.ZipArchiveMode]::Update)
    try {
        $opt = [System.IO.Compression.CompressionLevel]::Optimal
        if (Test-Path -LiteralPath $readmeSrc) {
            [void][System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($za, $readmeSrc, '使用说明.txt', $opt)
        }

        # 插件本体:直接放在根目录
        $xpl = Join-Path $buildDir 'plugin\FlightPerf.xpl'
        if (Test-Path -LiteralPath $xpl) {
            [void][System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($za, $xpl, 'FlightPerf.xpl', $opt)
            Write-Ok '已加入 FlightPerf.xpl(压缩包根目录)'
        } else {
            Write-Warn2 '未找到 FlightPerf.xpl,压缩包里没有插件'
        }

        # 插件运行需要的配套文件
        $pairs = @(
            @((Join-Path $buildDir 'server\FlightPerf-Server.exe'), 'X-Plane插件/FlightPerf-Server.exe'),
            @((Join-Path $buildDir 'server\FlightPerf.Core.dll'),    'X-Plane插件/FlightPerf.Core.dll'),
            @((Join-Path $buildDir 'server\data\simspec.csv'),      'X-Plane插件/data/simspec.csv'),
            @((Join-Path $buildDir 'server\web\index.html'),        'X-Plane插件/web/index.html')
        )
        foreach ($pair in $pairs) {
            if (Test-Path -LiteralPath $pair[0]) {
                [void][System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($za, $pair[0], $pair[1], $opt)
            } else {
                Write-Warn2 ('缺少 ' + $pair[0])
            }
        }
        $pluginReadme = Join-Path $root 'tools\插件放置方法.txt'
        if (Test-Path -LiteralPath $pluginReadme) {
            [void][System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($za, $pluginReadme, 'X-Plane插件/放置方法.txt', $opt)
        }
    } finally { $za.Dispose() }

    $sizeMb = [Math]::Round((Get-Item -LiteralPath $zip).Length / 1MB, 2)
    Write-Ok ('dist\FlightPerf.zip (' + $sizeMb + ' MB,免安装 - 解压后首次运行可能被拦一次)')
}

# ---------------------------------------------------------------- 汇总
$appExe  = Join-Path $buildDir 'app\FlightPerf.exe'
$coreDll = Join-Path $buildDir 'lib\FlightPerf.Core.dll'
if (Test-Path -LiteralPath $appExe)  { Write-Ok ('主程序  : ' + $appExe) }
if (Test-Path -LiteralPath $coreDll) { Write-Ok ('计算内核: ' + $coreDll) }
if ($Test) {
    $testExe = Join-Path $buildDir 'tests\FlightPerf.Tests.exe'
    if (Test-Path -LiteralPath $testExe) { Write-Ok ('测试    : ' + $testExe) }
}

if (-not $testOk) {
    Write-Err2 '存在失败的测试,构建整体判定为不通过。'
    exit 1
}

if ($Run) {
    Write-Step '启动主程序'
    if (-not (Test-Path -LiteralPath $appExe)) { throw ('未找到主程序: ' + $appExe) }
    Start-Process -FilePath $appExe | Out-Null
    Write-Ok '已启动'
}

Write-Host ''
Write-Host '构建成功。' -ForegroundColor Green