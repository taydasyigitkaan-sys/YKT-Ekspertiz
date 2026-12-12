from __future__ import annotations
import json, os, platform, re, shutil, subprocess, threading
from pathlib import Path

UNKNOWN="Okunamadı"
DDR={20:"DDR",21:"DDR2",22:"DDR2 FB-DIMM",24:"DDR3",26:"DDR4",27:"LPDDR",28:"LPDDR2",29:"LPDDR3",30:"LPDDR4",34:"DDR5",35:"LPDDR5",36:"HBM3"}
def gib(v): return round(int(v)/1024**3,2) if str(v).isdigit() and int(v)>0 else None
def gb(v): return round(int(v)/10**9,1) if str(v).isdigit() and int(v)>0 else None
def units(v,unit): return f"{v:g} {unit}" if isinstance(v,(float,int)) and not isinstance(v,bool) and v>0 else ""
def arr(x): return x if isinstance(x,list) else [x] if isinstance(x,dict) else []
def pick(d,*keys): return next((str(d[k]).strip() for k in keys if d.get(k) not in (None,"","Unknown","unknown","Not Specified","N/A","None",0)), "")
def join(*s): return " · ".join(str(x) for x in s if x not in ("",None))
def fd(p):
    try: return Path(p).read_text(errors="replace").strip()
    except OSError: return ""

class Commands:
    def __init__(self):
        self.lock=threading.Lock(); self.procs=set(); self.stopped=False
    def close(self):
        with self.lock:
            self.stopped=True
            for p in self.procs:
                try: p.kill()
                except OSError: pass
    def run(self,args,timeout=12):
        env=dict(os.environ); env["LC_ALL"]="C"
        with self.lock:
            if self.stopped: raise RuntimeError("Tarama durduruldu.")
            p=subprocess.Popen(args,stdout=subprocess.PIPE,stderr=subprocess.DEVNULL,env=env,
                creationflags=getattr(subprocess,"CREATE_NO_WINDOW",0) if os.name=="nt" else 0)
            self.procs.add(p)
        try:
            try: out,_=p.communicate(timeout=timeout)
            except subprocess.TimeoutExpired:
                p.kill(); p.communicate(); return ""
            return out.decode("utf-8-sig","replace")
        finally:
            with self.lock: self.procs.discard(p)
    def query(self,args,timeout=12):
        try: return self.run(args,timeout)
        except OSError: return ""
    def js(self,args,timeout=12):
        try: return json.loads(self.query(args,timeout))
        except ValueError: return {}

class Result:
    def __init__(self):
        self.parts={k:[] for k in ["cpu","gpu","motherboard","ram","storage","psu","case","bios","net","audio","display","usb","battery","system"]}
        self.notes=[]; self.ram_total=None; self.ram_total_is_system=False; self.disk_sizes=[]; self.ram_types=set()
    def add(self,key,name,detail="",*,unique=True):
        name=str(name or "").strip()
        if name and (not unique or [name,str(detail or "")] not in self.parts[key]) and len(self.parts[key])<300:
            self.parts[key].append([name,str(detail or "")])
    def installed_ram_total(self):
        if not self.ram_total or self.ram_total_is_system:return None
        if any(n=="Kullanılabilir toplam" or "Kullanılabilir toplam" in d or d=="Modül türü okunamadı"
               for n,d in self.parts["ram"]):return None
        return self.ram_total
    def ram(self,name,typ,capacity,speed="",slot=""):
        if typ: self.ram_types.add(typ.upper())
        self.add("ram",name or "Bellek modülü",join(typ,units(capacity,"GB"),speed,slot))
    def disk(self,name,capacity,media,bus,health="",extra=""):
        if (not name and not capacity) or len(self.parts["storage"])>=300:return
        self.add("storage",name or "Disk modeli okunamadı",join(units(capacity,"GB"),media,bus,health,extra),unique=False)
        if capacity: self.disk_sizes.append((capacity,bus))

def disk_metric(value, unit, low, high):
    if type(value) in (int,float) and low<=value<=high and int(value)==value:
        return f"{int(value)} {unit}"
    return ""

def disk_smart(data):
    def section(data, key):
        value=data.get(key) if isinstance(data,dict) else None
        return value if isinstance(value,dict) else {}
    passed=section(data,"smart_status").get("passed")
    health="SMART uyarı bildirmedi" if passed is True else "SMART uyarısı" if passed is False else "Disk sağlık durumu okunamadı"
    wear=section(data,"nvme_smart_health_information_log").get("percentage_used")
    fields=join(disk_metric(section(data,"temperature").get("current"),"°C",-40,150),
                "255+ % tahmini yıpranma" if type(wear) in (int,float) and wear==255 else disk_metric(wear,"% tahmini yıpranma",0,254),
                disk_metric(section(data,"power_on_time").get("hours"),"saat",0,10**8))
    return health,fields or "Disk sayaçları okunamadı"

WIN=(Path(__file__).resolve().parent.parent/"Ortak"/"Windows_Sorgusu.txt").read_text(encoding="utf-8")

def windows(c,r):
    import base64
    exe=Path(os.environ.get("SystemRoot",r"C:\Windows"))/"System32/WindowsPowerShell/v1.0/powershell.exe"
    try:
        if not exe.is_file(): raise ValueError("PowerShell bulunamadı")
        d=json.loads(base64.b64decode(c.query([str(exe),"-NoProfile","-NonInteractive","-Command",WIN],70).strip(),validate=True))
        if not isinstance(d,dict): raise ValueError()
    except (ValueError,UnicodeError):
        r.notes.append("Windows donanım sorgusu tamamlanamadı veya zaman aşımına uğradı."); return
    for x in arr(d.get("cpu")): r.add("cpu",pick(x,"Name"),join(pick(x,"NumberOfCores")+" çekirdek" if pick(x,"NumberOfCores") else "",pick(x,"NumberOfLogicalProcessors")+" iş parçacığı" if pick(x,"NumberOfLogicalProcessors") else "",pick(x,"SocketDesignation")))
    for x in arr(d.get("gpu")): r.add("gpu",pick(x,"Name"),join("Sürücü "+pick(x,"DriverVersion") if pick(x,"DriverVersion") else ""))
    for x in arr(d.get("board")): r.add("motherboard",join(pick(x,"Manufacturer"),pick(x,"Product")),pick(x,"Version"))
    for x in arr(d.get("bios")): r.add("bios",pick(x,"Manufacturer"),pick(x,"SMBIOSBIOSVersion"))
    for x in arr(d.get("system")):
        r.add("system",join(pick(x,"Manufacturer"),pick(x,"Model")))
        r.ram_total=gib(x.get("TotalPhysicalMemory"));r.ram_total_is_system=bool(r.ram_total)
    sticks=arr(d.get("ram"))
    capacities=[gib(x.get("Capacity")) for x in sticks]
    if capacities and all(capacities): r.ram_total=round(sum(capacities),2);r.ram_total_is_system=False
    for x in sticks:
        typ=DDR.get(x.get("SMBIOSMemoryType"),DDR.get(x.get("MemoryType"),""))
        speed=x.get("ConfiguredClockSpeed") or x.get("Speed")
        r.ram(join(pick(x,"Manufacturer"),pick(x,"PartNumber")),typ,gib(x.get("Capacity")),units(speed,"MT/s"),pick(x,"DeviceLocator"))
    if not r.parts["ram"] and r.ram_total: r.add("ram",units(r.ram_total,"GB"),"Modül türü okunamadı")
    for x in arr(d.get("disks")):
        health={"Healthy":"Windows durumu: normal","Warning":"Windows durumu: uyarı",
                "Unhealthy":"Windows durumu: sorun"}.get(pick(x,"Health"),"Disk sağlık durumu okunamadı")
        fields=join(disk_metric(x.get("Temperature"),"°C",1,150),disk_metric(x.get("Wear"),"% tahmini yıpranma",0,255),
                    disk_metric(x.get("Hours"),"saat",0,65535))
        r.disk(pick(x,"Name"),gb(x.get("Size")),pick(x,"Media"),pick(x,"Bus"),health,fields or "Disk sayaçları okunamadı")
    if not r.parts["storage"]:
        for x in arr(d.get("fallback")):
            r.disk(pick(x,"Model"),gb(x.get("Size")),pick(x,"MediaType"),pick(x,"InterfaceType"),
                   "Disk sağlık durumu okunamadı","Disk sayaçları okunamadı")
    for k in ("net","audio","display","usb","battery"):
        for x in arr(d.get(k)):
            detail=""
            if k=="display" and x.get("ScreenWidth") and x.get("ScreenHeight"): detail=f"{x['ScreenWidth']} × {x['ScreenHeight']}"
            if k=="battery" and isinstance(x.get("EstimatedChargeRemaining"),(int,float)): detail=f"%{x['EstimatedChargeRemaining']} şarj"
            r.add(k,pick(x,"Name"),detail)

def linux(c,r):
    u=c.js(["lscpu","-J"])
    fields={x.get("field","").rstrip(":"):str(x.get("data","")) for x in arr(u.get("lscpu"))}
    fallback=re.search(r"(?m)^model name\s*:\s*(.*)",fd("/proc/cpuinfo"))
    r.add("cpu",fields.get("Model name") or (fallback[1] if fallback else platform.machine()),join((fields.get("CPU(s)")+" mantıksal çekirdek") if fields.get("CPU(s)") else "",fields.get("Architecture")))
    root=Path("/sys/class/dmi/id")
    r.add("motherboard",join(fd(root/"board_vendor"),fd(root/"board_name")),fd(root/"board_version"))
    r.add("bios",fd(root/"bios_vendor"),fd(root/"bios_version"))
    r.add("system",join(fd(root/"sys_vendor"),fd(root/"product_name")))
    mem=re.search(r"(?m)^MemTotal:\s*(\d+)",fd("/proc/meminfo"))
    if mem: r.ram_total=round(int(mem[1])/1024**2,2);r.ram_total_is_system=bool(r.ram_total)
    dm=c.query(["dmidecode","--type","17"]) if shutil.which("dmidecode") else ""
    caps=[]
    for section in re.split(r"\nMemory Device\n",dm)[1:]:
        d=dict(re.findall(r"(?m)^\t([^:\n]+):[ \t]*([^\n]*)",section))
        m=re.fullmatch(r"(\d+)\s*(GB|MB)",d.get("Size",""))
        if not m: continue
        cap=int(m[1])/(1024 if m[2]=="MB" else 1); caps.append(cap)
        r.ram(join(pick(d,"Manufacturer"),pick(d,"Part Number")),pick(d,"Type"),cap,pick(d,"Configured Memory Speed","Speed"),pick(d,"Locator"))
    if caps: r.ram_total=round(sum(caps),2);r.ram_total_is_system=False
    if not r.parts["ram"] and r.ram_total:
        r.add("ram",units(r.ram_total,"GB"),"Kullanılabilir toplam; modül türü okunamadı")
        r.notes.append("Linux'ta DDR ve yuva ayrıntıları SMBIOS erişimine bağlı; uygulama sudo çalıştırmaz.")
    d=c.js(["lsblk","-J","-b","-d","-o","NAME,MODEL,SIZE,ROTA,TRAN,TYPE"])
    for x in arr(d.get("blockdevices")):
        if x.get("type")!="disk": continue
        name=str(x.get("name",""))
        sd={}
        if shutil.which("smartctl") and re.fullmatch(r"[a-zA-Z0-9_.-]+",name):
            sd=c.js(["smartctl","-H","-A","-j","/dev/"+name],4)
        health,extras=disk_smart(sd)
        rot=x.get("rota"); media="HDD" if rot in (True,1,"1") else "SSD/flash" if rot in (False,0,"0") else ""
        r.disk(pick(x,"model","name"),gb(x.get("size")),media,pick(x,"tran").upper(),health,extras)
    for line in c.query(["lspci"]).splitlines():
        m=re.match(r"\S+\s+(VGA compatible controller|3D controller|Display controller|Audio device|Ethernet controller|Network controller):\s*(.+)",line)
        if m: r.add("gpu" if m[1] in ("VGA compatible controller","3D controller","Display controller") else "audio" if m[1]=="Audio device" else "net",m[2])
    for x in c.query(["lsusb"]).splitlines():
        m=re.search(r"\bID [a-fA-F0-9]{4}:[a-fA-F0-9]{4}\s*(.*)",x)
        if m: r.add("usb",m[1] or "USB aygıtı")
    for line in c.query(["xrandr","--query"]).splitlines():
        if " connected " in line:
            m=re.search(r"\d+x\d+(?:\+\d+){2}",line); r.add("display",line.split()[0],m[0].split("+")[0] if m else "")
    for x in Path("/sys/class/power_supply").glob("BAT*"): r.add("battery",fd(x/"model_name") or x.name,join(fd(x/"status"),"%"+fd(x/"capacity") if fd(x/"capacity") else ""))

def mac(c,r):
    kinds=("SPHardwareDataType","SPMemoryDataType","SPDisplaysDataType","SPNVMeDataType","SPSerialATADataType","SPAudioDataType","SPUSBDataType","SPPowerDataType","SPNetworkDataType")
    d=c.js(["/usr/sbin/system_profiler","-json","-detailLevel","basic",*kinds],70)
    def walk(xs,depth=0):
        for x in arr(xs):
            yield x
            if depth<5: yield from walk(x.get("_items"),depth+1)
    for x in arr(d.get(kinds[0])):
        r.add("cpu",pick(x,"chip_type","cpu_type","processor_name"),pick(x,"number_processors"))
        r.add("system",join(pick(x,"machine_name"),pick(x,"machine_model")))
        r.add("bios","Apple firmware",pick(x,"boot_rom_version","os_loader_version"))
        m=re.search(r"([\d.]+)\s*GB",pick(x,"physical_memory"),re.I)
        if m:r.ram_total=float(m[1])
    for x in walk(d.get(kinds[1])):
        typ=pick(x,"dimm_type","memory_type","spmemory_memory_type")
        n=pick(x,"dimm_size","memory_size")
        m=re.search(r"([\d.]+)\s*GB",n,re.I)
        if typ or n:
            if typ.startswith("spmemory_"): typ=typ.removeprefix("spmemory_").upper()
            r.ram(pick(x,"dimm_part_number","_name"),typ,float(m[1]) if m else None,pick(x,"dimm_speed"),"")
    if not r.parts["ram"] and r.ram_total:r.add("ram",units(r.ram_total,"GB"),"DDR türü bildirilmedi")
    for x in arr(d.get(kinds[2])):
        r.add("gpu",pick(x,"sppci_model","_name"),join(pick(x,"spdisplays_vram","spdisplays_vram_shared"),pick(x,"spdisplays_metal")))
        for y in arr(x.get("spdisplays_ndrvs")): r.add("display",pick(y,"_name"),pick(y,"_spdisplays_resolution","spdisplays_resolution"))
    for kind,bus in [(kinds[3],"NVMe"),(kinds[4],"SATA")]:
        for x in walk(d.get(kind)):
            model=pick(x,"device_model","model","_name")
            size=gb(x.get("size_in_bytes") or x.get("device_size_in_bytes") or x.get("Bytes"))
            cap_text=pick(x,"size","device_size")
            if not size and cap_text:
                m=re.search(r"([\d.]+)\s*(TB|GB)",cap_text,re.I)
                if m:size=float(m[1])*(1000 if m[2].upper()=="TB" else 1)
            if size or pick(x,"device_model","model"):
                raw=pick(x,"smart_status","device_smart_status","spsata_smart_status")
                health={"verified":"SMART geçti","failing":"SMART uyarısı"}.get(raw.lower(),"Sağlık okunamadı")
                r.disk(model,size,"SSD" if bus=="NVMe" else "",bus,health,cap_text if not size else "")
    if not r.parts["storage"]:
        import plistlib
        def plist(args):
            try: return plistlib.loads(c.query(args).encode())
            except (ValueError,plistlib.InvalidFileException): return {}
        ds=plist(["/usr/sbin/diskutil","list","-plist","physical"])
        for x in arr(ds.get("AllDisksAndPartitions")):
            ident=pick(x,"DeviceIdentifier")
            if not re.fullmatch(r"disk[0-9]+",ident):continue
            item=plist(["/usr/sbin/diskutil","info","-plist",ident])
            smart=pick(item,"SMARTStatus").lower()
            health={"verified":"SMART geçti","failing":"SMART uyarısı"}.get(smart,"Sağlık okunamadı")
            solid=item.get("SolidState")
            r.disk(pick(item,"MediaName","DeviceModel") or ident,gb(item.get("TotalSize") or x.get("Size")),
                   "SSD/flash" if solid is True else "HDD" if solid is False else "",pick(item,"BusProtocol"),health)
    for k,kind in [("audio",kinds[5]),("usb",kinds[6])]:
        for x in walk(d.get(kind)): r.add(k,pick(x,"_name"),pick(x,"manufacturer"))
    for x in arr(d.get(kinds[7])):
        for y in arr(x.get("sppower_battery_health_info")): r.add("battery","Pil",join(pick(y,"sppower_battery_health"),pick(y,"sppower_battery_cycle_count")))
    for x in arr(d.get(kinds[8])):
        # Interface type only; service names may include user-provided labels.
        r.add("net",pick(x,"type","hardware"),pick(x,"interface"))
    r.notes.append("Apple Silicon'da bellek ortak olabilir; anakart/DDR bilgisi veya SMART her modelde sunulmaz.")

def scan(c,system=None):
    system=system or platform.system()
    r=Result()
    r.add("system",system,platform.release())
    f={"Windows":windows,"Linux":linux,"Darwin":mac}.get(system)
    if f:f(c,r)
    else:r.notes.append("Bu işletim sistemi desteklenmiyor.")
    r.notes.append("Güç kaynağı ve kasa modeli standart yazılım sorgularıyla genellikle belirlenemez.")
    return r
