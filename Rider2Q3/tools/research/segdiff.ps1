# segdiff A B aStart aLen bStart bLen : byte diff of two regions (common prefix/suffix for different lengths)
param([string]$A,[string]$B,[int]$as,[int]$al,[int]$bs,[int]$bl,[int]$ctx=24,[int]$max=40)
$x=[IO.File]::ReadAllBytes($A); $y=[IO.File]::ReadAllBytes($B)
if($al -eq $bl){
  $n=0; $i=0
  while($i -lt $al -and $n -lt $max){
    if($x[$as+$i] -ne $y[$bs+$i]){ $s=$i; while($i -lt $al -and ($x[$as+$i] -ne $y[$bs+$i] -or ($i+1 -lt $al -and $x[$as+$i+1] -ne $y[$bs+$i+1]))){$i++}
      $st=[math]::Max(0,$s-8); $l=[math]::Min($i-$st+8,64)
      "rel {0,6} (A@{1})`n  A: {2}`n  B: {3}" -f $s,($as+$s),[BitConverter]::ToString($x,$as+$st,$l),[BitConverter]::ToString($y,$bs+$st,$l); $n++ }
    $i++
  }
} else {
  $p=0; while($p -lt [math]::Min($al,$bl) -and $x[$as+$p] -eq $y[$bs+$p]){$p++}
  $q=0; while($q -lt [math]::Min($al,$bl)-$p -and $x[$as+$al-1-$q] -eq $y[$bs+$bl-1-$q]){$q++}
  "common prefix $p, common suffix $q; A middle $($al-$p-$q) bytes, B middle $($bl-$p-$q) bytes"
  "A ctx before: " + [BitConverter]::ToString($x,$as+[math]::Max(0,$p-$ctx),[math]::Min($ctx,$p))
  "A middle    : " + $(if($al-$p-$q -gt 0){[BitConverter]::ToString($x,$as+$p,[math]::Min($al-$p-$q,400))}else{''})
  "B middle    : " + $(if($bl-$p-$q -gt 0){[BitConverter]::ToString($y,$bs+$p,[math]::Min($bl-$p-$q,400))}else{''})
}
