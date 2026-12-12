using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;

namespace YktEkspertiz
{
    sealed class PixelRun
    {
        public const int Total=5;
        public int Shown{get;private set;}=1;
        public bool Completed{get;private set;}
        // The final advance means the user has actually reviewed the fifth color.
        public bool Advance()
        {
            if(Shown==Total){Completed=true;return false;}
            Shown++;
            return true;
        }
        public string Outcome=>Completed?"5/5 renk gezildi. Ölü piksel sonucu gözle işaretlenir.":
            "Renk testi yarıda kapatıldı ("+Shown+"/5 renk gösterildi).";
    }
    static class TestResults
    {
        public static string Stamp(string value,DateTime when)=>when.ToString("dd.MM HH:mm:ss")+" · "+value;
        public static string Battery(byte ac,byte flags,byte percent)
        {
            if(flags==255)return "Pil durumu okunamadı.";
            if((flags&128)!=0)return "Windows pil bildirmiyor (masaüstünde normal).";
            return (percent<=100?"Pil %"+percent:"Pil yüzdesi bilinmiyor")+" · "+
                (ac==1?"Adaptör bağlı":ac==0?"Adaptör bağlı değil":"Adaptör durumu bilinmiyor")+
                ((flags&8)!=0?" · Şarj oluyor":"");
        }
        public static string MicOpen(uint devices,uint code)
        {
            if(devices==0)return "Windows kullanılabilir mikrofon girişi bildirmiyor. Mikrofon bağlanınca yeniden dene.";
            if(code==0)return "";
            if(code==4)return "Mikrofon başka bir uygulamada kullanılıyor olabilir. Kapatıp yeniden dene.";
            if(code==32)return "Mikrofon bu ölçümün ses biçimini desteklemiyor.";
            return "Varsayılan mikrofon açılamadı (Windows kodu "+code+"). Ses girişini ve mikrofon iznini kontrol et.";
        }
        public static string UsbDelta(IDictionary<string,string> before,IDictionary<string,string> after)
        {
            var added=after.Where(x=>!before.ContainsKey(x.Key)).ToList();
            if(added.Count==0)return "Yeni USB aygıtı algılanmadı. Bu sonuç tek başına port arızası değildir.";
            var names=string.Join(", ",added.Select(x=>x.Value).Where(x=>!string.IsNullOrWhiteSpace(x)).Distinct().Take(3));
            return "Yeni USB kaydı: "+(names.Length>0?names+" ":"")+"("+added.Count+" kayıt).";
        }
        public static void CommitAuto(IDictionary<string,string> target,IDictionary<string,string> batch,CancellationToken cancellation,DateTime when)
        {
            cancellation.ThrowIfCancellationRequested();
            foreach(var row in batch)target[row.Key=="auto"?"auto":"auto-"+row.Key]=Stamp(row.Value,when);
        }
        public static void AppendReport(StringBuilder report,IDictionary<string,string> evidence)
        {
            if(evidence.Count==0)return;
            report.AppendLine().AppendLine("TEST ÖLÇÜMLERİ · Bu oturumdaki gözlemler");
            foreach(var entry in evidence)
            {
                var key=entry.Key;
                string label;
                if(key=="audio"&&(evidence.ContainsKey("mic")||evidence.ContainsKey("tone")))continue;
                if(key=="auto")label="Otomatik tarama";
                else if(key=="mic")label="Mikrofon";
                else if(key=="tone")label="Hoparlör";
                else if(key.StartsWith("auto-",StringComparison.Ordinal)&&Extras.CheckLabels.TryGetValue(key.Substring(5),out var auto))label=Convert.ToString(auto)+" (otomatik)";
                else if(Extras.CheckLabels.TryGetValue(key,out var manual))label=Convert.ToString(manual);
                else continue;
                report.AppendLine(label+": "+entry.Value);
            }
        }
    }
}
