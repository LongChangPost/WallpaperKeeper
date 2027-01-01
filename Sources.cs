using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

// No user profile or local information is sent to the image service.
// Query Commons's historical collection, not the current Unsplash service.
// Each file must independently carry a CC0 1.0 declaration on Commons.
public static class Sources {
    const string Agent = "WallpaperKeeper/1.0 (https://github.com/LongChangPost/WallpaperKeeper)";
    const string Api = "https://commons.wikimedia.org/w/api.php?action=query&format=json&formatversion=2&maxlag=5" +
        "&generator=categorymembers&gcmtype=file&gcmlimit=48&gcmtitle=Category:Images%20from%20Unsplash" +
        "&prop=imageinfo&iiprop=url%7Csize%7Cextmetadata%7Cmime&iiurlwidth=500" +
        "&iiextmetadatafilter=LicenseShortName%7CArtist%7CLicenseUrl&gcmstartsortkeyprefix=";
    static readonly string[][] Themes = {
        new[]{"Mountain","Snow","Landscape","Forest","Green","Trees","Waterfall","Hiking","Valley","Autumn","Clouds","Alpine","Lake","Misty","River","Pine","Winter","Iceland","Field"},
        new[]{"Sunset","Ocean","Beach","Night","Stars","Blue","Water","Sunrise","Sea","Aurora","Sky","Coast","Milky","Island","Desert","Waves","Sunlight"},
        new[]{"City","Architecture","Bird","Flowers","Road","Bridge","Building","Black","New York","London","Paris","Train","Tokyo","Cat","Lion","Horse","Golden","Light","Street","Red","Dog","San Francisco","Fog"}
    };
    class Response { public Result query{get;set;} public Error error{get;set;} }
    class Error { public string code{get;set;} }
    class Result { public Page[] pages{get;set;} }
    class Page { public long pageid{get;set;} public string title{get;set;} public Info[] imageinfo{get;set;} }
    class Info {
        public string url{get;set;} public string thumburl{get;set;} public string mime{get;set;}
        public int width{get;set;} public int height{get;set;} public long size{get;set;}
        public Dictionary<string,Meta> extmetadata{get;set;}
        public string Field(string key) {
            Meta m; return extmetadata!=null && extmetadata.TryGetValue(key,out m) && m!=null ? m.value??"" : "";
        }
    }
    class Meta { public string value{get;set;} }

    static byte[] Get(string url,int limit,int seconds) {
        ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
        var request=(HttpWebRequest)WebRequest.Create(url);
        request.UserAgent=Agent;
        request.AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate;
        request.AllowAutoRedirect=false;
        request.Timeout=request.ReadWriteTimeout=seconds*1000;
        var timer=System.Diagnostics.Stopwatch.StartNew();
        using(var response=(HttpWebResponse)request.GetResponse()) {
            if(response.StatusCode!=HttpStatusCode.OK || response.ContentLength>limit)throw new IOException("Unexpected image source response");
            using(var input=response.GetResponseStream())using(var output=new MemoryStream()){
                int n; byte[] buffer=new byte[65536];
                while((n=input.Read(buffer,0,buffer.Length))!=0){
                    if(output.Length+n>limit || timer.Elapsed.TotalSeconds>seconds)throw new IOException("Download exceeded limits");
                    output.Write(buffer,0,n);
                }
                return output.ToArray();
            }
        }
    }
    static bool Safe(string url,bool thumb){
        Uri u;
        if(!Uri.TryCreate(url,UriKind.Absolute,out u) || u.Scheme!="https" || !u.IsDefaultPort || u.UserInfo!="" ||
           !(u.Host=="upload.wikimedia.org" || (thumb && u.Host=="thumb.wikimedia.org")))return false;
        string pattern=thumb?@"^/wikipedia/commons/thumb/[0-9a-f]/[0-9a-f]{2}/[^/]+/[\d]+px-[^/]+\.jpe?g$":
                             @"^/wikipedia/commons/[0-9a-f]/[0-9a-f]{2}/[^/]+\.jpe?g$";
        return Regex.IsMatch(u.AbsolutePath,pattern,RegexOptions.IgnoreCase);
    }
    static string Plain(string html){
        return Regex.Replace(WebUtility.HtmlDecode(Regex.Replace(html,"<[^>]*>"," ")),@"\s+"," ").Trim();
    }
    static List<Photo> Group(string theme,Random random){
        var uhd=new List<Photo>();
        var output=new List<Photo>();
        var bytes=Get(Api+Uri.EscapeDataString(theme),3000000,10);
        var data=new JavaScriptSerializer{MaxJsonLength=3000000}.Deserialize<Response>(Encoding.UTF8.GetString(bytes));
        if(data.error!=null)throw new IOException("Commons "+data.error.code);
        if(data.query==null || data.query.pages==null)return output;
        foreach(var page in data.query.pages){
            if(page.pageid<1 || page.imageinfo==null || page.imageinfo.Length==0 || page.title==null)continue;
            var img=page.imageinfo[0];
            if(img.mime!="image/jpeg" || img.width<1920 || img.height<1080 || img.width<1.36*img.height ||
               img.width>2.25*img.height || (long)img.width*img.height>48000000 || img.size>20000000)continue;
            if(img.Field("LicenseShortName")!="CC0" ||
               !Regex.IsMatch(img.Field("LicenseUrl"),@"^https?://creativecommons\.org/publicdomain/zero/1\.0/"))continue;
            if(!Safe(img.url,false) || !Safe(img.thumburl,true))continue;
            string title=Regex.Replace(page.title,@"^File:|(?:\s*\(Unsplash[^)]*\))?\.jpe?g$","",RegexOptions.IgnoreCase).Trim();
            string author=Plain(img.Field("Artist"));
            if(author.Length<1 || author.Length>180 || title.Length>110 ||
                !title.StartsWith(theme,StringComparison.OrdinalIgnoreCase) ||
                Regex.IsMatch(title,@"nude|naked|lingerie|erotic|bikini|model|portrait|girl|boy|woman|people|selfie|couple|family|human|child|blood|death|corpse|dead |gun |follow |@|\bman\b",RegexOptions.IgnoreCase))continue;
            (img.width>=3840 && img.height>=2160 ? uhd : output).Add(new Photo{wp=true,enddate=DateTime.Today.ToString("yyyyMMdd"),copyright=title,author=author,license="CC0 1.0",
                source="https://commons.wikimedia.org/?curid="+page.pageid,urlbase=img.url,preview=img.thumburl});
        }
        return uhd.OrderBy(p=>random.Next()).Concat(output.OrderBy(p=>random.Next())).ToList();
    }
    public static List<Photo> Fetch(){
        int day=(DateTime.Today-new DateTime(2027,1,1)).Days;
        var random=new Random(day);
        var groups=new List<List<Photo>>();
        Exception error=null;
        foreach(var choices in Themes){
            try{
                string theme=choices[(day%choices.Length+choices.Length)%choices.Length];
                groups.Add(Group(theme,random));
            }catch(WebException e){
                error=e;
                var r=e.Response as HttpWebResponse;
                if(r==null || (int)r.StatusCode==429 || (int)r.StatusCode==503)break;
            }catch(IOException e){error=e;break;}
        }
        var all=new List<Photo>();
        var known=new HashSet<string>();
        for(int pos=0;pos<48;pos++)foreach(var group in groups){
            if(group.Count>pos && known.Add(group[pos].source))all.Add(group[pos]);
        }
        if(all.Count==0 && error!=null)throw new IOException("Wikimedia Commons unavailable",error);
        return all;
    }
    public static byte[] Download(Photo photo,bool preview){
        if(photo==null || !photo.wp || photo.license!="CC0 1.0" ||
          !Regex.IsMatch(photo.source??"",@"^https://commons\.wikimedia\.org/\?curid=[0-9]+$"))
            throw new InvalidDataException("Unverified photo");
        string url=preview?photo.preview:photo.urlbase;
        if(!Safe(url,preview))throw new InvalidDataException("Untrusted image URL");
        byte[] b=Get(url,preview?2000000:20000000,preview?10:30);
        if(b.Length<4 || b[0]!=255 || b[1]!=216)throw new InvalidDataException("Expected JPEG");
        using(var s=new MemoryStream(b))using(var im=Image.FromStream(s,false,true)){
            if(im.RawFormat.Guid!=System.Drawing.Imaging.ImageFormat.Jpeg.Guid || (long)im.Width*im.Height>48000000 ||
               (!preview && (im.Width<1920 || im.Height<1080)))throw new InvalidDataException("Unexpected image");
        }
        return b;
    }
}
