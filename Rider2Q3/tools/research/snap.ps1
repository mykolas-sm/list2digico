# Wait for Quantum3's next autosave of _session.ses and copy it to $out
param([string]$out, [int]$timeout=150)
$f='C:\Quantum3\_session.ses'
$t0=(Get-Item $f).LastWriteTime
$end=(Get-Date).AddSeconds($timeout)
while((Get-Date) -lt $end){
  Start-Sleep -Milliseconds 500
  $t=(Get-Item $f).LastWriteTime
  if($t -gt $t0){ Start-Sleep -Milliseconds 1500; Copy-Item $f $out -Force; "saved $out at $t size $((Get-Item $out).Length)"; return }
}
"TIMEOUT (no autosave - session maybe unmodified)"
