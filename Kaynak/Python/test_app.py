import base64, pathlib, json, os, sys, tempfile, threading, time, unittest
from unittest.mock import patch
from donanim import Commands, Result, scan
from extras import compare, load_checklist, save_checklist
from report_store import load_scan, load_history, save_scan
from model import compatibility, get_catalog, make_report, model_key, parse_catalog, read_catalog, verdict, write_file

HERE=pathlib.Path(__file__).resolve().parent
class Mock:
    def __init__(self,kind,data): self.kind=kind; self.data=data
    def query(self,args,*_):
        if self.kind=="Windows" and "-Command" in args:
            return base64.b64encode(json.dumps(self.data).encode()).decode()
        return ""
    def js(self,args,*_):
        return self.data if self.kind=="Darwin" and "system_profiler" in args[0] else {}

class Tests(unittest.TestCase):
    def test_catalog(self):
        catalog,_=read_catalog()
        self.assertGreaterEqual(sum(map(len,catalog.values())),120)
        self.assertEqual(len(catalog),7)
        self.assertRaises(ValueError,parse_catalog,b'{"cpu":[]}')
        self.assertEqual(model_key("Intel Core i5-12400F","cpu"),"i512400f")
        self.assertEqual(model_key("RTX 4060 Ti 16 GB Laptop GPU","gpu"),"rtx4060tilaptop")
    def test_catalog_rejects_invalid_compatibility_fields_and_keeps_fallback(self):
        from copy import deepcopy
        raw=(HERE.parent/"Ortak"/"baslangic-katalog.json").read_bytes()
        data=json.loads(raw)
        self.assertEqual(sum(map(len,parse_catalog(raw).values())),126)
        for category,key,value in (("ram","capacity_gb","onaltı"),("ram","ram_type",{"bogus":"DDR5"}),
                                    ("motherboard","socket",{}),("gpu","vram_gb",True),
                                    ("cpu","model",123),("cpu","vendor","AMD\n")):
            mutated=deepcopy(data);mutated[category][0][key]=value
            with self.subTest(category=category,key=key):
                with self.assertRaises(ValueError):parse_catalog(json.dumps(mutated))
        data["cpu"].append(None)
        self.assertRaises(ValueError,parse_catalog,json.dumps(data))
        self.assertRaises(ValueError,parse_catalog,raw+b" "*3_000_000)
        with tempfile.TemporaryDirectory() as td:
            local=pathlib.Path(td)
            damaged=local/"katalog-guncel.json"
            damaged.write_text("["*2000,encoding="utf-8")
            (local/"katalog-baslangic.json").write_text("{",encoding="utf-8")
            catalog,name=read_catalog(local)
            self.assertEqual(sum(map(len,catalog.values())),126)
            self.assertEqual(name,"katalog-baslangic.json")

    def test_win_mock(self):
        d={"cpu":[{"Name":"AMD Ryzen 5 7600"}],"gpu":[{"Name":"NVIDIA GeForce RTX 4060"}],
           "ram":[{"Capacity":17179869184,"SMBIOSMemoryType":34,"ConfiguredClockSpeed":5600,"DeviceLocator":"A2"}],
           "disks":[{"Name":"Samsung 990","Size":1000200000000,"Bus":"NVMe","Media":"SSD","Health":"Healthy","Temperature":34,"Wear":2,"Hours":900}],
           "net":[{"Name":"Intel Ethernet"}]}
        with patch.object(pathlib.Path,"is_file",return_value=True):
            r=scan(Mock("Windows",d),"Windows")
        self.assertEqual(r.ram_total,16)
        self.assertIn("DDR5",r.parts["ram"][0][1]);self.assertIn("5600 MT/s",r.parts["ram"][0][1])
        self.assertIn("900 saat",r.parts["storage"][0][1])
        self.assertEqual(verdict("ram","32 GB DDR5",{},r),"Kapasite farklı")
        self.assertEqual(verdict("ram","16 GB DDR4",{},r),"DDR türü farklı")
        self.assertEqual(verdict("gpu","RTX 4060 Ti",{},r),"Beklenen model görünmüyor")
        self.assertEqual(verdict("psu","750W",{},r),"Elle doğrula")
        data=make_report(r,{"ram":"32 GB DDR5"},read_catalog()[0]).decode("utf-8-sig")
        self.assertIn("Kapasite farklı",data);self.assertIn("34 °C",data)
    def test_gpu_model_and_vram_are_distinct(self):
        r=Result()
        r.add("gpu","NVIDIA GeForce RTX 4060")
        status="Model uyumlu; VRAM doğrula"
        model="NVIDIA GeForce RTX 4060"
        self.assertEqual(verdict("gpu",model,{"vram_gb":8},r),status)
        self.assertEqual(verdict("gpu","RTX 4060 8 GiB",{},r),status)
        self.assertEqual(verdict("gpu","RTX 4060",{},r),"Model uyumlu")
        self.assertEqual(verdict("gpu","RTX 4060 Ti",{},r),"Beklenen model görünmüyor")
        catalog=read_catalog()[0]
        catalog["gpu"].append((model,{"vram_gb":8}))
        text=make_report(r,{"gpu":model},catalog).decode("utf-8-sig")
        self.assertIn(status,text)
        r.parts["gpu"]=[["NVIDIA GeForce RTX 4060 Laptop GPU",""]]
        self.assertEqual(verdict("gpu","RTX 4060 Mobile",{},r),"Model uyumlu")
        self.assertEqual(verdict("gpu","RTX 4060 8 GiB Mobile",{},r),status)
        self.assertEqual(verdict("gpu","RTX 4060",{},r),"Beklenen model görünmüyor")

    def test_system_memory_does_not_override_ram_verdict(self):
        d={"system":[{"Manufacturer":"Test","TotalPhysicalMemory":16642998272}],
           "ram":[{"Capacity":8589934592,"SMBIOSMemoryType":34,"DeviceLocator":"A1"},
                  {"SMBIOSMemoryType":34,"DeviceLocator":"A2"}]}
        with patch.object(pathlib.Path,"is_file",return_value=True):
            incomplete=scan(Mock("Windows",d),"Windows")
            d["ram"][1]["Capacity"]=8589934592
            complete=scan(Mock("Windows",d),"Windows")
        self.assertEqual(incomplete.ram_total,15.5)
        self.assertIsNone(incomplete.installed_ram_total())
        self.assertEqual(verdict("ram","16 GB DDR5",{},incomplete),"Kapasite doğrulanamadı")
        self.assertEqual(verdict("ram","16 GB DDR4",{},incomplete),"DDR türü farklı")
        self.assertEqual(verdict("ram","16 GB",{},complete),"Kapasite uyumlu")
        self.assertEqual(verdict("ram","DDR5",{},complete),"DDR uyumlu")
        self.assertEqual(verdict("ram","32 GB",{},complete),"Kapasite farklı")
        self.assertEqual(verdict("ram","16 GB DDR5",{},complete),"Kapasite / DDR uyumlu")
        complete.ram_types.clear()
        self.assertEqual(verdict("ram","16 GB DDR5",{},complete),"DDR doğrulanamadı")
        with tempfile.TemporaryDirectory() as td:
            folder=pathlib.Path(td)/"Ekspertiz Rapor"
            save_scan(incomplete,"2026-12-12T12:00:00Z",folder)
            loaded=load_scan(folder)[0]
            self.assertIsNone(loaded.installed_ram_total())
            text=make_report(loaded,{"ram":"16 GB DDR5"},read_catalog()[0]).decode("utf-8-sig")
            self.assertIn("15.5 GB kullanılabilir; takılı toplam doğrulanamadı.",text)
            self.assertIn("Kapasite doğrulanamadı",text)

    def test_mac_mock(self):
        d={"SPHardwareDataType":[{"chip_type":"Apple M3 Pro","physical_memory":"18 GB","serial_number":"SECRET"}],
           "SPMemoryDataType":[{"memory_type":"LPDDR5","memory_size":"18 GB"}],
           "SPDisplaysDataType":[{"sppci_model":"Apple M3 Pro","spdisplays_ndrvs":[{"_name":"Liquid Retina","spdisplays_resolution":"3024 x 1964"}]}],
           "SPNVMeDataType":[{"_items":[{"device_model":"APPLE SSD","size_in_bytes":512000000000,"smart_status":"Verified"}]}]}
        r=scan(Mock("Darwin",d),"Darwin")
        self.assertEqual(r.ram_total,18);self.assertEqual(r.ram_types,{"LPDDR5"})
        self.assertIn("SMART geçti",r.parts["storage"][0][1])
        self.assertEqual(r.parts["display"][0][0],"Liquid Retina")
        self.assertNotIn("SECRET",make_report(r,{},read_catalog()[0]).decode())
    def test_linux_mock(self):
        class L:
            def query(self,args,*_): return "01:00.0 VGA compatible controller: NVIDIA Test GPU" if args==["lspci"] else ""
            def js(self,args,*_):
                if args[0]=="lscpu":return {"lscpu":[{"field":"Model name:","data":"AMD Ryzen 5 5600"}]}
                if args[0]=="lsblk":return {"blockdevices":[{"type":"disk","name":"nvme0n1","model":"Örnek NVMe","size":1000200000000,"rota":False,"tran":"nvme"}]}
                return {}
        with patch("donanim.shutil.which",return_value=None):
            r=scan(L(),"Linux")
        self.assertEqual(r.parts["cpu"][0][0],"AMD Ryzen 5 5600")
        self.assertIn("SSD/flash",r.parts["storage"][0][1])
        self.assertEqual(r.parts["gpu"][0][0],"NVIDIA Test GPU")
    def test_compatibility(self):
        c,_=read_catalog()
        a=next(n for n,m in c["cpu"] if m.get("socket")=="AM5")
        b=next(n for n,m in c["motherboard"] if m.get("socket")=="LGA1700")
        self.assertIn("≠",compatibility({"cpu":a,"motherboard":b},c)[0])
        self.assertEqual(compatibility({"cpu":"elle girildi","motherboard":b},c),[])
    def test_recent_history_and_manual_checks(self):
        with tempfile.TemporaryDirectory() as td:
            folder=pathlib.Path(td)/"Ekspertiz Rapor"
            before=Result();before.ram_total=16
            before.ram("Test", "DDR5", 16)
            before.disk("Test NVMe",500,"SSD","NVMe","37 °C")
            after=Result();after.ram_total=32
            after.ram("Test", "DDR5", 32)
            after.disk("Test NVMe",500,"SSD","NVMe","54 °C")
            save_scan(before,"2026-12-11T20:01:00Z",folder)
            self.assertIsNone(load_scan(folder,True))
            save_scan(after,"2026-12-11T20:02:00Z",folder)
            old,stamp=load_scan(folder,True)
            new,new_stamp=load_scan(folder)
            self.assertEqual((stamp,new_stamp),("2026-12-11T20:01:00Z","2026-12-11T20:02:00Z"))
            self.assertEqual(compare(old,new),["Bellek (RAM): 16 GB · DDR5 · 1 modül → 32 GB · DDR5 · 1 modül"])
            save_checklist({"usb":"issue","audio":"passed"},"Test notu",folder)
            states,note=load_checklist(folder)
            report=make_report(new,{},read_catalog()[0],history=compare(old,new),checklist=states,note=note).decode("utf-8-sig")
            self.assertIn("USB bağlantıları: Sorun var",report)
            self.assertIn("Alıcı notu: Test notu",report)
            self.assertNotIn("SDK",str(folder))
    def test_closing_kills_command(self):
        c=Commands();out=[];t=threading.Thread(target=lambda:out.append(c.run([sys.executable,"-c","import time;time.sleep(20)"])))
        t.start()
        end=time.monotonic()+2
        while not c.procs and time.monotonic()<end:time.sleep(.015)
        self.assertTrue(c.procs)
        c.close()
        t.join(3)
        self.assertFalse(t.is_alive()); self.assertFalse(c.procs)
        self.assertRaises(RuntimeError,c.run,[sys.executable,"-V"])
    def test_guided_evidence_and_skipped_verdicts(self):
        from extras import pixel_outcome
        for n in range(1,6):
            self.assertIn(f"yarıda kapatıldı ({n}/5",pixel_outcome(n,False))
        self.assertIn("5/5 renk gezildi",pixel_outcome(5,True))
        result=Result()
        result.add("cpu","Test CPU","")
        report=make_report(result,{},read_catalog()[0],checklist={},
            evidence={"display":pixel_outcome(2,False),"usb":"Elle kıyas",
                      "auto-usb":"2 aygıt", "auto-battery":"Bildirilmedi",
                      "auto":"Tarandı","fixture-hidden":"Saklı"}).decode("utf-8-sig")
        self.assertIn("2/5",report)
        self.assertEqual(report.count("Denenmedi"),6)
        self.assertIn("USB bağlantıları: Elle kıyas",report)
        self.assertIn("USB bağlantıları (otomatik): 2 aygıt",report)
        self.assertNotIn("Saklı",report)

    def test_same_disk_models_and_smart_fields(self):
        from donanim import disk_smart
        self.assertEqual(disk_smart({"smart_status":{"passed":True}}),
                         ("SMART uyarı bildirmedi","Disk sayaçları okunamadı"))
        self.assertEqual(disk_smart({"smart_status":[True],"temperature":{"current":9000},
                                    "power_on_time":{"hours":True}}),
                         ("Disk sağlık durumu okunamadı","Disk sayaçları okunamadı"))
        for wear,label in ((0,"0 %"),(110,"110 %"),(255,"255+ %")):
            status,metrics=disk_smart({"smart_status":{"passed":False},"nvme_smart_health_information_log":{"percentage_used":wear},
                                       "power_on_time":{"hours":0},"temperature":{"current":35}})
            self.assertEqual(status,"SMART uyarısı")
            self.assertIn(label,metrics)
            self.assertIn("0 saat",metrics)
        r=Result()
        for _ in range(2):
            r.disk("Aynı model",500,"SSD","NVMe","Disk sağlık durumu okunamadı")
        with tempfile.TemporaryDirectory() as td:
            folder=pathlib.Path(td)/"Ekspertiz Rapor"
            save_scan(r,"2026-12-12T03:00:00Z",folder)
            loaded=load_scan(folder)[0]
            self.assertEqual(len(loaded.parts["storage"]),2)
            self.assertEqual(len(loaded.disk_sizes),2)
            text=make_report(loaded,{},read_catalog()[0]).decode("utf-8-sig")
            self.assertEqual(text.count("Aynı model"),2)

    def test_history_recovery(self):
        with tempfile.TemporaryDirectory() as td:
            folder=pathlib.Path(td)/"Ekspertiz Rapor"
            first,second=Result(),Result()
            first.add("cpu","Sağlam eski kayıt")
            second.add("cpu","Sağlam yeni kayıt")
            save_scan(first,"2026-12-12T05:00:00Z",folder)
            save_scan(second,"2026-12-12T06:00:00Z",folder)
            backup=folder/"onceki-tarama.json"
            current=folder/"son-tarama.json"
            expected=backup.read_bytes()
            for raw in (b"{truncated", bytes([255]), b"[]",
                        b'{"schema":1,"captured_at":"2026-12-12T06:00:00Z","parts":{}}'):
                current.write_bytes(raw)
                self.assertIsNone(load_scan(folder))
                active,old,recovered=load_history(folder)
                self.assertTrue(recovered)
                self.assertIsNone(old)
                self.assertEqual(active[0].parts["cpu"][0][0],"Sağlam eski kayıt")
                self.assertEqual(backup.read_bytes(),expected)
            text=make_report(active[0],{},read_catalog()[0],recovered=True).decode("utf-8-sig")
            self.assertIn("önceki sağlam tarama",text)
            save_scan(second,"2026-12-12T07:00:00Z",folder)
            self.assertEqual(backup.read_bytes(),expected)
            backup.write_text("[",encoding="utf-8")
            active,old,recovered=load_history(folder)
            self.assertFalse(recovered)
            self.assertIsNone(old)
            self.assertEqual(active[0].parts["cpu"][0][0],"Sağlam yeni kayıt")
            save_scan(first,"2026-12-12T08:00:00Z",folder)
            self.assertEqual(load_scan(folder,True)[0].parts["cpu"][0][0],"Sağlam yeni kayıt")
            self.assertFalse(list(folder.glob("*.tmp")))

    def test_local_only(self):
        with tempfile.TemporaryDirectory() as td:
            parent=pathlib.Path(td); folder=parent/"app"; folder.mkdir()
            p=write_file(folder,"YKT_Rapor.txt",b"report")
            self.assertEqual(p.parent,folder)
            self.assertRaises(OSError,write_file,parent/"missing"/"nested","YKT_Rapor.txt",b"data")
            self.assertRaises(ValueError,write_file,folder,"../wrong",b"data")
            write_file(folder,"katalog-guncel.json",(HERE.parent/"Ortak"/"baslangic-katalog.json").read_bytes(),replace=True)
            self.assertEqual(read_catalog(folder)[1],"katalog-guncel.json")
            self.assertEqual(sorted(x.name for x in folder.iterdir()),["YKT_Rapor.txt","katalog-guncel.json"])

if __name__=="__main__": unittest.main()
