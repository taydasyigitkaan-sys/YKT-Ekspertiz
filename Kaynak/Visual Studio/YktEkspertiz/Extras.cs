using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace YktEkspertiz
{
    static class Extras
    {
        public const string ChecklistFile="alim-kontrolu.json";
        public static readonly IDictionary<string,object> CheckLabels=Data.Map(Data.Get(Data.Rules,"alim_kontrolu"));
        public static readonly IDictionary<string,object> StateLabels=Data.Map(Data.Get(Data.Rules,"alim_durumlari"));
        static string Native(string s)=>s=="motherboard"?"board":s=="storage"?"disk":s;
        static IEnumerable<string> Keys=>((IEnumerable)Data.Get(Data.Rules,"karsilastirma_bilesenleri")).Cast<object>().Select(x=>Native(Convert.ToString(x)));
        public static string StatusName(string id)=>StateLabels.TryGetValue(id,out var v)?Convert.ToString(v):"Denenmedi";

        public static Tuple<Dictionary<string,string>,string> LoadChecklist()
        {
            var empty=new Dictionary<string,string>();
            var p=Path.Combine(ReportStore.Folder,ChecklistFile);
            if(!File.Exists(p)||new FileInfo(p).Length>100000)return Tuple.Create(empty,"");
            var d=Data.Map(Data.Parse(File.ReadAllText(p)));
            if(Data.Num(d,"schema")!=1)return Tuple.Create(empty,"");
            var i=Data.Map(Data.Get(d,"items"));
            foreach(var k in CheckLabels.Keys)
            {
                var value=Data.Str(i,k);
                if(StateLabels.ContainsKey(value))empty[k]=value;
            }
            var note=Convert.ToString(Data.Get(d,"note"))??"";
            return Tuple.Create(empty,note.Length>600?note.Substring(0,600):note);
        }
        public static void SaveChecklist(Dictionary<string,string> items,string note)
        {
            ReportStore.Replace(ChecklistFile,new JavaScriptSerializer().Serialize(new{schema=1,items,note=(note??"").Trim()}));
        }
        static List<string> Identities(Inventory scan,string key)
        {
            var names=scan.Parts[key].Select(row=>row.Item1.Trim()).Where(n=>n!="").ToList();
            if(key=="ram")
            {
                // Temperature, SMART status and other live data are not compared.
                if(scan.HasInstalledRamTotal)
                {
                    return new List<string>{Data.Join(Data.Unit(scan.RamTotal,"GB"),
                        string.Join(" / ",scan.RamTypes.OrderBy(v=>v,StringComparer.OrdinalIgnoreCase)),
                        names.Count>0?names.Count+" modül":"")};
                }
                return new List<string>();
            }
            if(key=="disk")return names.Where(n=>n!="Disk modeli okunamadı").ToList();
            return names;
        }
        public static List<string> Compare(Inventory before,Inventory now)
        {
            var result=new List<string>();
            if(before==null||now==null)return result;
            foreach(var key in Keys)
            {
                var b=Identities(before,key);var a=Identities(now,key);
                if(a.Count==0||b.Count==0)
                {
                    if(a.Count>0||b.Count>0)result.Add(Data.Caption(key)+": Bir taramada okunamadı; değişiklik doğrulanmadı.");
                    continue;
                }
                // Multiset comparison preserves counts for disks of the same model.
                if(!b.Select(Data.Clean).OrderBy(x=>x,StringComparer.Ordinal).SequenceEqual(a.Select(Data.Clean).OrderBy(x=>x,StringComparer.Ordinal)))
                    result.Add(Data.Caption(key)+": "+string.Join(" / ",b)+" → "+string.Join(" / ",a));
            }
            return result;
        }
    }
}
