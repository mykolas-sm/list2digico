# optrun.ps1 <name> "x,y;x,y;..."  : load C:\Projects\o_base.ses in Quantum3, open Session Structure,
# click the given keys (dialog-crop coordinates: screen = crop + (320,240)), Restructure, save as C:\Projects\o_<name>.ses.
param([string]$Name, [string]$Clicks = "")
$ctl = Join-Path $PSScriptRoot 'ctl.ps1'
Remove-Item Env:CTLPROC -ErrorAction SilentlyContinue
(Get-Item C:\Projects\o_base.ses).LastWriteTime = Get-Date
& $ctl frontw Master
& $ctl click 166 47; Start-Sleep 1; & $ctl click 167 145; Start-Sleep 2
& $ctl click 340 319; Start-Sleep 1; & $ctl click 1104 748; Start-Sleep 2; & $ctl click 616 514; Start-Sleep 14
& $ctl click 166 47; Start-Sleep 1; & $ctl click 167 112; Start-Sleep 2
foreach ($c in ($Clicks -split ';' | Where-Object { $_ })) { $x, $y = $c.Split(','); & $ctl click ([int]$x + 320) ([int]$y + 240); Start-Sleep -Milliseconds 600 }
& $ctl shot "C:\Projects\o_$Name.png"
& $ctl click 911 763; Start-Sleep 10
& $ctl click 741 426; Start-Sleep 1
& $ctl click 397 288; Start-Sleep 1; & $ctl key '{END}{BS 20}'; & $ctl type "o_$Name"; Start-Sleep 1
& $ctl click 999 400; Start-Sleep 1; & $ctl click 1104 761; Start-Sleep 6
if (Test-Path "C:\Projects\o_$Name.ses") { "saved o_$Name.ses" } else { "NOT SAVED o_$Name" }
