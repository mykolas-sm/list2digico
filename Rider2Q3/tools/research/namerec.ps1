# namerec.ps1 <file> <nameRegex> : hex of every 125-byte name-table record (CB 00 79 00) whose name matches
param([string]$File, [string]$Name)
$b = [IO.File]::ReadAllBytes($File)
for ($i = 0; $i + 125 -le $b.Length; $i++) {
  if ($b[$i] -ne 0xCB -or $b[$i+1] -ne 0 -or $b[$i+2] -ne 0x79 -or $b[$i+3] -ne 0) { continue }
  $len = $b[$i + 8]; if ($len -gt 31) { continue }
  $n = [Text.Encoding]::ASCII.GetString($b, $i + 9, $len)
  if ($n -notmatch $Name) { continue }
  $hex = ($b[$i..($i+124)] | ForEach-Object { $_.ToString('X2') }) -join ''
  "{0,-12} @{1} {2}" -f $n, $i, ($hex.Substring(8, 8) + ' ' + $hex.Substring(80))
}
