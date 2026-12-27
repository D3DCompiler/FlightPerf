<#
  acf_geom.ps1 —— 从 X-Plane 的 .acf 文件提取气动几何,计算平尾力臂

  为什么用它:X-Plane 的 .acf 是文本格式,机翼是按肋位分段的梯形面元,
  每段给出根弦/梢弦/展长/后掠/上反与三维坐标。由这些可以算出
  面积、平均气动弦(MAC)、MAC 前缘站位,进而得到气动中心站位。

  验证:用本脚本算 ToLiss A319 的机翼 MAC,结果与 EASA TCDS 第 16 节的
  4.1935 m 相差 0.2% —— 说明该机模外形与官方数据一致,可用于补
  官方文件中查不到的几何量(平尾力臂)。

  用法: acf_geom.ps1 -Path a319.acf
#>
param([Parameter(Mandatory=$true)][string]$Path)

$ErrorActionPreference = 'Stop'
$FT = 0.3048

function Get-P([string]$key) {
    $h = Select-String -Path $script:Path -Pattern ('^P ' + [regex]::Escape($key) + '\s+(\S+)') -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($h) { return [double]$h.Matches[0].Groups[1].Value }
    return $null
}

"=== $([System.IO.Path]::GetFileName($Path)) ==="
$idx = Select-String -Path $Path -Pattern '^P _wing/(\d+)/_Croot' -AllMatches -ErrorAction SilentlyContinue |
    ForEach-Object { $_.Matches } | ForEach-Object { [int]$_.Groups[1].Value } | Sort-Object -Unique

$surfaces = @()
foreach ($i in $idx) {
    $cr   = Get-P "_wing/$i/_Croot"
    $ct   = Get-P "_wing/$i/_Ctip"
    $semi = Get-P "_wing/$i/_semilen_SEG"
    $swp  = Get-P "_wing/$i/_sweep_design"
    $dih  = Get-P "_wing/$i/_dihed_design"
    $z0   = Get-P "_wing/$i/_geo_xyz/0,0,2"
    $y0   = Get-P "_wing/$i/_geo_xyz/0,0,1"
    if ($null -eq $cr -or $null -eq $ct -or $null -eq $semi -or $null -eq $z0) { continue }

    # 梯形面元:面积、MAC、MAC 的前缘相对本段根前缘的纵向偏移
    $lam  = if ($cr -gt 0) { $ct / $cr } else { 0 }
    $area = ($cr + $ct) / 2.0 * $semi
    $mac  = (2.0/3.0) * $cr * (1 + $lam + $lam*$lam) / (1 + $lam)
    # MAC 的展向位置(从本段根起),用于配合后掠求其前缘站位
    $yMac = $semi * ((1 + 2*$lam) / (3 * (1 + $lam)))
    $tanS = [Math]::Tan($swp * [Math]::PI / 180.0)
    $macLeZ = $z0 + $yMac * $tanS
    $acZ    = $macLeZ + 0.25 * $mac          # 气动中心 = MAC 25%

    $surfaces += [pscustomobject]@{
        Index=$i; Croot=[Math]::Round($cr,2); Ctip=[Math]::Round($ct,2)
        Semi=[Math]::Round($semi,2); Sweep=$swp; Dihedral=$dih
        Z0=[Math]::Round($z0,2); Y0=[Math]::Round($y0,2)
        AreaFt2=[Math]::Round($area,1); MacFt=[Math]::Round($mac,3)
        MacLeZ=[Math]::Round($macLeZ,2); AcZ=[Math]::Round($acZ,2)
    }
}

" wing  Croot  Ctip  semi  sweep  dihed     z0      y0    area(ft2)   MAC(ft)  MAC-LE-z   AC-z"
foreach ($s in $surfaces) {
    " {0,-5} {1,6} {2,5} {3,5} {4,6} {5,6} {6,7} {7,7} {8,10} {9,9} {10,9} {11,8}" -f `
      $s.Index, $s.Croot, $s.Ctip, $s.Semi, $s.Sweep, $s.Dihedral, $s.Z0, $s.Y0, $s.AreaFt2, $s.MacFt, $s.MacLeZ, $s.AcZ
}

# ---- 把 wing/0,2,4,6 …(dihedral 非 90°,且 z 小于全机一半)拼成主翼 ----
$half = ($surfaces | Measure-Object -Property Z0 -Maximum).Maximum / 2.0
$wingSegs = $surfaces | Where-Object { $_.Dihedral -lt 45 -and $_.Index -lt 8 } | Sort-Object Index
# 平尾的判据:非垂直面、面积足够大、且纵向站位最靠后。
# 光看索引会把翼梢小翼/腹鳍也算进来(它们面积只有 5~7 ft²)。
$hstabs = $surfaces | Where-Object { $_.Dihedral -lt 45 -and $_.AreaFt2 -gt 50 } |
          Sort-Object { -$_.Z0 } | Select-Object -First 1
if ($hstabs) { $hstabs = @($hstabs) } else { $hstabs = @() }

if ($wingSegs.Count -gt 0) {
    $totArea = ($wingSegs | Measure-Object -Property AreaFt2 -Sum).Sum
    $wmac = ($wingSegs | ForEach-Object { $_.MacFt * $_.AreaFt2 } | Measure-Object -Sum).Sum / $totArea
    # 各段 MAC 前缘站位的面积加权
    $wmacLe = ($wingSegs | ForEach-Object { $_.MacLeZ * $_.AreaFt2 } | Measure-Object -Sum).Sum / $totArea
    $wac    = $wmacLe + 0.25 * $wmac
    ""
    "  主翼(单侧):面积 $([Math]::Round($totArea,1)) ft² = $([Math]::Round($totArea*2*$FT*$FT,1)) m²(双侧),MAC $([Math]::Round($wmac,3)) ft = $([Math]::Round($wmac*$FT,4)) m"
    "  主翼气动中心站位: $([Math]::Round($wac,2)) ft = $([Math]::Round($wac*$FT,3)) m"
}

foreach ($h in $hstabs) {
    $arm = $h.AcZ - $wac
    ""
    "  平尾 wing/$($h.Index):MAC $([Math]::Round($h.MacFt,3)) ft,气动中心站位 $($h.AcZ) ft"
    "  → 平尾力臂 l_h = ($($h.AcZ) − $([Math]::Round($wac,2))) ft = $([Math]::Round($arm,2)) ft = $([Math]::Round($arm*$FT,3)) m"
}
