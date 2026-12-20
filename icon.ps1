Add-Type -AssemblyName System.Drawing
$stream=[IO.MemoryStream]::new()
$writer=[IO.BinaryWriter]::new($stream)
$sizes=@(16,32,48,64,128,256)
$writer.Write([uint16]0)
$writer.Write([uint16]1)
$writer.Write([uint16]$sizes.Count)
$start=6+16*$sizes.Count
$images=[Collections.Generic.List[byte[]]]::new()
foreach($n in $sizes){
 $b=[Drawing.Bitmap]::new($n,$n)
 $g=[Drawing.Graphics]::FromImage($b)
 $g.SmoothingMode='AntiAlias'
 $g.ScaleTransform($n/64,$n/64)
 $g.Clear([Drawing.Color]::FromArgb(25,31,39))
 $p=[Drawing.Pen]::new([Drawing.Color]::FromArgb(80,226,196),4)
 foreach($x in 9,55){foreach($y in 9,55){
  $g.DrawLine($p,$x,$y,$x,($y+[Math]::Sign(32-$y)*12))
  $g.DrawLine($p,$x,$y,($x+[Math]::Sign(32-$x)*12),$y)
 }}
 foreach($x in 20,27,37,44){$g.DrawLine($p,$x,20,$x,44)}
 $ms=[IO.MemoryStream]::new()
 $b.Save($ms,[Drawing.Imaging.ImageFormat]::Png)
 $images.Add($ms.ToArray())
 $writer.Write([byte]($n%256));$writer.Write([byte]($n%256));$writer.Write([uint16]0)
 $writer.Write([uint16]1);$writer.Write([uint16]32);$writer.Write([int]$ms.Length);$writer.Write([int]$start)
 $start+=$ms.Length
 $ms.Dispose();$p.Dispose();$g.Dispose();$b.Dispose()
}
foreach($bytes in $images){$writer.Write($bytes)}
[IO.File]::WriteAllBytes("$PSScriptRoot\ScanInsight.ico",$stream.ToArray())
$writer.Dispose();$stream.Dispose()
