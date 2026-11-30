param([string[]]$addrs, [string]$file, [int]$wait=1500, [string]$ip='192.168.1.193')
if ($file) { $addrs = Get-Content $file | Where-Object { $_ -and -not $_.StartsWith('#') } }
function Enc([string]$s){ $b=[Text.Encoding]::UTF8.GetBytes($s); $pad=4-($b.Length%4); return $b + (New-Object byte[] $pad) }
function Dec([byte[]]$d){
  $p=0
  $rs = { param($d,[ref]$p) $st=$p.Value; while($d[$p.Value] -ne 0){$p.Value++}; $s=[Text.Encoding]::UTF8.GetString($d,$st,$p.Value-$st); $p.Value = $st + ([math]::Floor(($p.Value-$st)/4)+1)*4; $s }
  $pr=[ref]0
  $addr = & $rs $d $pr
  if ($pr.Value -ge $d.Length) { return $addr }
  $tags = & $rs $d $pr
  $vals=@()
  foreach($t in $tags.ToCharArray() | Select-Object -Skip 1){
    $o=$pr.Value
    switch($t){
      'i' { $vals += [string]([int]$d[$o] -shl 24 -bor [int]$d[$o+1] -shl 16 -bor [int]$d[$o+2] -shl 8 -bor [int]$d[$o+3]); $pr.Value+=4 }
      'f' { $vals += ([BitConverter]::ToSingle([byte[]]@($d[$o+3],$d[$o+2],$d[$o+1],$d[$o]),0)).ToString('0.###'); $pr.Value+=4 }
      's' { $vals += '"' + (& $rs $d $pr) + '"' }
      default { $vals += "<$t>" }
    }
  }
  return "$addr $($vals -join ' ')"
}
$rx = New-Object Net.Sockets.UdpClient 8001
$rx.Client.ReceiveTimeout = 200
$tx = New-Object Net.Sockets.UdpClient
foreach($a in $addrs){
  $parts = $a -split ' ', 2
  $m = (Enc $parts[0])
  if ($parts.Count -gt 1) {
    $v = $parts[1]
    if ($v -match '^"(.*)"$') { $m += (Enc ',s') + (Enc $Matches[1]) }
    elseif ($v -match '^-?\d+$') { $b=[BitConverter]::GetBytes([int]$v); [Array]::Reverse($b); $m += (Enc ',i') + $b }
    else { $b=[BitConverter]::GetBytes([single]$v); [Array]::Reverse($b); $m += (Enc ',f') + $b }
  } else { $m += (Enc ',') }
  [void]$tx.Send($m,$m.Length,$ip,8000); Start-Sleep -Milliseconds 3
}
$end=(Get-Date).AddMilliseconds($wait); $seen=@{}
while((Get-Date) -lt $end){
  try { $ep=New-Object Net.IPEndPoint([Net.IPAddress]::Any,0); $d=$rx.Receive([ref]$ep); $line = Dec $d; if(-not $seen[$line]){ $seen[$line]=1; $line } } catch {}
}
$rx.Close(); $tx.Close()
