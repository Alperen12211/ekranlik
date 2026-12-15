$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$source = @'
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
public static class EkranlikLogo {
  static Color C(string s) { return ColorTranslator.FromHtml(s); }
  static GraphicsPath Round(float x,float y,float w,float h,float r) {
    var p=new GraphicsPath(); float d=r*2;
    p.AddArc(x,y,d,d,180,90); p.AddArc(x+w-d,y,d,d,270,90);
    p.AddArc(x+w-d,y+h-d,d,d,0,90); p.AddArc(x,y+h-d,d,d,90,90); p.CloseFigure(); return p;
  }
  static void FillRound(Graphics g,Brush b,float x,float y,float w,float h,float r) { using(var p=Round(x,y,w,h,r))g.FillPath(b,p); }
  public static void Draw(string file,int size) {
    using(var bmp=new Bitmap(size,size,PixelFormat.Format32bppArgb)) using(var g=Graphics.FromImage(bmp)) {
      g.SmoothingMode=SmoothingMode.AntiAlias; g.InterpolationMode=InterpolationMode.HighQualityBicubic; g.PixelOffsetMode=PixelOffsetMode.HighQuality;
      g.ScaleTransform(size/512f,size/512f);
      using(var baseBrush=new LinearGradientBrush(new Point(0,0),new Point(512,512),C("#263865"),C("#111827"))) FillRound(g,baseBrush,12,12,488,488,124);
      using(var orbit=new Pen(Color.FromArgb(38,154,175,255),4)) g.DrawEllipse(orbit,50,57,112,112);
      using(var glow=new SolidBrush(Color.FromArgb(22,140,163,255)))g.FillEllipse(glow,32,39,148,148);
      using(var shadow=new SolidBrush(Color.FromArgb(75,0,5,18)))FillRound(g,shadow,84,75,344,365,30);
      FillRound(g,new SolidBrush(C("#F2F5FF")),72,58,344,365,30);
      using(var top=new SolidBrush(C("#DDE5F7"))) { using(var p=Round(72,58,344,62,30))g.FillPath(top,p); g.FillRectangle(top,72,89,344,31); }
      foreach(var dot in new[]{"#6A7CAB","#8CA3D7","#B2C1E3"}) { using(var b=new SolidBrush(C(dot)))g.FillEllipse(b,94+(Array.IndexOf(new[]{"#6A7CAB","#8CA3D7","#B2C1E3"},dot)*23),87,14,14); }
      using(var screen=new LinearGradientBrush(new Point(100,140),new Point(390,325),C("#145C83"),C("#45C8BF")))FillRound(g,screen,98,145,292,180,18);
      using(var sun=new SolidBrush(C("#FFD987")))g.FillEllipse(sun,307,166,48,48);
      using(var ridge=new SolidBrush(C("#3467AD"))) { var pts=new[]{new PointF(98,291),new PointF(174,214),new PointF(222,256),new PointF(267,202),new PointF(390,311),new PointF(390,325),new PointF(98,325)};g.FillPolygon(ridge,pts); }
      using(var ridge=new SolidBrush(C("#203B78"))) { var pts=new[]{new PointF(98,278),new PointF(161,236),new PointF(209,278),new PointF(274,229),new PointF(390,299),new PointF(390,325),new PointF(98,325)};g.FillPolygon(ridge,pts); }
      using(var line=new SolidBrush(C("#9AA8C7")))FillRound(g,line,102,347,181,11,6);
      using(var line=new SolidBrush(C("#C0C9DD")))FillRound(g,line,102,370,135,11,6);
      using(var handle=new Pen(C("#9BEAFF"),29)){handle.StartCap=LineCap.Round;handle.EndCap=LineCap.Round;g.DrawLine(handle,368,372,439,442);}
      using(var ring=new SolidBrush(C("#F5F7FF")))g.FillEllipse(ring,272,275,136,136);
      using(var glass=new LinearGradientBrush(new Point(291,292),new Point(390,392),C("#4ACBFF"),C("#5267F4")))g.FillEllipse(glass,291,294,98,98);
      using(var shine=new Pen(Color.FromArgb(220,221,247,255),9)){shine.StartCap=LineCap.Round;shine.EndCap=LineCap.Round;g.DrawArc(shine,307,306,68,68,202,65);}
      using(var glint=new SolidBrush(Color.FromArgb(220,230,251,255)))g.FillEllipse(glint,352,350,10,10);
      bmp.Save(file,ImageFormat.Png);
    }
  }
}
'@
Add-Type -TypeDefinition $source -ReferencedAssemblies System.Drawing
$root = Split-Path -Parent $PSScriptRoot
$assets = $PSScriptRoot
[EkranlikLogo]::Draw((Join-Path $assets 'EkranlikLogo.png'), 512)
$sizes = @(16,24,32,48,64,128,256)
$pngs = foreach($size in $sizes){$tmp=Join-Path $env:TEMP "ekranlik-$size.png";[EkranlikLogo]::Draw($tmp,$size);,[IO.File]::ReadAllBytes($tmp)}
$icoPath=Join-Path $assets 'Ekranlik.ico'
$stream=[IO.File]::Create($icoPath);$writer=[IO.BinaryWriter]::new($stream)
$writer.Write([UInt16]0);$writer.Write([UInt16]1);$writer.Write([UInt16]$sizes.Count)
$offset=6+16*$sizes.Count
for($i=0;$i -lt $sizes.Count;$i++){$s=$sizes[$i];$w=if($s -eq 256){[byte]0}else{[byte]$s};$writer.Write($w);$writer.Write($w);$writer.Write([byte]0);$writer.Write([byte]0);$writer.Write([UInt16]1);$writer.Write([UInt16]32);$writer.Write([UInt32]$pngs[$i].Length);$writer.Write([UInt32]$offset);$offset+=$pngs[$i].Length}
foreach($png in $pngs){$writer.Write($png)}
$writer.Dispose();$stream.Dispose()
Remove-Item (Join-Path $env:TEMP 'ekranlik-*.png') -Force -ErrorAction SilentlyContinue
Write-Output "Logo oluşturuldu: $icoPath"
