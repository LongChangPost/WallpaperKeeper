using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

public static partial class Sources {
    // https://www.clevelandart.org/open-access — only CC0 image records qualify.
    const string CmaApi="https://openaccess-api.clevelandart.org/api/artworks?cc0=1&has_image=1&limit=192"+
        "&fields=title,images,accession_number,url,creators,type,share_license_status,description";
    const string CmaPage="https://www.clevelandart.org/art/";
    const string CmaCdn="https://openaccess-cdn.clevelandart.org/";
    class CmaResponse {public CmaWork[] data{get;set;}}
    class CmaWork {
        public string title{get;set;} public string description{get;set;} public string type{get;set;}
        public string share_license_status{get;set;} public string accession_number{get;set;}
        public string url{get;set;} public CmaImages images{get;set;} public CmaArtist[] creators{get;set;}
    }
    class CmaArtist {public string name{get;set;}}
    class CmaImages {public CmaImage web{get;set;} public CmaImage print{get;set;}}
    class CmaImage {
        public string url{get;set;} public string width{get;set;}
        public string height{get;set;} public string filesize{get;set;}
    }

    // Recheck cached records as well. The page and both JPEGs must refer to the same accession.
    static bool ClevelandSafe(Photo p,bool preview){
        if(p==null || !p.wp || p.license!="CC0 1.0" || p.source==null ||
           !p.source.StartsWith(CmaPage,StringComparison.Ordinal))return false;
        string id=p.source.Substring(CmaPage.Length);
        if(!Regex.IsMatch(id,@"\A[0-9]{4}(?:\.[0-9]{1,6}){1,2}\z"))return false;
        string prefix=CmaCdn+id+"/"+id;
        return p.preview==prefix+"_web.jpg" && p.urlbase==prefix+"_print.jpg";
    }

    static List<Photo> Cleveland(int day){
        // Rotate through result pages, one metadata request per refresh. Preserve the museum's JPEG.
        string[] pages={"&q=landscape&type=Painting","&title=landscape","&title=landscape&skip=160",
            "&q=landscape&type=Painting&skip=120","&title=landscape&skip=320","&title=landscape&skip=480"};
        string page=pages[(day%pages.Length+pages.Length)%pages.Length];
        var bytes=Get(CmaApi+page,2000000,10);
        var response=new JavaScriptSerializer{MaxJsonLength=2000000}.Deserialize<CmaResponse>(Encoding.UTF8.GetString(bytes));
        var output=new List<Photo>();
        var random=new Random(day);
        foreach(var work in response.data??new CmaWork[0]){
            if(work==null || work.share_license_status!="CC0" ||
               (work.type!="Painting" && work.type!="Drawing" && work.type!="Photograph" && work.type!="Print") ||
               work.images==null || work.images.web==null || work.images.print==null || work.creators==null)continue;
            string source=CmaPage+work.accession_number;
            if(work.url!=source && work.url!="https://clevelandart.org/art/"+work.accession_number)continue;
            var image=work.images.print;
            int w,h,size;
            if(!Int32.TryParse(image.width,out w) || !Int32.TryParse(image.height,out h) ||
               w<1920 || h<1080 || w<h*1.32 || w>h*2.4 || (long)w*h>48000000 ||
               !Int32.TryParse(image.filesize,out size) || size<1 || size>20000000 ||
               !Int32.TryParse(work.images.web.filesize,out size) || size<1 || size>2000000)continue;
            string title=Plain(work.title??"");
            if(title.Length>110 || !Regex.IsMatch(title,@"\b(landscapes?|mountains?|mount|alps|river|lake|harbor|coastal|waterfalls?|view|wilderness|pond|sky|valley|vale|trees?|water|seascape|tide|winter|autumn|moonlit|sunset|forest)\b",RegexOptions.IgnoreCase) ||
               Regex.IsMatch(title+" "+work.description,@"\b(nudes?|naked|nudity|erotic|bathing|bathers?|divers?|lovers?|reclining|portrait|saints?|virgin|venus|goddess|"+
                    @"hunters?|hunting|peasants?|riders?|travelers?|shepherds?|skaters?|figures?|people|humans?|man|men|woman|women|children|child|boys?|girls?|"+
                    @"soldiers?|battle|blood|death|corpse|literatus|scholar|putti|satyrs?|nymphs?|milkmaid|brigands?|lady|baptist|saulus|angels?|heads?|family|labou?rers?|dance|cannon)\b",RegexOptions.IgnoreCase))continue;
            string artist=String.Join(", ",work.creators.Where(c=>c!=null && !String.IsNullOrWhiteSpace(c.name)).Select(c=>Plain(c.name)).Distinct());
            if(artist.Length<1 || artist.Length>180)continue;
            var photo=new Photo{wp=true,enddate=DateTime.Today.ToString("yyyyMMdd"),copyright=title,author=artist,
                license="CC0 1.0",source=source,urlbase=image.url,preview=work.images.web.url};
            if(ClevelandSafe(photo,true))output.Add(photo);
        }
        // Several albums have a dozen identically titled pages. Vary which one is sampled each day.
        return output.OrderBy(p=>random.Next()).GroupBy(p=>new{p.author,p.copyright}).Select(g=>g.First()).ToList();
    }
}
