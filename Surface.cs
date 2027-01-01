using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
public partial class Surface:Art{
 public Surface(Graphics g,bool night):base(g,night){}
 public void Draw(Image photo,string title,string tags,string summary,int likes,int fresh,bool local,int feeds,bool empty,bool less,bool cinema,string hint,bool preview=true,string credit="",bool configured=false,bool linked=false){
  g.Clear(C(baseColor));
  Logo(30,18,36);
  Text("拾景",74,13,75,44,22,ink,true);
  if(preview){
   Glyph("\uE72B",170,28,15,muted);
   Text("返回当前桌面",191,15,108,42,13,muted);
  }
  Box(442,16,182,40,10,surface);
  Glyph("\uEB51",456,28,16,ink);
  Text("我的喜欢",479,16,75,40,14,ink,true);
  Box(554,26,1,20,0,line);
  Text(configured?"更改":"设置",557,16,64,40,13,accent,true,1);
  Glyph("\uEB9F",652,28,17,muted);
  Text("打开图片",675,14,99,44,14,ink);
  Glyph(dark?"\uE706":"\uE708",810,27,18,muted);
  Glyph(cinema?"\uE713":"\uE740",862,27,18,muted);
  Action("\uE8B7","全部壁纸",909,16,129,40,surface,ink);
  if(empty){
   int center=cinema?534:368;
   Glyph("\uEB52",center-17,234,34,accent);
   Text("已收藏的壁纸不再显示",center-250,283,500,44,22,ink,true,1);
   Text("点上方「我的喜欢」查看原图",center-250,327,500,32,14,muted,false,1);
   if(feeds!=0 || local)Action("\uE8B1","换一张",center-66,384,132,44,accent,baseColor);
   else Text("选择壁纸来源，或打开一张新图片",center-250,384,500,36,14,muted,false,1);
   if(cinema){Text(hint,30,628,1008,24,12,muted);return;}
  }else if(cinema){
   Photo(photo,28,73,1012,554,16);
   using(var p=Shape(28,73,1012,554,16))using(var shade=new LinearGradientBrush(new Point(0,428),new Point(0,629),Color.Transparent,Color.FromArgb(227,7,9,19))){
    var clip=g.Save();g.SetClip(p);g.FillRectangle(shade,28,428,1012,200);g.Restore(clip);
   }
   Text(title,53,514,398,49,25,0xFFFFFF,true);
   Text(tags,54,562,390,34,14,0xE4E7F1);
   Action("\uEB51","喜欢",454,544,99,46,0x282935,0xFFFFFF);
   Action("\uE8E0","少推荐",562,544,99,46,0x282935,0xFFFFFF);
   Action("\uE711","不喜欢",670,544,99,46,0x282935,0xFFFFFF);
   Action("\uE8B1","换一张",778,544,99,46,0x282935,0xFFFFFF);
   Action("\uE7F4","设为壁纸",886,544,129,46,preview?0xFFFFFF:0x282935,preview?0x202332:0xD8D9E4);
   if(!String.IsNullOrWhiteSpace(hint))Text(hint,30,628,1008,24,12,muted);
   return;
  }
  if(!empty){
  Photo(photo,30,74,676,380,14);
  Text(title,29,464,671,41,23,ink,true);
  Text(tags,30,505,675,26,14,muted);
  Text(credit,30,531,linked?572:675,22,12,muted);
  if(linked){
   Text("查看来源",612,525,70,33,13,accent,true,2);
   Glyph("\uE8A7",690,535,13,accent);
  }
  Action("\uEB51","喜欢",30,565,105,46,baseColor,ink,line);
  Action("\uE8E0","少推荐",145,565,105,46,baseColor,ink,line);
  Action("\uE711","不喜欢",260,565,105,46,baseColor,ink,line);
  Action("\uE8B1","换一张",439,565,112,46,surface,ink);
  Action("\uE7F4","设为壁纸",561,565,145,46,preview?(dark?0xEDF0FF:0x202432):surface,preview?(dark?0x202432:0xFFFFFF):muted);
  }
  Box(737,74,301,537,15,surface);
  Text("我的偏好",759,93,152,33,18,ink,true);
  Text("偏好样本  "+likes+" 张",908,95,106,30,13,muted,false,2);
  int xx=762,yy=132;
  foreach(var word in summary.Split(new[]{'·'},StringSplitOptions.RemoveEmptyEntries).Select(s=>s.Trim()).Take(6)){
   int width=word.Length*13+22;
   if(xx+width>1018){yy+=34;xx=762;}
   if(yy>174)break;
   Box(xx,yy,width,28,8,dark?0x303340:0xFFFFFF);
   Text(word,xx,yy,width,28,13,ink,false,1);xx+=width+7;
  }
  if(String.IsNullOrEmpty(summary))Text("收藏喜欢的画面，逐渐了解你的偏好",758,138,260,48,13,muted);
  Box(762,210,251,1,0,line);
  Text("新鲜感",759,220,150,33,16,ink,true);Text(fresh+"%",926,218,88,37,19,accent,true,2,"Segoe UI");
  Box(763,268,249,5,2,dark?0x484C5A:0xDCE0E9);
  int widthAccent=(int)(249*(fresh-10)/50.0);
  Box(763,268,Math.Max(5,widthAccent),5,2,accent);
  Box(754+widthAccent,261,19,19,9,accent);
  Box(759+widthAccent,266,9,9,4,baseColor);
  Text("偏向熟悉",760,282,118,23,12,muted);
  Text("探索新风格",889,282,126,23,12,muted,false,2);
  Text(fresh%10==0?"每 10 次推荐，尝试 "+fresh/10+" 次新风格":"探索不同题材和色调的画面",759,307,261,26,13,muted);
  Box(762,345,251,1,0,line);
  Text("壁纸来源",759,354,148,34,16,ink,true);
  Text(feeds!=0?"CC0  ·  可多选":local?"仅本地":"已暂停",895,354,120,34,12,muted,false,2);
  string[] icons={"\uE722","\uEB9F","\uE790","\uECAA"};
  for(int i=0;i<Feeds.Ids.Length;i++){
   int id=Feeds.Ids[i], y=388+i*39;bool on=(feeds&id)!=0;
   Glyph(icons[i],763,y+11,16,on?accent:muted);
   Text(Feeds.Name(id),789,y,200,38,14,ink);
   Box(993,y+10,18,18,5,on?accent:surface,on?-1:muted);
   if(on)Glyph("\uE73E",996,y+13,12,dark?0x16171D:0xFFFFFF);
  }
  Box(762,547,251,1,0,line);
  Glyph("\uE8B7",763,566,17,local?accent:muted);
  Text(local?"更换本地图库":"选择本地图库",788,555,170,39,14,ink);
  Glyph(local?"\uE711":"\uE76C",995,568,14,muted);
  if(hint!="")Text(hint,29,619,700,26,13,muted);
 }
}
