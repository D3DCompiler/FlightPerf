# 按权威原始数据修正机型 XML 的重量与燃油上限
#
# 来源(均为官方文件,已归档在 docs\来源\):
#   [1] EASA TCDS EASA.A.064 Issue 12 (2013-09-12) —— 审定重量表、燃油容量表
#   [2] Airbus ACAP A319 (2025-07) / A320 (2022-03) / A321 (2024-06) —— 独立交叉验证
#
# 取值原则(用户要求"按真机数据设定上限"):取该型号所有重量变体中的**最大值**。
# 燃油密度按 TCDS 明确写明的 0,8 kg/liter(不是我原先估的 0.785)。
$ErrorActionPreference = 'Stop'
$enc = New-Object System.Text.UTF8Encoding($false)
$dir = 'D:\k\data\aircraft'

# ident -> @{ mtow; mlw; mzfw; fuelL(可用燃油升数); src }
$fix = @{
  'A319-112' = @{ mtow=76500; mlw=62500; mzfw=58500; fuelL=23859; src='EASA TCDS EASA.A.064 Iss.12 + Airbus ACAP A319 (2025-07)' }
  'A319-132' = @{ mtow=76500; mlw=62500; mzfw=58500; fuelL=23859; src='EASA TCDS EASA.A.064 Iss.12 + Airbus ACAP A319 (2025-07)' }
  'A320-214' = @{ mtow=78000; mlw=66000; mzfw=62500; fuelL=24209; src='EASA TCDS EASA.A.064 Iss.12 + Airbus ACAP A320 (2022-03)' }
  'A320-232' = @{ mtow=78000; mlw=66000; mzfw=62500; fuelL=24209; src='EASA TCDS EASA.A.064 Iss.12 + Airbus ACAP A320 (2022-03)' }
  'A321-211' = @{ mtow=93500; mlw=77800; mzfw=73800; fuelL=32287; src='EASA TCDS EASA.A.064 Iss.12 + Airbus ACAP A321 (2024-06)' }
  'A321-231' = @{ mtow=93500; mlw=77800; mzfw=73800; fuelL=32287; src='EASA TCDS EASA.A.064 Iss.12 + Airbus ACAP A321 (2024-06)' }
}

$n = 0
foreach ($id in $fix.Keys) {
  $f = Join-Path $dir ($id + '.xml')
  if (-not (Test-Path $f)) { Write-Host "  跳过(不存在): $id"; continue }
  $t = [System.IO.File]::ReadAllText($f, $enc)
  $v = $fix[$id]

  # 燃油密度按 TCDS 的 0,8 kg/liter
  $t = [regex]::Replace($t, 'fuelDensity="[^"]*"', 'fuelDensity="0.8"')

  # maxFuel = 可用燃油升数 × 0.8
  $fuelKg = [int][Math]::Round($v.fuelL * 0.8)
  $t = [regex]::Replace($t, '<Mass oew="([^"]*)" mtow="[^"]*" mlw="[^"]*" mzfw="[^"]*" maxFuel="[^"]*"',
        ('<Mass oew="$1" mtow="' + $v.mtow + '" mlw="' + $v.mlw + '" mzfw="' + $v.mzfw + '" maxFuel="' + $fuelKg + '"'))

  # 记录数据来源
  if ($t -match 'dataSource="[^"]*"') {
    $t = [regex]::Replace($t, 'dataSource="[^"]*"', ('dataSource="' + $v.src + '"'))
  } else {
    $t = [regex]::Replace($t, '(category="[^"]*")', ('$1 dataSource="' + $v.src + '"'), 1)
  }

  [System.IO.File]::WriteAllText($f, $t, $enc)
  Write-Host ("  {0}: MTOW {1:N0}  MLW {2:N0}  MZFW {3:N0}  燃油 {4:N0} kg ({5:N0} L × 0.8)" -f $id, $v.mtow, $v.mlw, $v.mzfw, $fuelKg, $v.fuelL)
  $n++
}
Write-Host "`n  已修正 $n 个机型"
