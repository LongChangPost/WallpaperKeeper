using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Drawing.Imaging;

public class Art {
 public Graphics g;
 public bool dark;
 public int ink,muted,line,accent,surface,baseColor;
 public Art(Graphics canvas,bool night){
  g=canvas;dark=night;
  ink=night?0xF5F6FB:0x171923;muted=night?0xA2A6B4:0x646B7A;
  line=night?0x343640:0xE2E5EB;accent=night?0xA4B5FF:0x3459D6;
  surface=night?0x22242D:0xF3F5F9;baseColor=night?0x16171D:0xFFFFFF;
  g.SmoothingMode=SmoothingMode.AntiAlias;
  g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
  g.InterpolationMode=InterpolationMode.HighQualityBicubic;
 }
 public static Color C(int hex){return Color.FromArgb(hex>>16&255,hex>>8&255,hex&255);}
 public static GraphicsPath Shape(float x,float y,float w,float h,float r){
  GraphicsPath p=new GraphicsPath();
  if(r<=0){p.AddRectangle(new RectangleF(x,y,w,h));return p;}
  float d=2*r;
  p.AddArc(x,y,d,d,180,90);p.AddArc(x+w-d,y,d,d,270,90);p.AddArc(x+w-d,y+h-d,d,d,0,90);p.AddArc(x,y+h-d,d,d,90,90);p.CloseFigure();return p;
 }
 public void Box(int x,int y,int w,int h,int r,int fill,int stroke=-1){
  using(var b=new SolidBrush(C(fill)))using(var p=Shape(x,y,w,h,r)){
   g.FillPath(b,p);if(stroke!=-1)using(var pen=new Pen(C(stroke)))g.DrawPath(pen,p);
  }
 }
 public void Text(string s,int x,int y,int w,int h,float size,int col,bool strong=false,int align=0,string font="Microsoft YaHei UI"){
  using(var b=new SolidBrush(C(col)))using(var f=new Font(font,size,strong?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel))
  using(var format=new StringFormat{Alignment=(StringAlignment)align,LineAlignment=StringAlignment.Center,FormatFlags=StringFormatFlags.NoWrap,Trimming=StringTrimming.EllipsisCharacter}){
   g.DrawString(s,f,b,new RectangleF(x,y,w,h),format);
  }
 }
 public void Glyph(string ch,int x,int y,int size,int col){Text(ch,x-4,y-4,size+8,size+8,size,col,false,1,"Segoe Fluent Icons");}
 public void Logo(int left,int top,int s){
   var st=g.Save();g.TranslateTransform(left,top);
   g.ScaleTransform(s/16f,s/16f);
   g.SmoothingMode=SmoothingMode.None;
   string[] pat={
   "...##########...",
   "..#dddddddddd#..",
   ".#dddddddddddd#.",
   "#dddddddddyyydd#",
   "#ddddwdddyyyyyd#",
   "#dddwwwddyyyyyd#",
   "#ddwbbwwddyyydd#",
   "#dbbbbBBwdddgdd#",
   "#bbbbbbBBwdgggd#",
   "#bBBBBBBBBggGGG#",
   "#BBBBBBBBggGGGG#",
   "#BBgggggggGGGGG#",
   "#ggggggGGGGGGGG#",
   ".#GGGGGGGGGGGG#.",
   "..#GGGGGGGGGG#..",
   "...##########..."};
   var colors=new[]{0x0C1526,0x2267ED,0xEEF8FF,0x63CAFF,0x1241A0,0x57ED8A,0x00A572,0xFFDE36};
   for(int y=0;y<16;y++)for(int x=0;x<16;x++){
    int j="#dwbBgGy".IndexOf(pat[y][x]);if(j>=0)using(var pen=new SolidBrush(C(colors[j])))g.FillRectangle(pen,x,y,1,1);
   }
   g.Restore(st);
 }
 public void Photo(Image im,int x,int y,int w,int h,int r){
  var s=g.Save();
  using(var p=Shape(x,y,w,h,r)){
   g.SetClip(p,CombineMode.Intersect);
   if(im!=null){
    float z=Math.Max(w/(float)im.Width,h/(float)im.Height);
    g.DrawImage(im,x+(w-im.Width*z)/2,y+(h-im.Height*z)/2,im.Width*z,im.Height*z);
   }else Box(x,y,w,h,r,surface);
  }
  g.Restore(s);
 }
 public void Action(string icon,string label,int x,int y,int w,int h,int bg,int fg,int edge=-1){
  Box(x,y,w,h,10,bg,edge);
  int offset=(w-24-label.Length*15)/2;
  Glyph(icon,x+offset,y+h/2-8,16,fg);
  Text(label,x+offset+22,y,w-offset-20,h,14,fg,true);
 }
 public static void Export(string file){
  int[] sizes={16,20,24,32,40,48,64,96,128,256};
  using(var stream=new BinaryWriter(File.Create(file))){
   stream.Write((short)0);stream.Write((short)1);stream.Write((short)sizes.Length);
   int offset=6+16*sizes.Length;
   using(var data=new MemoryStream()){
    foreach(int n in sizes){
     long start=data.Position;
     using(var large=new Bitmap(n*4,n*4))using(var g=Graphics.FromImage(large))using(var img=new Bitmap(n,n))using(var outG=Graphics.FromImage(img)){
      new Art(g,false).Logo(0,0,4*n);
      outG.InterpolationMode=InterpolationMode.HighQualityBicubic;outG.PixelOffsetMode=PixelOffsetMode.HighQuality;
      outG.DrawImage(large,0,0,n,n);img.Save(data,ImageFormat.Png);
     }
     stream.Write((byte)n);stream.Write((byte)n);stream.Write((short)0);stream.Write((short)1);stream.Write((short)32);
     stream.Write((int)(data.Position-start));stream.Write(offset+(int)start);
    }
    stream.Write(data.ToArray());
   }
  }
 }
}


#if BRAND
public class ExportIcon {
 public static void Main(string[] args){Art.Export(args[0]);}
}
#endif
