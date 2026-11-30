# oscsave.ps1 <name> <osc commands...> : load C:\Projects\o_base.ses in Quantum3, send the OSC set commands
# ("addr value", floats as 1.0), then Save As C:\Projects\o_<name>.ses. Diff against o_control.ses.
param([string]$Name, [string[]]$Cmds)
$ctl = Join-Path $PSScriptRoot 'ctl.ps1'; $q = Join-Path $PSScriptRoot 'query.ps1'
Remove-Item Env:CTLPROC -ErrorAction SilentlyContinue
(Get-Item C:\Projects\o_base.ses).LastWriteTime = Get-Date
& $ctl frontw Master
& $ctl click 166 47; Start-Sleep 1; & $ctl click 167 145; Start-Sleep 2
& $ctl click 340 319; Start-Sleep 1; & $ctl click 1104 748; Start-Sleep 2; & $ctl click 616 514; Start-Sleep 14
if ($Cmds) { $null = & $q -addrs $Cmds -wait 800 }
Start-Sleep 2
& $ctl click 166 47; Start-Sleep 1; & $ctl click 167 179; Start-Sleep 2
& $ctl click 397 288; Start-Sleep 1; & $ctl key '{END}{BS 20}'; & $ctl type "o_$Name"; Start-Sleep 1
& $ctl click 999 400; Start-Sleep 1; & $ctl click 1104 761; Start-Sleep 6
if (Test-Path "C:\Projects\o_$Name.ses") { "saved o_$Name.ses" } else { "NOT SAVED o_$Name" }
