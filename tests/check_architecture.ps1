$ErrorActionPreference = "Stop"
$beta = Split-Path -Parent $PSScriptRoot

Write-Host "=== 1. C# PARTIAL CLASS AUDIT ==="
$monoPath = Join-Path $beta "src\LeetifyStatsPC.cs"
if (Test-Path $monoPath) { throw "Monolithic src\LeetifyStatsPC.cs still exists!" }
$csFiles = Get-ChildItem (Join-Path $beta "src\Main") -Filter "*.cs" | Sort-Object Name
if ($csFiles.Count -lt 10) { throw "Expected >= 10 partial class files, found $($csFiles.Count)" }
$baseDeclCount = 0
foreach ($f in $csFiles) {
  $txt = [System.IO.File]::ReadAllText($f.FullName, [System.Text.Encoding]::UTF8)
  if ($txt -notmatch 'namespace LeetifyStatsPC') { throw "$($f.Name) missing namespace LeetifyStatsPC" }
  if ($txt -notmatch 'public partial class MainForm\b') { throw "$($f.Name) missing public partial class MainForm" }
  if ($txt -match 'public partial class MainForm\s*:\s*Form') { $baseDeclCount++ }
}
if ($baseDeclCount -ne 1) { throw "Expected exactly 1 ': Form' declaration across partials, got $baseDeclCount" }
Write-Host ("CS_PARTIALS_OK=" + $csFiles.Count + " (base ': Form' count=" + $baseDeclCount + ")")

Write-Host "=== 2. JS ES MODULE IMPORT & CYCLE AUDIT ==="
$dashDir = Join-Path $beta "dashboard"
$jsFiles = Get-ChildItem $dashDir -Recurse -Filter "*.js"
$graph = @{}
$exportedAll = New-Object System.Collections.Generic.HashSet[string]
$missingImports = @()

foreach ($jf in $jsFiles) {
  $rel = $jf.FullName.Substring($dashDir.Length + 1).Replace('\', '/')
  $txt = [System.IO.File]::ReadAllText($jf.FullName, [System.Text.Encoding]::UTF8)
  $graph[$rel] = New-Object System.Collections.Generic.List[string]

  foreach ($em in [regex]::Matches($txt, '(?m)^export\s+(?:async\s+)?(?:function|const|let|var)\s+(\w+)')) {
    [void]$exportedAll.Add($em.Groups[1].Value)
  }

  foreach ($im in [regex]::Matches($txt, '(?m)^import\s+[\s\S]*?\s+from\s+["'']([^"'']+)["'']\s*;')) {
    $spec = $im.Groups[1].Value
    $resolved = [System.IO.Path]::GetFullPath((Join-Path $jf.DirectoryName $spec))
    if (-not (Test-Path $resolved)) {
      $missingImports += "$rel -> $spec"
    } else {
      $tRel = $resolved.Substring($dashDir.Length + 1).Replace('\', '/')
      $graph[$rel].Add($tRel)
    }
  }
}

if ($missingImports.Count -gt 0) {
  $missingImports | ForEach-Object { Write-Host ("MISSING IMPORT: $_") }
  throw "Found $($missingImports.Count) unresolved ES module imports."
}
Write-Host ("JS_MODULES_OK=" + $jsFiles.Count + " | EXPORTS=" + $exportedAll.Count + " | MISSING_IMPORTS=0")

# DFS cycle detection
$color = @{} # 0=white, 1=gray, 2=black
$cycles = New-Object System.Collections.Generic.List[string]
function Visit([string]$u, [string[]]$stack) {
  $color[$u] = 1
  foreach ($v in $graph[$u]) {
    if ($color[$v] -eq 1) {
      $cycles.Add(($stack -join ' -> ') + ' -> ' + $v)
    } elseif (-not $color.ContainsKey($v) -or $color[$v] -eq 0) {
      Visit $v ($stack + $v)
    }
  }
  $color[$u] = 2
}
foreach ($node in $graph.Keys) {
  if (-not $color.ContainsKey($node) -or $color[$node] -eq 0) { Visit $node @($node) }
}
if ($cycles.Count -gt 0) {
  $cycles | ForEach-Object { Write-Host ("CYCLE: $_") }
  throw "Found $($cycles.Count) circular dependencies!"
}
Write-Host "CIRCULAR_DEPS=0"

Write-Host "=== 3. HTML INLINE HANDLER & STATIC AUDIT ==="
$html = [System.IO.File]::ReadAllText((Join-Path $beta "dashboard.html"), [System.Text.Encoding]::UTF8)
$styleMatches = [regex]::Matches($html, '(?s)<style[^>]*>(.*?)</style>')
foreach ($sm in $styleMatches) {
  $css = $sm.Groups[1].Value
  $diff = ([regex]::Matches($css, '\{')).Count - ([regex]::Matches($css, '\}')).Count
  if ($diff -ne 0) { throw "CSS brace mismatch: diff=$diff" }
}
$noScript = [regex]::Replace($html, '(?s)<script\b[^>]*>.*?</script>', '')
$noScriptNoStyle = [regex]::Replace($noScript, '(?s)<style\b[^>]*>.*?</style>', '')
$idCounts = @{}
foreach ($im in [regex]::Matches($noScriptNoStyle, '\bid="([^"]+)"')) {
  $k = $im.Groups[1].Value
  $idCounts[$k] = ($idCounts[$k] + 1)
}
$dupIds = $idCounts.GetEnumerator() | Where-Object { $_.Value -gt 1 }
if ($dupIds) {
  $dupIds | Format-Table -AutoSize
  throw "Duplicate static IDs found!"
}

$builtins = @("if","for","return","event","this","window","document","console","Boolean","Number","String","Math","Object","Array","parseInt","parseFloat","setTimeout","clearTimeout","JSON","localStorage","Date")
$missingHandlers = New-Object System.Collections.Generic.HashSet[string]
foreach ($hm in [regex]::Matches($noScriptNoStyle, '\bon(?:click|input|change|keydown|keyup|focus|blur|mouseenter|mouseleave|submit)="([^"]+)"')) {
  $expr = $hm.Groups[1].Value
  foreach ($fm in [regex]::Matches($expr, '\b([a-zA-Z_]\w*)\s*\(')) {
    $fn = $fm.Groups[1].Value
    if ($builtins -contains $fn) { continue }
    # Ignore method calls like .classList.toggle(...)
    if ($fm.Index -gt 0 -and $expr[$fm.Index - 1] -eq '.') { continue }
    if (-not $exportedAll.Contains($fn)) { [void]$missingHandlers.Add($fn) }
  }
}
if ($missingHandlers.Count -gt 0) {
  Write-Host ("MISSING INLINE HANDLERS: " + ($missingHandlers -join ', '))
  throw "Found missing inline handler exports!"
}
Write-Host "HTML_HANDLERS_OK (0 missing) | CSS_DIFF=0 | DUP_IDS=NONE"

# Check I18N.en CJK count inside dashboard-state.js
$stateJs = [System.IO.File]::ReadAllText((Join-Path $dashDir "core\dashboard-state.js"), [System.Text.Encoding]::UTF8)
$enMatch = [regex]::Match($stateJs, '(?s)\ben:\s*\{(.*?)\r?\n\s*\}\r?\n\};')
if ($enMatch.Success) {
  $cjkCnt = ([regex]::Matches($enMatch.Groups[1].Value, '[\u4e00-\u9fff]')).Count
  Write-Host ("I18N.en CJK count=" + $cjkCnt)
  if ($cjkCnt -ne 0) { throw "I18N.en contains $cjkCnt CJK characters!" }
} else {
  Write-Host "WARNING: I18N.en regex did not match; skipping CJK regex check."
}

Write-Host "ARCHITECTURE_AUDIT_PASSED=100%"
