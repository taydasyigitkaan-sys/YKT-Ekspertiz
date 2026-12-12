using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace YktEkspertiz
{
    static class ReportStore
    {
        public static string Folder => Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Ekspertiz Rapor");
        public static string Ensure()
        {
            Directory.CreateDirectory(Folder);
            return Folder;
        }
        public static void Replace(string file,string body)
        {
            if(Path.GetFileName(file)!=file)throw new ArgumentException("Geçersiz dosya adı.");
            var dest=Path.Combine(Ensure(),file);
            var tmp=Path.Combine(Folder,".ykt-"+Guid.NewGuid().ToString("N")+".tmp");
            bool created=false;
            try
            {
                using(var fs=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                {
                    created=true;
                    using(var w=new StreamWriter(fs,new UTF8Encoding(false)))w.Write(body);
                }
                if(File.Exists(dest))File.Replace(tmp,dest,null);else File.Move(tmp,dest);
            }
            finally {if(created&&File.Exists(tmp))File.Delete(tmp);}
        }
        static string Canonical(string k)=>k=="board"?"motherboard":k=="disk"?"storage":k;
        public static void SaveScan(Inventory data,DateTime captured)
        {
            var payload=new {
                schema=1, captured_at=captured.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'",CultureInfo.InvariantCulture),
                parts=data.Parts.ToDictionary(x=>Canonical(x.Key),x=>x.Value.Select(r=>new{name=r.Item1,detail=r.Item2}).ToArray()),
                ram_total_gb=data.RamTotal, ram_total_source=data.RamTotalIsSystem?"system":null, ram_types=data.RamTypes.ToArray(),
                disks=data.DiskSizes.Select(d=>new{capacity_gb=d.Item1,bus=d.Item2}).ToArray()
            };
            var serialized=new JavaScriptSerializer().Serialize(payload);
            var old=ReadScan("son-tarama.json",out var currentRaw);
            var backup=LoadScan(true);
            if(old!=null&&old.Item2<captured.ToUniversalTime()&&(backup==null||old.Item2>backup.Item2))
                Replace("onceki-tarama.json",currentRaw);
            Replace("son-tarama.json",serialized);
        }
        public static Tuple<Inventory,DateTime> LoadScan(bool previous=false)
            =>ReadScan(previous?"onceki-tarama.json":"son-tarama.json",out _);
        public static Tuple<Tuple<Inventory,DateTime>,Tuple<Inventory,DateTime>,bool> LoadHistory()
        {
            var current=LoadScan();
            var previous=LoadScan(true);
            // A recovered scan is shown only once, not compared with itself.
            return current!=null?Tuple.Create(current,previous,false):Tuple.Create(previous,(Tuple<Inventory,DateTime>)null,previous!=null);
        }
        static Tuple<Inventory,DateTime> ReadScan(string filename,out string raw)
        {
            raw=null;
            var p=Path.Combine(Folder,filename);
            try
            {
                if(!File.Exists(p)||new FileInfo(p).Length>3000000)return null;
                raw=File.ReadAllText(p);
                return DecodeScan(raw);
            }
            catch(ArgumentException){return null;}
            catch(InvalidOperationException){return null;}
            catch(IOException){return null;}
            catch(UnauthorizedAccessException){return null;}
        }
        static Tuple<Inventory,DateTime> DecodeScan(string raw)
        {
            var root=Data.Map(Data.Parse(raw));
            if(Data.Num(root,"schema")!=1||!DateTime.TryParse(Data.Str(root,"captured_at"),CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal|DateTimeStyles.AdjustToUniversal,out var captured))return null;
            var i=new Inventory();
            var parts=Data.Map(Data.Get(root,"parts"));
            foreach(var key in Data.Keys)
                foreach(var row in Data.Rows(Data.Get(parts,Canonical(key))).Take(300))
                {
                    var n=Data.Str(row,"name");if(n!="")i.Parts[key].Add(Tuple.Create(n,Data.Str(row,"detail")));
                }
            i.RamTotal=Data.Num(root,"ram_total_gb");
            i.RamTotalIsSystem=Data.Str(root,"ram_total_source")=="system";
            if(Data.Get(root,"ram_types") is System.Collections.IEnumerable types)
                foreach(var t in types)if(t is string s && s.Length>0 && s.Length<17)i.RamTypes.Add(s);
            foreach(var row in Data.Rows(Data.Get(root,"disks")).Take(300))
            {
                double? cap=Data.Num(row,"capacity_gb");
                if(cap>0)i.DiskSizes.Add(Tuple.Create(cap.Value,Data.Str(row,"bus")));
            }
            return i.Count>0?Tuple.Create(i,captured):null;
        }
        public static void SaveSelection(Dictionary<string,string> selection)
        {
            Replace("son-ilan.json",new JavaScriptSerializer().Serialize(selection.ToDictionary(x=>Canonical(x.Key),x=>x.Value)));
        }
        public static Dictionary<string,string> LoadSelection()
        {
            var p=Path.Combine(Folder,"son-ilan.json");
            if(!File.Exists(p)||new FileInfo(p).Length>100000)return new Dictionary<string,string>();
            var d=Data.Map(Data.Parse(File.ReadAllText(p)));
            return Data.Choice.ToDictionary(k=>k,k=>Data.Str(d,Canonical(k)));
        }
    }
}
