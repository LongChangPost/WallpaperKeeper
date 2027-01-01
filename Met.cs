using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Web.Script.Serialization;

public static partial class Sources {
    // https://www.metmuseum.org/hubs/open-access
    // The Met's Open Access images are CC0. Recheck the individual record at fetch time.
    const string MetApi="https://collectionapi.metmuseum.org/public/collection/v1/objects/";
    const string MetPage="https://www.metmuseum.org/art/collection/search/";
    const string MetImages="https://images.metmuseum.org/CRDImages/";
    const string MetCdn="https://images2.metmuseum.org/CRDImages/";

    class MetWork {
        public int objectID{get;set;} public bool isPublicDomain{get;set;}
        public string title{get;set;} public string artistDisplayName{get;set;}
        public string objectURL{get;set;} public string primaryImage{get;set;}
        public string primaryImageSmall{get;set;}
    }

    // Landscape paintings and woodblock prints. Pin object IDs to their reviewed image
    // paths so that a changed record or an edited local cache cannot supply another file.
    static readonly Dictionary<int,string> MetWorks=new Dictionary<int,string>{
        {10154,"ad/DT82"},{45434,"as/DP130155"},{10481,"ad/DT78"},{435909,"ep/DP-27909-001"},
        {10586,"ad/DT4598"},{56229,"as/DP141054"},{11235,"ad/DP232470"},{436863,"ep/DT10724"},
        {10497,"ad/DP-12550-001"},{36508,"as/DP140994"},{11311,"ad/DT84"},{437079,"ep/DP-15730-001"},
        {10584,"ad/DT214222"},{55237,"as/DP141003"},{11231,"ad/DP276951"},{435878,"ep/77J_045R2M"},
        {11232,"ad/DP159755"},{56686,"as/DP140975"},{11004,"ad/ap1973.14.1"},{435750,"ep/DP-17451-001"},
        {10944,"ad/ap85.7"},{36504,"as/DP140986"},{11093,"ad/ap82.9.6"},{436084,"ep/DT1981"},
        {11017,"ad/APS2408"},{436088,"ep/DP-19017-001"},{11016,"ad/APS2407"},{11255,"ad/ap17.110"},
        {436555,"ep/DP147598"},{11182,"ad/ap38.153"},{11225,"ad/APS2410"},{436558,"ep/DP146495"},
        {10934,"ad/ap87.18"},{436653,"ep/DP252576"},{11308,"ad/APS530"},
        {10509,"ad/ap93.21"},{10560,"ad/ap64.221"},{10984,"ad/ap12.64"}
    };
    static string MetPath(string file,bool preview){
        return file.Replace("/",preview?"/web-large/":"/original/")+".jpg";
    }
    static bool MetSafe(Photo p,bool preview){
        int id;string file;
        return p!=null && p.wp && p.license=="CC0 1.0" && p.source!=null &&
            p.source.StartsWith(MetPage,StringComparison.Ordinal) &&
            int.TryParse(p.source.Substring(MetPage.Length),NumberStyles.None,CultureInfo.InvariantCulture,out id) &&
            p.source==MetPage+id.ToString(CultureInfo.InvariantCulture) && MetWorks.TryGetValue(id,out file) &&
            p.urlbase==MetCdn+MetPath(file,false) && p.preview==MetCdn+MetPath(file,true);
    }
    static Photo ParseMet(byte[] bytes,int id){
        var item=new JavaScriptSerializer().Deserialize<MetWork>(Encoding.UTF8.GetString(bytes));
        string file;
        if(item==null || !MetWorks.TryGetValue(id,out file) || item.objectID!=id || !item.isPublicDomain ||
           item.objectURL!=MetPage+id.ToString(CultureInfo.InvariantCulture) ||
           String.IsNullOrWhiteSpace(item.artistDisplayName) || String.IsNullOrWhiteSpace(item.title))return null;
        string original=MetPath(file,false),thumb=MetPath(file,true);
        if((item.primaryImage!=MetImages+original && item.primaryImage!=MetCdn+original) ||
           (item.primaryImageSmall!=MetImages+thumb && item.primaryImageSmall!=MetCdn+thumb))return null;
        // The official image service redirects to this CDN. Keep HTTP redirects disabled.
        return new Photo{wp=true,feed=Feeds.Met,license="CC0 1.0",source=item.objectURL,
            copyright=Plain(item.title),author=Plain(item.artistDisplayName),
            enddate=DateTime.Today.ToString("yyyyMMdd"),urlbase=MetCdn+original,preview=MetCdn+thumb};
    }
    static int metOffset;
    static List<Photo> Met(int day){
        var result=new List<Photo>();
        var ids=MetWorks.Keys.ToArray();
        int start=(day*5+metOffset)%ids.Length;
        var timer=Stopwatch.StartNew();
        for(int i=0;i<6 && timer.Elapsed.TotalSeconds<7;i++){
            int id=ids[(ids.Length+start+i)%ids.Length];
            metOffset=(metOffset+1)%ids.Length;
            try{
                var photo=ParseMet(Get(MetApi+id.ToString(CultureInfo.InvariantCulture),250000,5),id);
                if(photo!=null)result.Add(photo);
            }catch(WebException ex){
                var response=ex.Response as HttpWebResponse;
                if(response!=null){
                    bool missing=response.StatusCode==HttpStatusCode.NotFound;
                    response.Close();
                    if(missing)continue;
                }
                if(result.Count==0)throw;
                break;
            }catch(IOException){
                if(result.Count==0)throw;
                break;
            }
        }
        return result;
    }
}
