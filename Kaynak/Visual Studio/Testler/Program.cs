using System;
using System.IO;
using System.Text;
using System.Collections.Generic;
using System.Threading;
using YktEkspertiz;
static class Check
{
    static void Assert(bool c,string m){if(!c)throw new Exception(m);}
    static void Main(string[] args)
    {
        if(args.Length>0 && args[0]=="verify-python")
        {
            var py=ReportStore.LoadScan();
            Assert(py!=null && py.Item1.RamTotal==32 && py.Item1.RamTypes.Contains("DDR4"),"Python taraması C# ile okunamadı");
            Assert(py.Item1.Parts["disk"][0].Item1=="Test SSD","Ortak disk anahtarı");
            Assert(ReportStore.LoadSelection()["board"]=="Test B550","Ortak anakart anahtarı");
            Console.WriteLine("PASS: Python tarama ve ilan JSON dosyaları C# tarafından okundu.");
            return;
        }
        CheckCatalogValidation();
        CheckDiagnosticResults();
        CheckPhysicalDisks();
        var c=Catalog.Load();
        Assert(c.Count==126,"Catalog");
        var raw="{\"cpu\":[{\"Name\":\"Intel Core i5-12400F\"}],\"gpu\":[{\"Name\":\"NVIDIA GeForce RTX 4060\"}],\"ram\":[{\"Capacity\":17179869184,\"SMBIOSMemoryType\":34,\"ConfiguredClockSpeed\":5600}],\"disks\":[{\"Name\":\"Örnek NVMe\",\"Size\":1000200000000,\"Bus\":\"NVMe\",\"Media\":\"SSD\",\"Health\":\"Healthy\",\"Temperature\":35,\"Wear\":5,\"Hours\":902}]}";
        var x=Inventory.Decode(Convert.ToBase64String(Encoding.UTF8.GetBytes(raw)));
        Assert(x.RamTypes.Contains("DDR5") && x.RamTotal==16,"RAM okuma");
        Assert(x.Verdict("ram","32 GB DDR5",Data.Map(null))=="Kapasite farklı","RAM kapasite karşılaştırması");
        Assert(x.Verdict("ram","16 GB DDR4",Data.Map(null))=="DDR türü farklı","DDR karşılaştırması");
        Assert(x.Verdict("gpu","RTX 4060 Ti",Data.Map(null))=="Beklenen model görünmüyor","GPU varyantı");
        Assert(x.Parts["disk"][0].Item2.Contains("902 saat"),"SSD ayrıntısı");
        var stamp=new DateTime(2026,12,11,20,05,0,DateTimeKind.Utc);
        ReportStore.SaveScan(x,stamp);
        var roundtrip=ReportStore.LoadScan();
        Assert(roundtrip.Item2==stamp&&roundtrip.Item1.Parts["disk"][0].Item2.Contains("902 saat"),"Son tarama geri yükleme");
        var newer=Inventory.Decode(Convert.ToBase64String(Encoding.UTF8.GetBytes(raw.Replace("17179869184","34359738368").Replace("902","908"))));
        ReportStore.SaveScan(newer,stamp.AddMinutes(1));
        var previous=ReportStore.LoadScan(true);
        Assert(previous!=null&&previous.Item1.RamTotal==16,"Önceki tarama saklanmadı");
        var changes=Extras.Compare(previous.Item1,newer);
        Assert(changes.Count==1&&changes[0].Contains("32 GB")&&!changes[0].Contains("908"),"Kalıcı donanım değişimi filtresi");
        Extras.SaveChecklist(new System.Collections.Generic.Dictionary<string,string>{{"usb","issue"},{"audio","passed"}},"Test notu");
        var check=Extras.LoadChecklist();
        Assert(check.Item1["usb"]=="issue"&&check.Item2=="Test notu","Kontrol listesi saklama");
        ReportStore.SaveSelection(new System.Collections.Generic.Dictionary<string,string>{{"board","Test B650"},{"disk","Test NVMe"}});
        Assert(ReportStore.LoadSelection()["disk"]=="Test NVMe","İlan geri yükleme");
        var file=Data.SaveReport("YKT Ekspertiz\r\nÖrnek rapor: 16 GB DDR5");
        try {
            Assert(Path.GetDirectoryName(file)==Data.Folder.TrimEnd(Path.DirectorySeparatorChar),"Rapor klasörü");
            var b=File.ReadAllBytes(file);Assert(b[0]==239&&b[1]==187&&b[2]==191,"UTF8 BOM");
            Assert(File.ReadAllText(file).Contains("Örnek rapor"),"Türkçe çıktı");
        } finally {File.Delete(file);}
        CheckHistoryRecovery(x,newer);
        CheckRamEvidence();
        CheckGpuEvidence();
        Console.WriteLine("PASS: katalog, donanım geçmişi, değişim filtresi, kontrol listesi, yerel TXT raporu");
    }





    static void CheckGpuEvidence()
    {
        var dv=new Inventory();
        dv.Parts["gpu"].Add(Tuple.Create("NVIDIA GeForce RTX 4060",""));
        var vram=new Dictionary<string,object>{{"vram_gb",8}};
        Assert(dv.Verdict("gpu","NVIDIA GeForce RTX 4060",vram)=="Model uyumlu; VRAM doğrula","Tam ad VRAM kanıtı değildir");
        Assert(dv.Verdict("gpu","RTX 4060 8 GiB",Data.Map(null))=="Model uyumlu; VRAM doğrula","İlandan GiB uyarısı");
        Assert(dv.Verdict("gpu","RTX 4060",Data.Map(null))=="Model uyumlu","Yalnız model");
        Assert(dv.Verdict("gpu","RTX 4060 Ti",vram)=="Beklenen model görünmüyor","Ti masaüstü farkı");
        dv.Parts["gpu"][0]=Tuple.Create("NVIDIA GeForce RTX 4060 Laptop GPU","");
        Assert(dv.Verdict("gpu","RTX 4060 Mobile",Data.Map(null))=="Model uyumlu","Mobile ve Laptop takma adları");
        Assert(dv.Verdict("gpu","RTX 4060 8 GiB Mobile",Data.Map(null))=="Model uyumlu; VRAM doğrula","Mobile VRAM uyarısı");
        Assert(dv.Verdict("gpu","RTX 4060",Data.Map(null))=="Beklenen model görünmüyor","Masaüstü adı ayrı tutulur");
        Console.WriteLine("PASS: GPU tam ad / VRAM, Mobile / Laptop ve Ti / masaüstü farkı");
    }
    static void CheckRamEvidence()
    {
        const string prefix="{\"cpu\":[],\"system\":[{\"Manufacturer\":\"Test\",\"TotalPhysicalMemory\":16642998272}],\"ram\":[";
        const string one="{\"Capacity\":8589934592,\"SMBIOSMemoryType\":34,\"DeviceLocator\":\"A1\"}";
        const string missing="{\"SMBIOSMemoryType\":34,\"DeviceLocator\":\"A2\"}";
        Inventory Mock(string modules)=>Inventory.Decode(Convert.ToBase64String(Encoding.UTF8.GetBytes(prefix+modules+"]}")));
        var partial=Mock(one+","+missing);
        var noModules=Mock("");
        var complete=Mock(one+","+one.Replace("A1","A2"));
        var noType=Mock(one.Replace(":34,",":0,")+","+one.Replace("A1","A2").Replace(":34,",":0,"));
        var spec=Data.Map(null);
        Assert(partial.RamTotal==15.5&&!partial.HasInstalledRamTotal,"Sistem toplamı takılı toplam değildir");
        Assert(partial.Verdict("ram","16 GB DDR5",spec)=="Kapasite doğrulanamadı","Kısmi kapasite fark sayılmamalı");
        Assert(noModules.Verdict("ram","16 GB",spec)=="Kapasite doğrulanamadı","Modül yokken sistem toplamı");
        Assert(partial.Verdict("ram","16 GB DDR4",spec)=="DDR türü farklı","Bilinen DDR farkı gizlenmemeli");
        Assert(complete.Verdict("ram","32 GB",spec)=="Kapasite farklı","Takılı toplam farklı");
        Assert(complete.Verdict("ram","16 GB",spec)=="Kapasite uyumlu","Belirtilmeyen DDR hakkında karar verme");
        Assert(complete.Verdict("ram","DDR5",spec)=="DDR uyumlu","Yalnız DDR seçildi");
        Assert(complete.Verdict("ram","16 GB DDR5",spec)=="Kapasite / DDR uyumlu","İki alan doğrulandı");
        Assert(noType.Verdict("ram","16 GB DDR5",spec)=="DDR doğrulanamadı","Eksik DDR");
        ReportStore.SaveScan(partial,new DateTime(2026,12,12,12,0,0,DateTimeKind.Utc));
        Assert(!ReportStore.LoadScan().Item1.HasInstalledRamTotal,"Kaydetme sonrası kapasitenin kaynağı korunmalı");
        Console.WriteLine("PASS: takılı / kullanılabilir RAM, DDR ve kapasite sonuçları, kayıt");
    }
    static void CheckCatalogValidation()
    {
        var raw=Data.ReadAsset("Parts.json");
        Catalog.Commit(raw);
        var path=Path.Combine(ReportStore.Folder,"katalog-guncel.json");
        foreach(var mutation in new[]{
            raw.Replace("\"capacity_gb\": 32","\"capacity_gb\": \"bilinmiyor\""),
            raw.Replace("\"ram_type\": \"DDR5\"","\"ram_type\": []"),
            raw.Replace("\"model\": \"Ryzen 5 9600X\"","\"model\": 123"),
            raw.Replace("\"cpu\": [","\"cpu\": [null,"),
            new string(' ',3000001)})
        {
            Assert(mutation!=raw,"Test mutasyonu dosyayı değiştirmedi");
            bool rejected=false;
            try{Catalog.Commit(mutation);}catch(InvalidDataException){rejected=true;}
            Assert(rejected&&File.ReadAllText(path)==raw,"Bozuk güncelleme geçerli dosyayı değiştirmemeli");
        }
        File.WriteAllText(path,"{");
        Assert(Catalog.Load().Count==126,"Bozuk yerel katalogda başlangıç listesi kullanılmalı");
        Catalog.Commit(raw);
        Console.WriteLine("PASS: katalog satır/alan/tip/boyut ve sağlam katalog geri dönüşü");
    }
    static void CheckHistoryRecovery(Inventory old,Inventory fresh)
    {
        var stamp=new DateTime(2026,12,12,6,0,0,DateTimeKind.Utc);
        ReportStore.SaveScan(old,stamp);
        ReportStore.SaveScan(fresh,stamp.AddMinutes(1));
        var initial=ReportStore.LoadHistory();
        Assert(initial.Item1.Item1.RamTotal==32&&initial.Item2.Item1.RamTotal==16&&!initial.Item3,"Geçerli geçmiş");
        var backup=Path.Combine(ReportStore.Folder,"onceki-tarama.json");
        var current=Path.Combine(ReportStore.Folder,"son-tarama.json");
        var verified=File.ReadAllText(backup);
        File.WriteAllText(current,"{yazma yarida kaldi");
        var recovered=ReportStore.LoadHistory();
        Assert(recovered.Item3&&recovered.Item1.Item1.RamTotal==16&&recovered.Item2==null,"Bozuk son kayıt: yedeği göster, kendisiyle kıyaslama");
        Assert(File.ReadAllText(backup)==verified,"Okuma yedeği değiştirmemeli");
        ReportStore.SaveScan(fresh,stamp.AddMinutes(2));
        Assert(File.ReadAllText(backup)==verified&&!ReportStore.LoadHistory().Item3,"Yeni tarama geçerli yedeği korumalı");
        File.WriteAllText(backup,"[");
        var validCurrent=ReportStore.LoadHistory();
        Assert(validCurrent.Item1.Item1.RamTotal==32&&validCurrent.Item2==null&&!validCurrent.Item3,"Bozuk yedek sağlam kaydı etkilememeli");
        ReportStore.SaveScan(old,stamp.AddMinutes(3));
        Assert(ReportStore.LoadScan(true).Item1.RamTotal==32,"Yeni tarama bozuk yedeği sağlam olanla yenilemeli");
        File.WriteAllText(current,"{\"schema\":1,\"captured_at\":\"2026-12-12T06:04:00Z\",\"parts\":{}}");
        Assert(ReportStore.LoadHistory().Item3&&ReportStore.LoadScan()==null,"Boş envanter geçerli sayılmamalı");
        Console.WriteLine("PASS: bozuk son kayıt ve yedek bağımsız, sağlam tarama yedeği korunuyor");
    }
    static void CheckPhysicalDisks()
    {
        const string disk="{\"Name\":\"Aynı SSD\",\"Size\":1000000000000,\"Bus\":\"NVMe\",\"Health\":\"Healthy\"}";
        Inventory Mock(string disks)=>Inventory.Decode(Convert.ToBase64String(Encoding.UTF8.GetBytes(
            "{\"cpu\":[],\"ram\":[],\"disks\":["+disks+"]}")));
        var one=Mock(disk);
        var two=Mock(disk+","+disk);
        Assert(two.Parts["disk"].Count==2&&two.DiskSizes.Count==2,"Aynı modelden iki fiziksel disk");
        Assert(Extras.Compare(one,two).Count==1,"İkinci aynı diskin eklenmesi geçmiş farkına girmeli");
        Assert(one.Parts["disk"][0].Item2.Contains("Windows durumu: normal")&&
               one.Parts["disk"][0].Item2.Contains("Disk sayaçları okunamadı"),"Windows durumu ile SMART verisi ayrı okunmalı");
        var fail=Mock("{\"Name\":\"Test\",\"Health\":\"Warning\",\"Wear\":999,\"Temperature\":65535,\"Hours\":-1}").Parts["disk"][0].Item2;
        Assert(fail.Contains("Windows durumu: uyarı")&&fail.Contains("Disk sayaçları okunamadı")&&!fail.Contains("65535"),"Geçersiz sayaç");
        var fresh=Mock("{\"Name\":\"Test\",\"Wear\":0,\"Temperature\":35,\"Hours\":0}").Parts["disk"][0].Item2;
        Assert(fresh.Contains("0 saat")&&fresh.Contains("0 % tahmini yıpranma")&&fresh.Contains("35 °C")&&
               fresh.Contains("Disk sağlık durumu okunamadı"),"Sıfır verisi ve bilinmeyen durum ayrımı");
        var stamp=new DateTime(2026,12,12,3,0,0,DateTimeKind.Utc);
        ReportStore.SaveScan(two,stamp);
        Assert(ReportStore.LoadScan().Item1.Parts["disk"].Count==2,"Aynı disk modeli kalıcı kayıtta kaybolmamalı");
        Console.WriteLine("PASS: aynı model iki SSD, eksik sayaç, geçersiz sayaç, sıfır sayaç, kayıt ve geçmiş");
    }
    static void CheckDiagnosticResults()
    {
        for(int shown=1;shown<=5;shown++)
        {
            var partial=new PixelRun();
            for(int i=1;i<shown;i++)Assert(partial.Advance(),"İleri gitmeli");
            Assert(partial.Shown==shown&&!partial.Completed&&partial.Outcome.Contains(shown+"/5"),"Erken kapama renk sayısı");
        }
        var full=new PixelRun();
        for(int i=1;i<5;i++)Assert(full.Advance(),"Son renge ilerle");
        Assert(!full.Advance()&&full.Completed&&full.Outcome.Contains("5/5 renk gezildi"),"Renk testi tamamlandı");
        Assert(TestResults.Battery(1,128,255).Contains("pil bildirmiyor"),"Pil yok");
        Assert(TestResults.Battery(1,255,255)=="Pil durumu okunamadı.","Pil bilinmiyor");
        Assert(TestResults.Battery(1,8,32).Contains("Şarj oluyor"),"Aktif şarj");
        Assert(TestResults.MicOpen(0,0).Contains("mikrofon girişi bildirmiyor"),"Mikrofon yok");
        Assert(TestResults.MicOpen(1,4).Contains("kullanılıyor olabilir"),"Mikrofon meşgul");
        Assert(TestResults.MicOpen(1,1).Contains("Windows kodu 1"),"Mikrofon diğer hata");
        Assert(TestResults.MicOpen(1,0)=="","Mikrofon açıldı");
        var before=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase){{"test-id","Sabit aygıt"}};
        var same=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase){{"TEST-ID","Sabit aygıt"}};
        Assert(TestResults.UsbDelta(before,same).Contains("tek başına port arızası değildir"),"USB değişiklik yok");
        same["new-id"]="Yeni aygıt";
        Assert(TestResults.UsbDelta(before,same).Contains("Yeni aygıt (1 kayıt)"),"USB eklenen aygıt");
        var evidence=new Dictionary<string,string>{{"usb","Elle kıyas"},{"mic","Giriş bulunamadı"},{"tone","Ton gönderildi"}};
        var batch=new Dictionary<string,string>{{"usb","2 USB aygıtı"},{"battery","Pil yok"},{"network","Ağ kapalı"},{"auto","Tarandı"}};
        using(var cts=new CancellationTokenSource())
        {
            cts.Cancel();
            bool cancelled=false;
            try{TestResults.CommitAuto(evidence,batch,cts.Token,new DateTime(2026,12,12));}
            catch(OperationCanceledException){cancelled=true;}
            Assert(cancelled&&evidence.Count==3&&!evidence.ContainsKey("auto-usb"),"İptal edilen tarama veri değiştirmemeli");
        }
        TestResults.CommitAuto(evidence,batch,CancellationToken.None,new DateTime(2026,12,12));
        Assert(evidence["usb"]=="Elle kıyas"&&evidence["auto-usb"].EndsWith("2 USB aygıtı"),"Otomatik tarama elle kıyası ezmemeli");
        evidence["skip-test-fixture"]="Gizli girdi";
        var report=new StringBuilder();
        TestResults.AppendReport(report,evidence);
        string output=report.ToString();
        Assert(output.Contains("USB bağlantıları: Elle kıyas")&&output.Contains("USB bağlantıları (otomatik)")&&
            output.Contains("Mikrofon: Giriş bulunamadı")&&output.Contains("Hoparlör: Ton gönderildi")&&
            !output.Contains("Gizli girdi"),"Ölçüm raporu ayrımı");
        Console.WriteLine("PASS: 5 erken renk kapanışı, tam renk turu, USB / pil / mikrofon durumları, iptal ve ölçüm ayrımı");
    }

}
