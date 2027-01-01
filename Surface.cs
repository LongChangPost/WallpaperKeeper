using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
public partial class Surface:Art{
 public Surface(Graphics g,bool night):base(g,night){}
 public void Draw(Image photo,string title,string tags,string summary,int likes,int fresh,bool local,bool online,bool liked,bool less,bool cinema,string hint,bool preview=true,string credit=""){
  g.Clear(C(baseColor));
  Logo(30,18,36);
  Text("拾景",74,13,75,44,22,ink,true);
  Text("Wallpaper Keeper",137,16,208,42,15,muted,false,0,"Segoe UI");
  if(preview){
   Glyph("\uE72B",302,28,15,muted);
   Text("返回当前桌面",323,15,135,42,13,muted);
  }
  Glyph("\uEB9F",648,28,17,muted);
  Text("打开图片",671,14,99,44,14,ink);
  Glyph(dark?"\uE706":"\uE708",810,27,18,muted);
  Glyph(cinema?"\uE713":"\uE740",862,27,18,muted);
  Action("\uE8B7","全部壁纸",909,16,129,40,surface,ink);
  if(cinema){
   Photo(photo,28,73,1012,554,16);
   using(var p=Shape(28,73,1012,554,16))using(var shade=new LinearGradientBrush(new Point(0,428),new Point(0,629),Color.Transparent,Color.FromArgb(227,7,9,19))){
    var clip=g.Save();g.SetClip(p);g.FillRectangle(shade,28,428,1012,200);g.Restore(clip);
   }
   Text(title,53,514,398,49,25,0xFFFFFF,true);
   Text(tags,54,562,390,34,14,0xE4E7F1);
   Action(liked?"\uEB52":"\uEB51",liked?"已喜欢":"喜欢",454,544,99,46,0x282935,liked?0xFF9CB7:0xFFFFFF);
   Action("\uE8E0","少推荐",562,544,99,46,0x282935,0xFFFFFF);
   Action("\uE711","不喜欢",670,544,99,46,0x282935,0xFFFFFF);
   Action("\uE8B1","换一张",778,544,99,46,0x282935,0xFFFFFF);
   Action("\uE7F4","设为壁纸",886,544,129,46,preview?0xFFFFFF:0x282935,preview?0x202332:0xD8D9E4);
   if(!String.IsNullOrWhiteSpace(hint))Text(hint,30,628,1008,24,12,muted);
   return;
  }
  Photo(photo,30,74,676,380,14);
  Text(title,29,464,671,41,23,ink,true);
  Text(tags,30,505,675,26,14,muted);
  Text(credit,30,531,675,22,12,muted);
  Action(liked?"\uEB52":"\uEB51",liked?"已喜欢":"喜欢",30,565,105,46,liked?(dark?0x402833:0xFFF0F4):baseColor,liked?(dark?0xFF9CB7:0xC92555):ink,liked?-1:line);
  Action("\uE8E0","少推荐",145,565,105,46,baseColor,ink,line);
  Action("\uE711","不喜欢",260,565,105,46,baseColor,ink,line);
  Action("\uE8B1","换一张",439,565,112,46,surface,ink);
  Action("\uE7F4","设为壁纸",561,565,145,46,preview?(dark?0xEDF0FF:0x202432):surface,preview?(dark?0x202432:0xFFFFFF):muted);
  Box(737,74,301,537,15,surface);
  Text("我的偏好",759,93,152,33,18,ink,true);
  Text("偏好样本  "+likes+" 张",908,95,106,30,13,muted,false,2);
  int xx=762,yy=142;
  foreach(var word in summary.Split(new[]{'·'},StringSplitOptions.RemoveEmptyEntries).Select(s=>s.Trim()).Take(6)){
   int width=word.Length*13+22;
   if(xx+width>1018){yy+=36;xx=762;}
   if(yy>182)break;
   Box(xx,yy,width,28,8,dark?0x303340:0xFFFFFF);
   Text(word,xx,yy,width,28,13,ink,false,1);xx+=width+7;
  }
  if(String.IsNullOrEmpty(summary))Text("收藏喜欢的画面，逐渐了解你的偏好",758,138,260,48,13,muted);
  Box(762,229,251,1,0,line);
  Text("新鲜感",759,245,150,33,16,ink,true);Text(fresh+"%",926,243,88,37,19,accent,true,2,"Segoe UI");
  Box(763,301,249,5,2,dark?0x484C5A:0xDCE0E9);
  int widthAccent=(int)(249*(fresh-10)/50.0);
  Box(763,301,Math.Max(5,widthAccent),5,2,accent);
  Box(754+widthAccent,294,19,19,9,accent);
  Box(759+widthAccent,299,9,9,4,baseColor);
  Text("偏向熟悉",760,320,118,23,12,muted);
  Text("探索新风格",889,320,126,23,12,muted,false,2);
  Text(fresh%10==0?"每 10 次推荐，尝试 "+fresh/10+" 次新风格":"探索不同题材和色调的画面",759,352,261,29,13,muted);
  Box(762,399,251,1,0,line);
  Text("壁纸来源",759,414,155,34,16,ink,true);
  Glyph("\uE774",763,466,17,muted);
  Text("Wikimedia Commons",788,456,174,25,14,ink,false,0,"Segoe UI");
  Text("CC0",788,479,115,19,12,muted,false,0,"Segoe UI");
  Box(975,465,37,21,10,online?accent:muted);Box(online?994:978,468,15,15,7,dark?0x1B1C26:0xFFFFFF);
  Glyph("\uE8B7",763,530,17,muted);
  Text(local?"更换本地图库":"选择本地图库",788,519,170,37,14,ink);
  Glyph(local?"\uE711":"\uE76C",995,531,14,muted);
  Text("仅在本机记录偏好",759,566,245,28,12,muted);
  if(hint!="")Text(hint,29,619,700,26,13,muted);
 }
}
