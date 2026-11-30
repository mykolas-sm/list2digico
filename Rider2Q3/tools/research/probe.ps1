param([int]$listen=8001, [int[]]$ports=@(8000,8001,9000,8080,2028,2029))
function Enc([string]$s){ $b=[Text.Encoding]::ASCII.GetBytes($s); $pad=4-($b.Length%4); return $b + (New-Object byte[] $pad) }
function Msg([string]$addr){ return (Enc $addr) + (Enc ',') }
$rx = New-Object Net.Sockets.UdpClient $listen
$rx.Client.ReceiveTimeout = 400
$tx = New-Object Net.Sockets.UdpClient
foreach($ip in '127.0.0.1','192.168.1.193'){
  foreach($p in $ports){
    foreach($a in '/Console/Name/?','/Console/Channels/?','/Input_Channels/1/Channel_Input/name/?'){
      $m = Msg $a; [void]$tx.Send($m,$m.Length,$ip,$p)
    }
  }
}
$end=(Get-Date).AddSeconds(3); $n=0
while((Get-Date) -lt $end){
  try { $ep=New-Object Net.IPEndPoint([Net.IPAddress]::Any,0); $d=$rx.Receive([ref]$ep); $n++; "from $ep : " + ([Text.Encoding]::ASCII.GetString($d) -replace '[^\x20-\x7e]','.') } catch {}
}
"received $n packets"
$rx.Close(); $tx.Close()
