# genmics.ps1 <out mics.txt> : builds mics.txt from the researched mics_a..d.tsv (brand, model, aliases, kind, sens_mVPa, phantom, use, source)
param([string]$out)
$sp = Split-Path $MyInvocation.MyCommand.Path
$rows = @()
foreach ($f in 'a','b','c','d') {
  $lines = [IO.File]::ReadAllLines("$sp\mics_$f.tsv", [Text.Encoding]::UTF8)
  foreach ($l in $lines[1..($lines.Count-1)]) {
    $c = $l.Split("`t"); if ($c.Count -lt 7 -or $c[1].Trim().Length -eq 0) { continue }
    $rows += [pscustomobject]@{ Brand=$c[0].Trim(); Model=$c[1].Trim(); Aliases=$c[2]; Kind=$c[3].Trim().ToLower(); Sens=$c[4].Trim(); Phantom=$c[5].Trim().ToLower(); Use=$c[6].Trim().ToLower(); Source=($(if ($c.Count -gt 7) { $c[7].Trim() } else { '' })) }
  }
}
# one row per brand + model
$rows = $rows | Group-Object { ($_.Brand + ' ' + $_.Model).ToLower() } | ForEach-Object { $_.Group[0] }

# typical level at a close (live) mic for its main use, dB SPL; the gain aims the mic's output at about -6 dBu, so peaks keep 15-20 dB of headroom
$spl = @{ vocal=108; speech=96; choir=88; kick=125; snare=118; tom=114; hihat=105; overhead=108; 'guitar cab'=118; 'bass cab'=115; brass=112; woodwind=102; strings=100; piano=102; percussion=110; ambience=90; instrument=104 }
$diGain = @{ keys=10; bass=18; 'acoustic guitar'=20; playback=8; laptop=8; generic=15 }
function Gain($r) {
  # a wireless head feeds its transmitter: the console sees the receiver output, like the wireless rule
  if ($r.Model -match 'capsule') { return 0 }
  if ($r.Kind -like 'di-*') { $g = $diGain[$r.Use]; if (-not $g) { $g = 15 }; return $g }
  $s = 0.0
  if (-not [double]::TryParse($r.Sens, [Globalization.NumberStyles]::Float, [Globalization.CultureInfo]::InvariantCulture, [ref]$s) -or $s -le 0) {
    switch ($r.Kind) { 'condenser' { return 20 } 'ribbon' { return 35 } default { return 30 } }
  }
  $p = $spl[$r.Use]; if (-not $p) { $p = 104 }
  $outDbu = 20 * [Math]::Log10($s / 1000) + 2.2 + ($p - 94)
  return [int][Math]::Max(0, [Math]::Min(60, [Math]::Round(-6 - $outDbu)))
}

# rider spelling -> pattern: tokens split at spaces, hyphens and letter/digit changes, joined by an optional space or hyphen
function Pat($alias) {
  $a = $alias.ToLowerInvariant().Trim() -replace '[^a-z0-9:\. -]', ''
  $toks = [regex]::Matches($a, '[a-z]+|[0-9]+|[:\.]') | ForEach-Object { [regex]::Escape($_.Value) }
  if (-not $toks) { return $null }
  return '\b' + ($toks -join '[ -]?') + '(?!\d)'
}

$models = @()
foreach ($r in $rows) {
  $als = $r.Aliases.Split(',') | ForEach-Object { $_.Trim() } | Where-Object { $_.Length -ge 2 }
  $models += [pscustomobject]@{ R=$r; Alias=@($als) }
}
# an alias two models share says nothing: drop it from both
$count = @{}
foreach ($m in $models) { foreach ($a in ($m.Alias | ForEach-Object { $_.ToLower() -replace '[ -]', '' } | Select-Object -Unique)) { $count[$a] = 1 + [int]$count[$a] } }
foreach ($m in $models) { $m.Alias = @($m.Alias | Where-Object { $count[($_.ToLower() -replace '[ -]', '')] -eq 1 }) }
# a bare number ("58", "421") only when nothing else uses that number
$models = $models | Where-Object { $_.Alias.Count -gt 0 }
foreach ($m in $models) { $m | Add-Member Pats (@($m.Alias | ForEach-Object { Pat $_ } | Where-Object { $_ } | Select-Object -Unique)) }

# order: if A's pattern matches B's spelling, B is the more specific mic and goes first (Beta 58A before SM58's "58")
$n = $models.Count
$after = @{}; for ($i = 0; $i -lt $n; $i++) { $after[$i] = New-Object System.Collections.Generic.List[int] }
$indeg = New-Object int[] $n
for ($i = 0; $i -lt $n; $i++) {
  $rx = New-Object regex (($models[$i].Pats -join '|'), 'IgnoreCase')
  for ($j = 0; $j -lt $n; $j++) {
    if ($i -eq $j) { continue }
    foreach ($a in $models[$j].Alias) { if ($rx.IsMatch($a.ToLowerInvariant())) { $after[$j].Add($i); $indeg[$i]++; break } }
  }
}
$order = New-Object System.Collections.Generic.List[int]
$ready = New-Object System.Collections.Generic.List[int]; for ($i = 0; $i -lt $n; $i++) { if ($indeg[$i] -eq 0) { $ready.Add($i) } }
while ($ready.Count -gt 0) { $i = $ready[0]; $ready.RemoveAt(0); $order.Add($i); foreach ($k in $after[$i]) { $indeg[$k]--; if ($indeg[$k] -eq 0) { $ready.Add($k) } } }
$cyc = 0; for ($i = 0; $i -lt $n; $i++) { if (-not $order.Contains($i)) { $order.Add($i); $cyc++ } }

$lines = @(
  '# MIC LIBRARY  -  matched against the "MIC" column (lower-case, accents removed). First match wins.',
  '# regex | analog gain dB (-20..+60) | 48V phantom (1/0) | description',
  '# Built from the makers'' published sensitivity (mV/Pa at 1 kHz). Gain = the level that puts the mic at about -6 dBu',
  '# for its usual close-miked source (vocal ~108 dB SPL, kick ~125, snare ~118, overheads ~108). A starting point: trim by ear.',
  '',
  '# talkback and wireless first: "SM58 talkback" / "SM58 wireless" are not the wired vocal mic',
  'sm58s|t\.bone|t ?bone|akg ?switch|\bswitch|tb ?mic|talk ?back | 25 | 0 | Dynamic Talkback Mic',
  '\bwireless|\bradio\b|\brf\b|\brx\b|receiver | 0 | 0 | Wireless receiver, line/mic-level out',
  '# bare numbers riders use for the classic Shure kick mics',
  '^b?91\b | 9 | 1 | Shure Beta 91A (boundary, kick)',
  '^b?52\b | 25 | 0 | Shure Beta 52A (dynamic, kick)',
  '')
foreach ($i in $order) {
  $m = $models[$i]; $r = $m.R
  $ph = if ($r.Phantom -eq 'yes' -and $r.Model -notmatch 'capsule') { 1 } else { 0 }
  $kind = switch -Wildcard ($r.Kind) { 'di-active' { 'active DI' } 'di-passive' { 'passive DI' } default { $r.Kind } }
  $desc = "$($r.Brand) $($r.Model) ($kind, $($r.Use))" -replace '\|', '/'
  $src = ($r.Source -split ' \| ')[0]
  $note = if ($r.Sens) { "$($r.Sens) mV/Pa" } elseif ($r.Kind -like 'di-*') { 'DI' } else { 'sensitivity not published: gain by type' }
  $lines += "# $note  $src"
  $lines += ('{0} | {1} | {2} | {3}' -f ($m.Pats -join '|'), (Gain $r), $ph, $desc)
}
$lines += ''
$lines += '# generic fallbacks: kept from the original library, after every named model'
$lines += 'dpa|d:vote                          | 25 | 1 | DPA clip-on condenser'
$lines += 'active ?di|adi                      | 15 | 1 | Active DI box'
$lines += '\bd\.? ?i\.?(?![a-z0-9])|\bdi ?box|passive ?di|radial | 15 | 1 | DI box (48V on: harmless for passive, needed for active)'
$lines += 'xlr|line|interface|playback|pc      | 0  | 0 | Line level source'
[IO.File]::WriteAllLines($out, $lines, (New-Object Text.UTF8Encoding($false)))
"models $n, cycles broken $cyc, rules written $($order.Count)"
