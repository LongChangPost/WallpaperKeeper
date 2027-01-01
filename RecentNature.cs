using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;

public static partial class Sources {
    // New Commons file pages, independent of the historical Unsplash collection.
    // The category narrows the search. ParseCommons verifies each file's license.
    const string NatureApi = "https://commons.wikimedia.org/w/api.php?action=query&format=json&formatversion=2&maxlag=5" +
        "&generator=search&gsrnamespace=6&gsrlimit=48&gsrsort=create_timestamp_desc" +
        "&prop=imageinfo&iiprop=url%7Csize%7Cextmetadata%7Cmime&iiurlwidth=500" +
        "&iiextmetadatafilter=LicenseShortName%7CArtist%7CLicenseUrl&gsrsearch=";
    static readonly string[] NatureThemes = {
        "mountain|glacier|landscape|woodland",
        "sunrise|sunset|seascape|waterfall",
        "canyon|desert|valley|forest",
        "aurora borealis|milky way|twilight|starry sky|sunrise",
        "alps|volcano|mountain peak|meadow|glacier",
        "lagoon|coastline|ocean waves|beach",
        "rainforest|misty|hillside|national park",
        "lake|fjord|riverbank|rapids|rocky shore|landscape"
    };
    static List<Photo> Nature(int day){
        var random=new Random(day);
        var choices=new List<Photo>();
        var titles=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int count=NatureThemes.Length;
        int first=((day%count)+count)%count;
        // Two fixed public queries, no profile information. Prefer large originals,
        // then include a different subject at desktop resolution.
        for(int i=0;i<2;i++){
            string theme=NatureThemes[(first+i*3)%count];
            string search="intitle:/"+theme+"/i -intitle:olympics filetype:bitmap incategory:\"CC-Zero\" "+
                (i==0?"filewidth:>4080 fileheight:>2159":"filewidth:>1919 fileheight:>1079");
            try{
                var data=Get(NatureApi+Uri.EscapeDataString(search),3000000,10);
                foreach(var photo in ParseCommons(data,null,random)){
                    string title=photo.copyright;
                    if(!Regex.IsMatch(title,@"\b(?:"+theme+@")(?:s|al)?\b",RegexOptions.IgnoreCase) ||
                       Regex.IsMatch(title,@"\b(men|women|boys|girls|children|swimmers?|hikers?|tourists?|visitors?|wedding|person|crowd|skier|sport|skiing|race|soldier|war|"+
                           @"memorial|cemetery|statue|museum|school|station|airport|railway|train|building|power house|cinema|theatre|entrance|metro|expressway|highway|"+
                           @"team|rescue|hotel|city|street|flag|hospital|housing|sign|fort|church|carnival|bikers?|road|public|crossing|aircraft|"+
                           @"buste?|plaque|megamall|mall|decor|map|logo|illustration|painting|render|generated|AI)\b|nudity|sex|adult|nsfw|gore|裸|人像",RegexOptions.IgnoreCase))continue;
                    // Camera bursts often differ only by date, frame or punctuation.
                    string key=Regex.Replace(title,@"[\d\W_]+"," ").Trim();
                    if(titles.Add(key))choices.Add(photo);
                }
            }catch(WebException){
                if(choices.Count==0)throw;
                break;
            }catch(IOException){
                if(choices.Count==0)throw;
                break;
            }
        }
        var authors=choices.GroupBy(p=>p.author,StringComparer.OrdinalIgnoreCase).ToList();
        return authors.Select(group=>group.First()).Concat(authors.SelectMany(group=>group.Skip(1).Take(1))).ToList();
    }
}
