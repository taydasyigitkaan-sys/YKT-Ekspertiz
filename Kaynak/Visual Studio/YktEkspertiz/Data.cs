using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace YktEkspertiz
{
    static class Data
    {
        public static string Folder => ReportStore.Folder;
        public static readonly IDictionary<string,object> Rules=Map(Parse(ReadAsset("Rules.json")));
        public static readonly double RamTolerance=Num(Rules,"ram_tolerans_gb")??0.3;
        public static readonly double DiskTolerance=Num(Rules,"disk_tolerans_orani")??0.025;
        public static readonly HashSet<string> InternalBuses=new HashSet<string>(((IEnumerable)Get(Rules,"dahili_disk_baglantilari")).Cast<object>().Select(x=>Convert.ToString(x)),StringComparer.OrdinalIgnoreCase);
        public static readonly string[] Choice = {"cpu","gpu","board","ram","disk","psu","case"};
        public static readonly string[] Keys = Choice.Concat(new[]{"bios","display","net","audio","usb","battery","system"}).ToArray();
        public static readonly string[] Names = {"İşlemci","Ekran kartı","Anakart","RAM","SSD / HDD","Güç kaynağı","Kasa","BIOS","Ekran","Ağ","Ses","USB","Pil","Sistem"};
        public static string Caption(string key)=>Names[Array.IndexOf(Keys,key)];
        public static string ReadAsset(string name)
        {
            using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
            using(var reader=new StreamReader(stream ?? throw new IOException("Kaynak bulunamadı: "+name),Encoding.UTF8))return reader.ReadToEnd();
        }
        public static IDictionary<string,object> Map(object value)=>value as IDictionary<string,object> ?? new Dictionary<string,object>();
        public static object Get(IDictionary<string,object> d,string k)=> d.TryGetValue(k,out var v)?v:null;
        public static IEnumerable<IDictionary<string,object>> Rows(object v)
        {
            if(v is IDictionary<string,object> one){yield return one;yield break;}
            if(v is IEnumerable seq && !(v is string))
                foreach(var item in seq)
                    if(item is IDictionary<string,object> row)yield return row;
        }
        public static string Str(IDictionary<string,object> row,string name)
        {
            string v=Convert.ToString(Get(row,name),CultureInfo.InvariantCulture)?.Trim() ?? "";
            return v=="Unknown" || v=="Not Specified" || v=="0" ? "" : v;
        }
        public static double? Num(IDictionary<string,object> row,string key)
        {
            return double.TryParse(Convert.ToString(Get(row,key),CultureInfo.InvariantCulture),NumberStyles.Float,CultureInfo.InvariantCulture,out var v) && !double.IsNaN(v) && !double.IsInfinity(v) && v>=0 ? (double?)v:null;
        }
        public static string Join(params string[] p)=>string.Join(" · ",p.Where(x=>!string.IsNullOrWhiteSpace(x)));
        public static string Unit(double? n,string u,bool zero=false)=>n.HasValue&&(zero||n>0)?n.Value.ToString("0.##",CultureInfo.GetCultureInfo("tr-TR"))+" "+u:"";
        public static string Clean(string s)=> Regex.Replace(s.Normalize(NormalizationForm.FormKC).ToLowerInvariant(),"[^a-z0-9]+"," ").Trim();
        public static object Parse(string value)=>new JavaScriptSerializer{MaxJsonLength=3000000,RecursionLimit=32}.DeserializeObject(value);
        public static string NormalizeModel(string v,string cat)
        {
            var n=Clean(v);
            string patt=cat=="cpu"
                ? @"\b(?:i[3579] |ryzen [3579] |(?:core )?ultra [579] )\d{3,5}[a-z0-9]*\b|\bapple m[1-9](?: (?:pro|max|ultra))?\b"
                : @"\b(?:rtx|gtx|rx|arc) [a-z]?\d{3,5}(?:\s*(?:ti|super|xtx|xt|gre|ultra))*(?:(?: \d+\s?gi?b)? (?:laptop|mobile))?\b";
            var m=Regex.Match(n,patt);
            if(!m.Success)return "";
            var label=m.Value;
            if(cat=="gpu")label=Regex.Replace(label,@"\bmobile$","laptop");
            return Regex.Replace(Regex.Replace(label,@"\b\d+\s?gi?b\b",""),@"\s+","");
        }
        public static string SaveReport(string body)
        {
            var n="YKT_Rapor_"+DateTime.Now.ToString("yyyyMMdd_HHmmss",CultureInfo.InvariantCulture)+"_"+Guid.NewGuid().ToString("N").Substring(0,8)+".txt";
            var path=Path.Combine(ReportStore.Ensure(),n);
            using(var s=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.Read))
            using(var w=new StreamWriter(s,new UTF8Encoding(true)))w.Write(body);
            return path;
        }
    }

    sealed class Catalog
    {
        const string Url="https://raw.githubusercontent.com/iBlessi/pc-builder-parts/main/pc-builder-parts.json";
        static readonly string[] SourceKeys={"cpu","gpu","motherboard","ram","storage","psu","case"};
        public readonly Dictionary<string,Dictionary<string,IDictionary<string,object>>> Parts = new Dictionary<string,Dictionary<string,IDictionary<string,object>>>();
        public int Count=>Parts.Sum(x=>x.Value.Count);
        const int Limit=3000000;
        static string CatalogText(IDictionary<string,object> row,string key,int max,bool required=false)
        {
            var value=Data.Get(row,key);
            if(value==null&&!required)return "";
            if(!(value is string text)||text.Length>max||text.Any(char.IsControl)||
                (required&&string.IsNullOrWhiteSpace(text)))
                throw new InvalidDataException("Katalog alanı geçersiz: "+key);
            return text.Trim();
        }
        static void ValidateNumber(IDictionary<string,object> row,string key)
        {
            var value=Data.Get(row,key);
            if(value==null)return;
            var numeric=value is int||value is long||value is decimal||value is double;
            var number=Data.Num(row,key);
            if(!numeric||!number.HasValue||number<=0||number>1e9)
                throw new InvalidDataException("Katalog sayısı geçersiz: "+key);
        }
        public static Catalog Decode(string text)
        {
            if(Encoding.UTF8.GetByteCount(text)>Limit)throw new InvalidDataException("Katalog dosyası çok büyük.");
            var root=Data.Map(Data.Parse(text));
            var c=new Catalog();
            for(int i=0;i<Data.Choice.Length;i++)
            {
                if(!(Data.Get(root,SourceKeys[i]) is IList rows)||rows.Count==0||rows.Count>6000)
                    throw new InvalidDataException("Katalog kategorisi geçersiz: "+SourceKeys[i]);
                var modelMap=new Dictionary<string,IDictionary<string,object>>(StringComparer.OrdinalIgnoreCase);
                foreach(var item in rows)
                {
                    if(!(item is IDictionary<string,object> row))throw new InvalidDataException("Katalog satırı geçersiz.");
                    var vendor=CatalogText(row,"vendor",70);var model=CatalogText(row,"model",180,true);
                    CatalogText(row,"socket",32);
                    CatalogText(row,"ram_type",32);
                    ValidateNumber(row,"capacity_gb");
                    ValidateNumber(row,"vram_gb");
                    row["model"]=model;
                    row["vendor"]=vendor;
                    var title=(vendor+" "+model).Trim();
                    if(!modelMap.ContainsKey(title))modelMap.Add(title,row);
                }
                c.Parts[Data.Choice[i]]=modelMap;
            }
            return c;
        }
        public static Catalog Load()
        {
            string path=Path.Combine(Data.Folder,"katalog-guncel.json");
            try {if(File.Exists(path)&&new FileInfo(path).Length<=Limit)return Decode(File.ReadAllText(path));}
            catch(Exception e) when(e is IOException||e is InvalidDataException||e is UnauthorizedAccessException||e is ArgumentException||e is InvalidOperationException){}
            return Decode(Data.ReadAsset("Parts.json"));
        }
        public IEnumerable<string> Models(string cat)=>Parts[cat].Keys.OrderBy(s=>s,StringComparer.CurrentCultureIgnoreCase);
        public IDictionary<string,object> Match(string k,string text)=>Parts[k].TryGetValue(text,out var v)?v:Data.Map(null);
        public static async Task<Tuple<Catalog,string>> FetchAsync(CancellationToken token)
        {
            using(var handler=new HttpClientHandler{AllowAutoRedirect=false})
            using(var client=new HttpClient(handler){Timeout=TimeSpan.FromSeconds(16),MaxResponseContentBufferSize=Limit})
            {
                client.DefaultRequestHeaders.UserAgent.ParseAdd("YKT-Ekspertiz/0.5");
                using(var response=await client.GetAsync(Url,token).ConfigureAwait(false))
                {
                    response.EnsureSuccessStatusCode();
                    var raw=await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                    token.ThrowIfCancellationRequested();
                    return Tuple.Create(Decode(raw),raw);
                }
            }
        }
        public static void Commit(string raw)
        {
            Decode(raw);
            ReportStore.Replace("katalog-guncel.json",raw);
        }
    }

    sealed class Inventory
    {
        public readonly Dictionary<string,List<Tuple<string,string>>> Parts=Data.Keys.ToDictionary(k=>k,k=>new List<Tuple<string,string>>());
        public readonly List<Tuple<double,string>> DiskSizes=new List<Tuple<double,string>>();
        public readonly HashSet<string> RamTypes=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public double? RamTotal;
        public bool RamTotalIsSystem;
        public bool HasInstalledRamTotal=>RamTotal>0&&!RamTotalIsSystem&&!Parts["ram"].Any(x=>
            x.Item1=="Kullanılabilir toplam"||x.Item2.Contains("Kullanılabilir toplam")||x.Item2=="Modül türü okunamadı");
        public int Count=>Parts.Sum(x=>x.Value.Count);
        void Add(string category,string name,string detail="")
        {
            if(!string.IsNullOrWhiteSpace(name)&&!Parts[category].Any(x=>x.Item1==name&&x.Item2==detail))
                Parts[category].Add(Tuple.Create(name,detail));
        }
        static string Ddr(double? n)
        {
            var dict=new Dictionary<int,string>{{20,"DDR"},{21,"DDR2"},{24,"DDR3"},{26,"DDR4"},{27,"LPDDR"},{28,"LPDDR2"},{29,"LPDDR3"},{30,"LPDDR4"},{34,"DDR5"},{35,"LPDDR5"}};
            return n.HasValue&&dict.TryGetValue((int)n.Value,out var v)?v:"";
        }
        static string Health(string s)=>s=="Healthy"?"Windows durumu: normal":s=="Warning"?"Windows durumu: uyarı":s=="Unhealthy"?"Windows durumu: sorun":"Disk sağlık durumu okunamadı";
        static string DiskMetric(IDictionary<string,object> row,string key,string unit,double minimum,double maximum)
        {
            var number=Data.Num(row,key);
            return number.HasValue&&number.Value>=minimum&&number.Value<=maximum&&Math.Floor(number.Value)==number.Value ?
                Data.Unit(number,unit,true):"";
        }
        public static Inventory Decode(string output)
        {
            var iv=new Inventory();
            var j=Data.Map(Data.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(output.Trim()))));
            if(!j.ContainsKey("cpu")||!j.ContainsKey("ram"))throw new InvalidDataException("Donanım yanıtı okunamadı.");
            foreach(var r in Data.Rows(Data.Get(j,"cpu")))
                iv.Add("cpu",Data.Str(r,"Name"),Data.Join(Data.Unit(Data.Num(r,"NumberOfCores"),"çekirdek"),Data.Unit(Data.Num(r,"NumberOfLogicalProcessors"),"iş parçacığı"),Data.Str(r,"SocketDesignation")));
            foreach(var r in Data.Rows(Data.Get(j,"gpu")))
                iv.Add("gpu",Data.Str(r,"Name"),Data.Str(r,"DriverVersion"));
            foreach(var r in Data.Rows(Data.Get(j,"board")))
                iv.Add("board",Data.Join(Data.Str(r,"Manufacturer"),Data.Str(r,"Product")),Data.Str(r,"Version"));
            foreach(var r in Data.Rows(Data.Get(j,"bios")))
                iv.Add("bios",Data.Str(r,"Manufacturer"),Data.Str(r,"SMBIOSBIOSVersion"));
            foreach(var r in Data.Rows(Data.Get(j,"system")))
            {
                iv.Add("system",Data.Join(Data.Str(r,"Manufacturer"),Data.Str(r,"Model")));
                var bytes=Data.Num(r,"TotalPhysicalMemory");
                iv.RamTotal=bytes>0?Math.Round(bytes.Value/1073741824,2):(double?)null;
                iv.RamTotalIsSystem=iv.RamTotal>0;
            }
            var caps=new List<double?>();
            foreach(var r in Data.Rows(Data.Get(j,"ram")))
            {
                string name=Data.Join(Data.Str(r,"Manufacturer"),Data.Str(r,"PartNumber"));
                var cap=Data.Num(r,"Capacity");
                var gib=cap>0 ? Math.Round(cap.Value/1073741824,2):(double?)null;
                caps.Add(gib);
                var ddr=Ddr(Data.Num(r,"SMBIOSMemoryType"));
                if(ddr=="")ddr=Ddr(Data.Num(r,"MemoryType"));
                if(ddr!="")iv.RamTypes.Add(ddr);
                var speed=Data.Num(r,"ConfiguredClockSpeed");
                iv.Add("ram",name.Length==0?"Bellek modülü":name,Data.Join(ddr,Data.Unit(gib,"GB"),Data.Unit(speed>0?speed:Data.Num(r,"Speed"),"MT/s"),Data.Str(r,"DeviceLocator")));
            }
            if(caps.Count>0&&caps.All(x=>x.HasValue)){iv.RamTotal=caps.Sum(x=>x.Value);iv.RamTotalIsSystem=false;}
            if(iv.Parts["ram"].Count==0&&iv.RamTotal>0)iv.Add("ram","Kullanılabilir toplam",Data.Unit(iv.RamTotal,"GB")+" · DDR okunamadı");
            foreach(var r in Data.Rows(Data.Get(j,"disks")))
                AddDisk(iv,r,false);
            if(iv.Parts["disk"].Count==0)
                foreach(var r in Data.Rows(Data.Get(j,"fallback")))
                    AddDisk(iv,r,true);
            foreach(var k in new[]{"display","net","audio","usb","battery"})
                foreach(var r in Data.Rows(Data.Get(j,k)).Take(150))
                {
                    string d=k=="display"&&Data.Num(r,"ScreenWidth")>0&&Data.Num(r,"ScreenHeight")>0
                        ? Data.Str(r,"ScreenWidth")+" × "+Data.Str(r,"ScreenHeight")
                        : k=="battery"?Data.Unit(Data.Num(r,"EstimatedChargeRemaining"),"% şarj",true):"";
                    iv.Add(k,Data.Str(r,"Name"),d);
                }
            return iv;
        }
        static void AddDisk(Inventory iv,IDictionary<string,object> r,bool fallback)
        {
            var cap=Data.Num(r,"Size")/1e9;string name=Data.Str(r,fallback?"Model":"Name");
            string bus=Data.Str(r,fallback?"InterfaceType":"Bus");
            if(iv.Parts["disk"].Count>=300||(name.Length==0&&!(cap>0)))return;
            if(cap>0)iv.DiskSizes.Add(Tuple.Create(cap.Value,bus));
            var metrics=Data.Join(DiskMetric(r,"Temperature","°C",1,150),
                DiskMetric(r,"Wear","% tahmini yıpranma",0,255),DiskMetric(r,"Hours","saat",0,65535));
            // Each physical-disk row is distinct, even when model, size, and counters match.
            iv.Parts["disk"].Add(Tuple.Create(name.Length==0?"Disk modeli okunamadı":name,
                Data.Join(Data.Unit(cap,"GB"),Data.Str(r,fallback?"MediaType":"Media"),bus,
                    Health(Data.Str(r,"Health")),metrics.Length>0?metrics:"Disk sayaçları okunamadı")));
        }
        static string Quote(string value)
        {
            return "\""+Regex.Replace(value,@"(\\*)""|\\+$",m=>m.Value.EndsWith("\"") ? new string('\\',m.Groups[1].Length*2+1)+"\"" : m.Value+m.Value)+"\"";
        }
        public static async Task<Inventory> ScanAsync(CancellationToken token)
        {
            var ps=Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe");
            if(!File.Exists(ps))throw new IOException("Windows PowerShell bulunamadı.");
            using(var p=new Process { StartInfo=new ProcessStartInfo(ps,"-NoLogo -NoProfile -NonInteractive -Command "+Quote(Data.ReadAsset("Scan.txt")))
                {UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true}})
            {
                token.ThrowIfCancellationRequested();
                if(!p.Start())throw new IOException("Donanım sorgusu başlatılamadı.");
                using(token.Register(()=>{try{if(!p.HasExited)p.Kill();}catch(Exception){}}))
                {
                    var stdout=p.StandardOutput.ReadToEndAsync();
                    var stderr=p.StandardError.ReadToEndAsync();
                    if(!await Task.Run(()=>p.WaitForExit(75000)).ConfigureAwait(false))
                    {
                        try{p.Kill();}catch(Exception){}
                        throw new TimeoutException("Donanım taraması zaman aşımına uğradı.");
                    }
                    token.ThrowIfCancellationRequested();
                    var answer=await stdout.ConfigureAwait(false);
                    await stderr.ConfigureAwait(false);
                    if(p.ExitCode!=0||string.IsNullOrWhiteSpace(answer))throw new InvalidDataException("Windows donanım verisi bildirmedi.");
                    return Decode(answer);
                }
            }
        }
        public string Verdict(string cat,string expected,IDictionary<string,object> spec)
        {
            if(string.IsNullOrWhiteSpace(expected))return "İlan boş";
            if(cat=="psu"||cat=="case")return "Etiketten doğrula";
            if(Parts[cat].Count==0)return "Okunamadı";
            if(cat=="ram")
            {
                var capacity=Data.Num(spec,"capacity_gb");
                var m=Regex.Match(expected,@"\b(\d+)\s*GB\b",RegexOptions.IgnoreCase);
                if(!capacity.HasValue && m.Success)capacity=double.Parse(m.Groups[1].Value,CultureInfo.InvariantCulture);
                var ddr=Data.Str(spec,"ram_type");
                if(ddr=="")ddr=Regex.Match(expected,@"\b(?:LP)?DDR[1-6]X?\b",RegexOptions.IgnoreCase).Value;
                bool capacityRequested=capacity>0, ddrRequested=ddr!="";
                if(capacityRequested&&HasInstalledRamTotal&&Math.Abs(capacity.Value-RamTotal.Value)>Data.RamTolerance)return "Kapasite farklı";
                if(ddrRequested&&RamTypes.Count>0&&(RamTypes.Count!=1||!RamTypes.Contains(ddr)))return "DDR türü farklı";
                if(capacityRequested&&!HasInstalledRamTotal)return "Kapasite doğrulanamadı";
                if(ddrRequested&&RamTypes.Count==0)return "DDR doğrulanamadı";
                if(capacityRequested&&ddrRequested)return "Kapasite / DDR uyumlu";
                if(capacityRequested)return "Kapasite uyumlu";
                if(ddrRequested)return "DDR uyumlu";
                return "Elle doğrula";
            }
            if(cat=="cpu"||cat=="gpu")
            {
                var wanted=Data.NormalizeModel(expected,cat);
                var read=Parts[cat].Select(x=>Data.NormalizeModel(x.Item1,cat)).Where(x=>x!="").ToList();
                bool exact=Parts[cat].Any(x=>Data.Clean(x.Item1)==Data.Clean(expected));
                if(exact||wanted!=""&&read.Contains(wanted))
                    return cat=="gpu"&&(Data.Num(spec,"vram_gb")>0||Regex.IsMatch(expected,@"\b\d+\s*Gi?B\b",RegexOptions.IgnoreCase))?"Model uyumlu; VRAM doğrula":"Model uyumlu";
                if(wanted!=""&&read.Count>0)return "Beklenen model görünmüyor";
            }
            if(Parts[cat].Any(x=>Data.Clean(x.Item1)==Data.Clean(expected)))return "Model uyumlu";
            if(cat=="disk"&&Data.Num(spec,"capacity_gb") is double sz&&sz>0&&DiskSizes.Any(x=>Data.InternalBuses.Contains(x.Item2)&&Math.Abs(x.Item1-sz)<=sz*Data.DiskTolerance))
                return "Kapasite uyumlu; modeli doğrula";
            return "Elle doğrula";
        }
    }
}
