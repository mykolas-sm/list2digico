# rawparam.ps1 <file> <namePattern> <section> <idHex> : raw u32 of a parameter in every block whose name matches (regex)
param([string]$File, [string]$Name, [int]$Section, [string]$Id)
$b = [IO.File]::ReadAllBytes($File); $id = [Convert]::ToUInt16($Id, 16)
for ($i = 0; $i + 62 -lt $b.Length; $i++) {
  if ($b[$i] -ne 0xDA -or $b[$i+1] -ne 0 -or $b[$i+2] -ne 0x3A -or $b[$i+3] -ne 0) { continue }
  $p = $i + 4; $sec = [BitConverter]::ToUInt32($b, $p); $nl = $b[$p+4]; if ($nl -gt 31) { continue }
  $nm = [Text.Encoding]::ASCII.GetString($b, $p+5, $nl); $cnt = [BitConverter]::ToUInt32($b, $p+44); $q = $p + 58
  if ($sec -eq $Section -and $nm -match $Name) {
    for ($k = 0; $k -lt $cnt; $k++) { $e = $q + 8*$k; if ([BitConverter]::ToUInt16($b,$e) -eq $id) { "{0,-14} .{1} = 0x{2:X8}" -f $nm, [BitConverter]::ToUInt16($b,$e+2), [BitConverter]::ToUInt32($b,$e+4) } }
  }
  $i = $q + 8*$cnt - 1
}
