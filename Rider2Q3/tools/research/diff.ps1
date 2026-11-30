param([string]$a, [string]$b, [int]$gap=8, [int]$max=200)
$x=[IO.File]::ReadAllBytes($a); $y=[IO.File]::ReadAllBytes($b)
"sizes: $($x.Length) vs $($y.Length)"
$n=[math]::Min($x.Length,$y.Length); $i=0; $count=0
while($i -lt $n -and $count -lt $max){
  if($x[$i] -ne $y[$i]){
    $s=$i; $last=$i
    while($i -lt $n -and ($i - $last) -le $gap){ if($x[$i] -ne $y[$i]){$last=$i}; $i++ }
    $len=$last-$s+1; $st=[math]::Max(0,$s-8)
    # skip OLE-date timestamps (double ~46000 days: ..-E6-40)
    $isDate=$false; for($k=$s; $k -le $last+7 -and $k -lt $n-1; $k++){ if($y[$k] -eq 0xE6 -and $y[$k+1] -eq 0x40){$isDate=$true} }
    if($isDate -and $len -le 6){ continue }
    "@{0,7} len {1,4}`n   A: {2}`n   B: {3}" -f $s,$len,[BitConverter]::ToString($x,$st,[math]::Min($len+16,64)),[BitConverter]::ToString($y,$st,[math]::Min($len+16,64))
    $count++
  } else { $i++ }
}
