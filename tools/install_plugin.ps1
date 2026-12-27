# 把 FlightPerf 装进 X-Plane
#
# 部署内容:
#   <插件目录>\win_x64\FlightPerf.xpl   自绘面板插件(从 Plugins 菜单打开)
#   <插件目录>\FlightPerf-Server.exe    本机计算服务(插件负责启停)
#   <插件目录>\FlightPerf.Core.dll      计算内核(与桌面版同一份)
#   <插件目录>\web\                     网页版(可选,用浏览器看)
#
# 注意:本脚本**不再修改 avitab-browser 的首页**。FlightPerf 有自己的面板入口,
# 不依赖 AviTab,也不依赖 CEF。如果旧版本改过 avitab-browser 的 config.ini,
# 这里会从备份恢复。
$ErrorActionPreference = 'Stop'

$xp      = 'D:\steam\steamapps\common\X-Plane 12'
$plugins = Join-Path $xp 'Resources\plugins'
$dest    = Join-Path $plugins 'FlightPerf'
$src     = 'D:\k\build\server'
$xplSrc  = 'D:\k\build\plugin\FlightPerf.xpl'

if (-not (Test-Path $plugins)) { throw "未找到 X-Plane 插件目录:$plugins" }

# ---- 1) 部署 ----
if (Test-Path $dest) { Remove-Item $dest -Recurse -Force }
New-Item -ItemType Directory -Path $dest -Force | Out-Null
Copy-Item (Join-Path $src 'FlightPerf-Server.exe') $dest -Force
Copy-Item (Join-Path $src 'FlightPerf.Core.dll') $dest -Force -ErrorAction SilentlyContinue
if (Test-Path (Join-Path $src 'web')) { Copy-Item (Join-Path $src 'web') $dest -Recurse -Force }
if (Test-Path (Join-Path $src 'data')) { Copy-Item (Join-Path $src 'data') $dest -Recurse -Force }
Set-Content -Path (Join-Path $dest 'xplane_path.txt') -Value $xp -Encoding UTF8

if (Test-Path $xplSrc) {
    New-Item -ItemType Directory -Path (Join-Path $dest 'win_x64') -Force | Out-Null
    Copy-Item $xplSrc (Join-Path $dest 'win_x64\FlightPerf.xpl') -Force
    Write-Host ('已部署插件 win_x64\FlightPerf.xpl (' + [Math]::Round((Get-Item $xplSrc).Length/1KB) + ' KB)')
} else {
    throw '未找到 FlightPerf.xpl,先运行 build.ps1 或 tools\build_plugin.ps1'
}
Write-Host "已部署到 $dest"

# ---- 2) 恢复 avitab-browser 的首页(旧版本改过)----
$cfg = Join-Path $plugins 'avitab-browser\config.ini'
$bak = $cfg + '.flightperf.bak'
if ((Test-Path $cfg) -and (Test-Path $bak)) {
    Copy-Item $bak $cfg -Force
    Remove-Item $bak -Force
    Write-Host '已把 avitab-browser 的 config.ini 恢复原状'
} elseif (Test-Path $cfg) {
    $lines = Get-Content $cfg -Encoding UTF8
    $changed = $false
    for ($i = 0; $i -lt $lines.Count; $i++) {
        if ($lines[$i] -match '^\s*homepage\s*=\s*http://127\.0\.0\.1:8731') {
            $lines[$i] = 'homepage=https://www.google.com'
            $changed = $true
        }
    }
    if ($changed) {
        Set-Content -Path $cfg -Value $lines -Encoding UTF8
        Write-Host '已把 avitab-browser 的首页改回默认'
    }
}

# ---- 3) 清掉旧的常驻自启(不再需要)----
$startup = [Environment]::GetFolderPath('Startup')
$lnk = Join-Path $startup 'FlightPerf 服务.lnk'
if (Test-Path $lnk) { Remove-Item $lnk -Force; Write-Host '已移除遗留的开机自启快捷方式' }

# ---- 4) 停掉可能残留的服务进程 ----
Get-Process -Name 'FlightPerf-Server' -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue

Write-Host ''
Write-Host '安装完成。'
Write-Host '  启动 X-Plane 后,插件会自动拉起本机服务。'
Write-Host '  打开面板:X-Plane 菜单 Plugins -> FlightPerf -> 打开计算面板'
Write-Host '  也可以给它绑一个快捷键:设置 -> 键盘 -> FlightPerf/toggle_panel'
Write-Host '  不再需要 AviTab,也不再需要 avitab-browser。'
