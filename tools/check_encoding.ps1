# 全库编码体检
#
# 检查项:
#   1. 所有 .ps1 必须有 UTF-8 BOM 且能通过 PowerShell 语法解析
#   2. 所有文本文件不得含 U+FFFD(替换符)或 GBK 误解码产生的典型乱码
#   3. 所有文本文件必须能被严格 UTF-8 解码(非法字节会抛异常)
$ErrorActionPreference = 'Stop'

$root = 'D:\k'
$utf8Strict = New-Object System.Text.UTF8Encoding($false, $true)   # throwOnInvalidBytes
$utf8NoBom  = New-Object System.Text.UTF8Encoding($false)

# GBK 误解码 UTF-8 后的典型产物
# 用码点构造,避免脚本自身含乱码字符
$codes = @(0xFFFD, 0x9225, 0x951B, 0x9286, 0x9428, 0x93C4, 0x6D93, 0x935C,
           0x6D63, 0x93B4, 0x7481, 0x7F01, 0x5BEE, 0x95FF, 0x934F)
$mojibake = @()
foreach ($c in $codes) { $mojibake += [string][char]$c }

$exts = @('.ps1', '.md', '.cs', '.xaml', '.cpp', '.h', '.html', '.xml', '.csv', '.txt', '.csproj', '.manifest', '.py', '.cmd', '.bat')
$skipDirs = @('build', 'dist', 'third', 'bin', 'obj')

$files = Get-ChildItem $root -Recurse -File -ErrorAction SilentlyContinue | Where-Object {
    $rel = $_.FullName.Substring($root.Length + 1)
    $inSkip = $false
    foreach ($d in $skipDirs) { if ($rel -like ($d + '\*')) { $inSkip = $true; break } }
    (-not $inSkip) -and ($exts -contains $_.Extension)
}

$badDecode = @()
$badChars  = @()
$noBom     = @()
$badSyntax = @()
$badAscii  = @()

foreach ($f in $files) {
    $bytes = [System.IO.File]::ReadAllBytes($f.FullName)
    $hasBom = ($bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF)

    # 5) 批处理文件必须是纯 ASCII:cmd.exe 按 OEM 代码页读文件,
    #    写成 UTF-8 的中文会被当成乱码,甚至被拆成命令去执行。
    if ($f.Extension -eq '.cmd' -or $f.Extension -eq '.bat') {
        $nonAscii = 0
        foreach ($x in $bytes) { if ($x -gt 0x7F) { $nonAscii++ } }
        if ($nonAscii -gt 0) {
            $badAscii += ("{0} ({1} 个非 ASCII 字节)" -f $f.FullName.Substring($root.Length + 1), $nonAscii)
        }
        continue
    }

    # 3) 严格 UTF-8 解码
    $text = $null
    try {
        $offset = if ($hasBom) { 3 } else { 0 }
        $text = $utf8Strict.GetString($bytes, $offset, $bytes.Length - $offset)
    } catch {
        $badDecode += $f.FullName.Substring($root.Length + 1)
        continue
    }

    # 2) 乱码字符
    $hits = 0
    foreach ($m in $mojibake) { $hits += ([regex]::Matches($text, [regex]::Escape([string]$m))).Count }
    if ($hits -gt 0) { $badChars += ("{0} ({1} 处)" -f $f.FullName.Substring($root.Length + 1), $hits) }

    # 1) .ps1 必须有 BOM 且语法正确
    if ($f.Extension -eq '.ps1') {
        if (-not $hasBom) { $noBom += $f.FullName.Substring($root.Length + 1) }
        $err = $null
        [System.Management.Automation.Language.Parser]::ParseFile($f.FullName, [ref]$null, [ref]$err) | Out-Null
        if ($err -and $err.Count -gt 0) {
            $badSyntax += ("{0} (L{1}: {2})" -f $f.FullName.Substring($root.Length + 1), $err[0].Extent.StartLineNumber, $err[0].Message)
        }
    }
}

Write-Host ("扫描文件数: {0}" -f $files.Count)
Write-Host ''

Write-Host '--- 1) .ps1 缺少 UTF-8 BOM ---'
if ($noBom.Count -eq 0) { Write-Host '  无' } else { $noBom | ForEach-Object { Write-Host ('  ' + $_) } }
Write-Host ''

Write-Host '--- 2) .ps1 语法错误 ---'
if ($badSyntax.Count -eq 0) { Write-Host '  无' } else { $badSyntax | ForEach-Object { Write-Host ('  ' + $_) } }
Write-Host ''

Write-Host '--- 3) 非法 UTF-8 字节(严格解码失败)---'
if ($badDecode.Count -eq 0) { Write-Host '  无' } else { $badDecode | ForEach-Object { Write-Host ('  ' + $_) } }
Write-Host ''

Write-Host '--- 4) 含替换符 / GBK 乱码 ---'
if ($badChars.Count -eq 0) { Write-Host '  无' } else { $badChars | ForEach-Object { Write-Host ('  ' + $_) } }
Write-Host ''

Write-Host '--- 5) 批处理文件不是纯 ASCII ---'
if ($badAscii.Count -eq 0) { Write-Host '  无' } else { $badAscii | ForEach-Object { Write-Host ('  ' + $_) } }
Write-Host ''

$total = $noBom.Count + $badSyntax.Count + $badDecode.Count + $badChars.Count + $badAscii.Count
if ($total -eq 0) {
    Write-Host '结论:全部干净' -ForegroundColor Green
    exit 0
}
Write-Host ("结论:发现 {0} 个问题" -f $total) -ForegroundColor Red
exit 1