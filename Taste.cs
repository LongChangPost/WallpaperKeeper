using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

public class Features {
 public double[] Color, Style;
 public float[] Semantic;
 public string[] Tags;
 public string Signature;
 public static Features Extract(string path,string title){
  var f=new Features();
  var hue=new double[13];
  double sum=0,squares=0,chroma=0,edges=0,upper=0,lower=0;
  double[] gray=new double[64*40];
  using(var original=Image.FromFile(path)){
   if((long)original.Width*original.Height>80000000)throw new InvalidDataException("像素过多");
   using(var small=new Bitmap(original,64,40)){
    for(int i=0;i<gray.Length;i++){
     int x=i%64,y=i/64;var c=small.GetPixel(x,y);
     double b=gray[i]=(.2126*c.R+.7152*c.G+.0722*c.B)/255;
     double sat=(Math.Max(c.R,Math.Max(c.G,c.B))-Math.Min(c.R,Math.Min(c.G,c.B)))/255.0;
     hue[sat<.09?12:((int)((c.GetHue()+15)/30))%12]++;
     sum+=b;squares+=b*b;chroma+=sat;
     if(y<20)upper+=b;else lower+=b;
     if(x>0)edges+=Math.Abs(b-gray[i-1]);
     if(y>0)edges+=Math.Abs(b-gray[i-64]);
    }
   }
  }
  double n=gray.Length,light=sum/n,contrast=Math.Sqrt(Math.Max(0,squares/n-light*light));
  double detail=edges/n;chroma/=n;
  f.Color=hue.Select(v=>v/n).ToArray();
  f.Style=new[]{light,contrast*2,chroma,Math.Min(1,detail*4),(upper-lower)/n+.5};
  f.Signature=String.Concat(Enumerable.Range(0,64).Select(i=>gray[(i/8*5+2)*64+i%8*8+4]>light?"1":"0"));
  var tags=new List<string>();
  try{f.Semantic=Vision.Encode(path);tags.AddRange(Vision.Labels(f.Semantic));}catch(Exception){f.Semantic=new float[0];}
  string[] subjects={
   "山地|山峰|雪山|群山|mountain|alps|summit","海岸|海滩|沙滩|beach|coast|seascape",
   "湖泊|lake|湖畔|湖面","森林|森林|forest|woodland","建筑|城堡|教堂|神庙|castle|architecture|cathedral",
   "城市|城市|cityscape|skyline","星空|银河|极光|aurora|milky way","日落|夕阳|sunset|晚霞",
   "雪景|雪景|snow|冬日","动物|狮子|熊猫|驯鹿|wildlife|animal","花卉|花海|flower|blossom",
   "瀑布|waterfall","沙漠|desert|dune","桥梁|bridge"};
  foreach(var item in subjects){
   if(Regex.IsMatch(title??"",item,RegexOptions.IgnoreCase))tags.Add(item.Split('|')[0]);
  }
  int tone=Array.IndexOf(hue,hue.Max());
  tags.Add(new[]{"红调","橙调","金黄","黄绿","绿色","青绿","青色","天蓝","蓝色","蓝紫","紫色","玫红","中性色"}[tone]);
  tags.Add(light<.35?"暗调":light>.62?"明亮":"中等亮度");
  tags.Add(chroma<.14?"低饱和":chroma>.32?"鲜艳":"柔和色彩");
  tags.Add(contrast>.25?"高反差":"柔和反差");
  tags.Add(detail>.125?"细节丰富":"画面简洁");
  f.Tags=tags.Distinct().ToArray();return f;
 }
 public static double Similar(Features a,Features b){
  double color=a.Color.Zip(b.Color,(x,y)=>Math.Sqrt(x*y)).Sum();
  double style=1-a.Style.Zip(b.Style,(x,y)=>Math.Min(1,2*Math.Abs(x-y))).Average();
  double look=.52*color+.48*style;
  if(a.Semantic==null || b.Semantic==null || a.Semantic.Length==0 || b.Semantic.Length==0)return look;
  double subject=a.Semantic.Zip(b.Semantic,(x,y)=>(double)x*y).Sum();
  return .54*look+.46*subject;
 }
}
public class Vote {
 public double Weight;
 public long When;
}
public class Preferences {
 public int Fresh=30, Budget=0;
 public bool Online=false;
 public int SelectedFeeds=-1;
 public int EnabledFeeds(){return SelectedFeeds<0?(Online?Feeds.Classic:0):SelectedFeeds&Feeds.All;}
 public void SetFeeds(int mask){
  if(mask<0 || mask>Feeds.All)throw new ArgumentOutOfRangeException("mask");
  SelectedFeeds=mask;Online=mask!=0;
 }
 public string Folder="", LastDay="",Reason="",LastPick="";
 public List<string> Screens=new List<string>(), Recent=new List<string>();
 public Dictionary<string,Vote> Votes=new Dictionary<string,Vote>();
 // A saved original stays out of rotation even if its taste vote is later cleared.
 // Null marks preferences from before this index existed.
 public Dictionary<string,string> Saved;
 public bool IsSaved(string id){
  Vote vote;
  return (Saved!=null && Saved.ContainsKey(id)) || (Votes.TryGetValue(id,out vote) && vote.Weight>=1);
 }
 // Rejections hide this exact image. Only "less" also contributes a negative style vote.
 public Dictionary<string,string> Hidden=new Dictionary<string,string>();
 public void Record(string id,double amount){
  Vote prior;
  if(amount==1 || amount==0)Hidden.Remove(id);
  if(amount>0 && amount<1 && Hidden.ContainsKey(id))return;
  if(amount==0){Votes.Remove(id);return;}
  if(amount>0 && amount<1 && Votes.TryGetValue(id,out prior)){
   if(prior.Weight<0 || prior.Weight>=1)return;
   amount=Math.Min(.8,prior.Weight+.15);
  }
  Votes[id]=new Vote{Weight=amount,When=DateTime.UtcNow.Ticks};
 }
 public void Shown(string id){
  Recent.Remove(id);Recent.Insert(0,id);if(Recent.Count>8)Recent.RemoveAt(8);
 }
 public bool Explore(){return Budget+Fresh>=100;}
 public void Advance(){Budget=(Budget+Fresh)%100;}
}
public class Candidate {
 public Photo Web;public string File,Id,Title;
 public Features F;
 public double Score;
}
public class Ranker {
 public List<KeyValuePair<Features,double>> examples=new List<KeyValuePair<Features,double>>();
 public List<Features> recent=new List<Features>();
 public double Score(Features f,bool explore){
  double recentMatch=recent.Select(x=>Features.Similar(x,f)).DefaultIfEmpty(0).Max();
  double pos=0,neg=0,sum=0,n=0,closest=0;
  foreach(var ex in examples){
   double sim=Features.Similar(f,ex.Key);
   if(ex.Value>0){
    closest=Math.Max(closest,sim);
    pos=Math.Max(pos,sim*Math.Sqrt(ex.Value));
    sum+=sim*ex.Value;n+=ex.Value;
   }else neg=Math.Max(neg,-ex.Value*sim);
  }
  double fit=.68*pos+.32*sum/Math.Max(.01,n);
  double repeat=recent.Any(x=>x.Signature==f.Signature)?.5:0;
  return (explore?-.5*closest-.5*recentMatch:fit-.23*recentMatch)-neg*.85-repeat;
 }
}
