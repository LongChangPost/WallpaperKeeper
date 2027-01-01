using System;
using System.Text.RegularExpressions;

// Persist fixed identifiers, never the display order or translated labels.
public static class Feeds {
 public const int Classic=1, Nature=2, Met=4, Cleveland=8, All=15;
 public static readonly int[] Ids={Classic,Nature,Met,Cleveland};
 public static string Name(int id){
  switch(id){
   case Classic:return "经典摄影";
   case Nature:return "近期自然摄影";
   case Met:return "大都会艺术博物馆";
   case Cleveland:return "克利夫兰艺术博物馆";
   default:return "";
  }
 }
 public static string Description(int id){
  switch(id){
   case Classic:return "Wikimedia Commons · 历史摄影作品";
   case Nature:return "Wikimedia Commons · 按上传时间搜索自然风光";
   case Met:return "The Met · 开放馆藏中的横幅画作";
   case Cleveland:return "Cleveland Museum of Art · 开放馆藏中的风景艺术";
   default:return "";
  }
 }
 public static int Page(string url){
  if(String.IsNullOrEmpty(url) || url.Length>200)return 0;
  if(Regex.IsMatch(url,@"\Ahttps://commons\.wikimedia\.org/\?curid=[1-9][0-9]*\z"))return Classic|Nature;
  if(Regex.IsMatch(url,@"\Ahttps://www\.metmuseum\.org/art/collection/search/[1-9][0-9]*\z"))return Met;
  if(Regex.IsMatch(url,@"\Ahttps://www\.clevelandart\.org/art/[0-9]{4}(?:\.[0-9]{1,6}){1,3}\z"))return Cleveland;
  return 0;
 }
 public static string Site(string url){
  int id=Page(url);
  return id==(Classic|Nature)?"Wikimedia Commons":id==Met?"The Met":Name(id);
 }
 public static bool Allowed(Photo p,int selected){
  if(p==null || !p.wp || p.license!="CC0 1.0")return false;
  // Older cache entries only came from the historical Commons collection.
  int id=p.feed==0?Classic:p.feed;
  return (id&(id-1))==0 && (id&Page(p.source)&selected)!=0;
 }
}
