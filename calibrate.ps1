<#
.SYNOPSIS
    FlightPerf 机型数据自动标定。

.DESCRIPTION
    以公开性能数据为靶值,反复调用 FlightPerf.Tests.exe --retune 反解校准系数,
    并把结果写回 data\aircraft\*.xml,直到起飞距离 / 着陆距离 / 巡航耗油率
    三项都收敛到靶值附近。

    标定的三个自由度:
      Aero/@cd0Clean              巡航极曲线零升阻力 -> 命中公开巡航耗油率
      Takeoff/@groundRollFactor   起飞地面段系数     -> 命中公开起飞距离
      Takeoff/@airDistanceFactor  起飞空中段系数     -> 与地面段同步
      Landing/@groundRollFactor   着陆地面段系数     -> 命中审定着陆距离

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File .\calibrate.ps1
#>
[CmdletBinding()]
param(
    [int]$Iterations = 4,
    [switch]$ShowTable
)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
if (-not $root) { $root = Split-Path -Parent $MyInvocation.MyCommand.Definition }

$msbuild = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\MSBuild.exe'
$coreProj = Join-Path $root 'src\FlightPerf.Core\FlightPerf.Core.csproj'
$testProj = Join-Path $root 'tests\FlightPerf.Tests\FlightPerf.Tests.csproj'
$testExe = Join-Path $root 'build\tests\FlightPerf.Tests.exe'
$dataDir = Join-Path $root 'data\aircraft'
$utf8 = New-Object System.Text.UTF8Encoding($false)

function Build-All {
    foreach ($p in @($coreProj, $testProj)) {
        $out = & $msbuild $p '/p:Configuration=Release' '/nologo' '/v:minimal' '/nodeReuse:false' 2>&1
        if ($LASTEXITCODE -ne 0) {
            $out | Where-Object { $_ -match 'error' } | Select-Object -First 12 | ForEach-Object { Write-Host $_ }
            throw ('构建失败: ' + $p)
        }
    }
}

function Set-Attribute([string]$text, [string]$element, [string]$attr, [string]$value) {
    $pattern = '(<' + $element + '\b[^>]*?)\b' + $attr + '="[^"]*"'
    $rx = New-Object System.Text.RegularExpressions.Regex($pattern)
    if (-not $rx.IsMatch($text)) {
        $pattern2 = '(<' + $element + '\b[^>]*?)(/?>)'
        $rx2 = New-Object System.Text.RegularExpressions.Regex($pattern2)
        return $rx2.Replace($text, ('${1}' + $attr + '="' + $value + '" ${2}'), 1)
    }
    return $rx.Replace($text, ('${1}' + $attr + '="' + $value + '"'), 1)
}

Write-Host ''
Write-Host '  FlightPerf 机型数据自动标定' -ForegroundColor White
Write-Host ('  迭代轮数: ' + $Iterations)

for ($iter = 1; $iter -le $Iterations; $iter++) {
    Write-Host ''
    Write-Host ('=== 第 ' + $iter + ' 轮 ' + ('=' * 48)) -ForegroundColor Cyan

    Build-All
    $lines = & $testExe --retune 2>&1
    if ($ShowTable -or $iter -eq $Iterations) {
        $lines | Where-Object { $_ -notmatch '^RETUNE\|' } | ForEach-Object { Write-Host $_ }
    }

    $rec = @{}
    foreach ($l in $lines) {
        $s = [string]$l
        if ($s -match '^RETUNE\|([A-Za-z0-9]+)\|([^|]+)\|(.+)$') {
            $rec[$Matches[1] + '|' + $Matches[2].Trim()] = $Matches[3].Trim()
        }
    }
    if ($rec.Count -eq 0) { throw '未从 retune 输出中解析到任何建议值。' }

    $changed = 0
    foreach ($f in Get-ChildItem -LiteralPath $dataDir -Filter '*.xml') {
        $ident = $f.BaseName
        $t = [System.IO.File]::ReadAllText($f.FullName, $utf8)
        $orig = $t

        if ($rec.ContainsKey('cd0|' + $ident)) {
            $t = Set-Attribute $t 'Aero' 'cd0Clean' $rec['cd0|' + $ident]
        }
        if ($rec.ContainsKey('toFactor|' + $ident)) {
            $v = $rec['toFactor|' + $ident]
            $t = Set-Attribute $t 'Takeoff' 'groundRollFactor' $v
            $t = Set-Attribute $t 'Takeoff' 'airDistanceFactor' $v
        }
        if ($rec.ContainsKey('ldgGround|' + $ident)) {
            $t = Set-Attribute $t 'Landing' 'groundRollFactor' $rec['ldgGround|' + $ident]
        }

        if ($t -ne $orig) {
            [System.IO.File]::WriteAllText($f.FullName, $t, $utf8)
            $changed++
        }
    }
    Write-Host ('  已更新 ' + $changed + ' 个数据文件')
}

Write-Host ''
Write-Host '=== 标定后核验 ===' -ForegroundColor Cyan
Build-All
& $testExe --calibrate 2>&1 | ForEach-Object { Write-Host $_ }
Write-Host ''
