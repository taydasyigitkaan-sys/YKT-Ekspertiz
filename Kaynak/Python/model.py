from __future__ import annotations
import json, re, sys, time, unicodedata
from pathlib import Path
from urllib.request import Request, urlopen
from urllib.parse import urlparse
from donanim import UNKNOWN

CATEGORIES={"cpu":"İşlemci","gpu":"Ekran kartı","motherboard":"Anakart","ram":"Bellek (RAM)","storage":"SSD / HDD","psu":"Güç kaynağı","case":"Kasa","bios":"BIOS / Firmware","net":"Ağ","audio":"Ses","display":"Ekran","usb":"USB / çevre birimi","battery":"Pil","system":"Sistem"}
CAT_KEYS=tuple(CATEGORIES)[:7]
CAT_URL="https://raw.githubusercontent.com/iBlessi/pc-builder-parts/main/pc-builder-parts.json"
CAT_SOURCE="TechFuelHQ PC Builder Parts Dataset · CC BY 4.0"
CAT_LIMIT=3_000_000
SOURCE_DIR=Path(__file__).resolve().parent
COMMON=SOURCE_DIR.parent/"Ortak"
ROOT=SOURCE_DIR.parents[1]/"Ekspertiz Rapor"
RULES=json.loads((COMMON/"kurallar.json").read_text(encoding="utf-8"))

def normalize(s):
    s=unicodedata.normalize("NFKD",str(s).casefold().replace("ı","i"))
    return " ".join(re.findall(r"[a-z0-9]+",s))

def parse_catalog(raw):
    if (len(raw.encode("utf-8")) if isinstance(raw,str) else len(raw))>CAT_LIMIT:
        raise ValueError("Katalog dosyası çok büyük.")
    d=json.loads(raw)
    if not isinstance(d,dict):raise ValueError("Katalog biçimi hatalı.")
    out={}
    for key in CAT_KEYS:
        rows=d.get(key)
        if not isinstance(rows,list) or not rows or len(rows)>6000:raise ValueError(f"Katalog alanı geçersiz: {key}")
        seen=set(); out[key]=[]
        for row in rows:
            if not isinstance(row,dict):raise ValueError("Geçersiz katalog satırı.")
            def text_field(key,max_len,required=False):
                value=row.get(key)
                if value is None and not required:return ""
                if (not isinstance(value,str) or len(value)>max_len or
                    any(unicodedata.category(ch)=="Cc" for ch in value) or (required and not value.strip())):
                    raise ValueError("Katalog alanı geçersiz: "+key)
                return value.strip()
            model=text_field("model",180,True)
            vendor=text_field("vendor",70)
            for name in ("socket","ram_type"):text_field(name,32)
            for name in ("capacity_gb","vram_gb"):
                value=row.get(name)
                if value is not None and (type(value) not in (int,float) or not 0<value<=1e9):
                    raise ValueError("Katalog sayısı geçersiz: "+name)
            row={k:v for k,v in row.items() if v is not None}
            row.update(model=model,vendor=vendor)
            title=(vendor+" "+model).strip()
            if normalize(title) in seen:continue
            seen.add(normalize(title)); out[key].append((title,row))
    return out

def write_file(root,name,raw,replace=False):
    if not name or Path(name).name!=name or name in {".",".."}:raise ValueError("Geçersiz hedef.")
    root.mkdir(parents=False,exist_ok=True)
    path=root/name
    if not replace:
        with path.open("xb") as f:f.write(raw)
    else:
        tmp=root/(".katalog-"+str(time.time_ns())+".tmp")
        try:
            with tmp.open("xb") as f:f.write(raw)
            tmp.replace(path)
        finally:
            if tmp.exists():tmp.unlink()
    return path

def read_catalog(root=ROOT):
    for name in ("katalog-guncel.json","katalog-baslangic.json"):
        try:
            p=root/name
            if name=="katalog-baslangic.json":p=COMMON/"baslangic-katalog.json"
            with p.open("rb") as f: return parse_catalog(f.read(CAT_LIMIT+1)),name
        except (OSError,ValueError,RecursionError): pass
    return {k:[] for k in CAT_KEYS},""

def get_catalog():
    request=Request(CAT_URL,headers={"Accept":"application/json","User-Agent":"YKT-Ekspertiz/0.5"})
    with urlopen(request,timeout=10) as response:
        loc=urlparse(response.geturl())
        if loc.scheme!="https" or loc.hostname!="raw.githubusercontent.com":raise ValueError("Katalog adresi doğrulanamadı.")
        blob=response.read(CAT_LIMIT+1)
    if len(blob)>CAT_LIMIT:raise ValueError("Katalog dosyası çok büyük.")
    return parse_catalog(blob),blob

def model_key(s,kind):
    n=normalize(s)
    pattern={"cpu":r"\b(?:i[3579] |ryzen [3579] |(?:core )?ultra [579] )\d{3,5}[a-z0-9]*\b|\bapple m[1-9](?: (?:pro|max|ultra))?\b",
             "gpu":r"\b(?:rtx|gtx|rx|arc) [a-z]?\d{3,5}(?:\s*(?:ti|super|xtx|xt|gre|ultra))*(?:(?: \d+\s?gi?b)? (?:laptop|mobile))?\b"}[kind]
    m=re.search(pattern,n)
    if not m:return ""
    label=re.sub(r"\bmobile$","laptop",m.group()) if kind=="gpu" else m.group()
    return re.sub(r"\s+","",re.sub(r"\b\d+\s?gi?b\b","",label))

def verdict(k,expected,meta,result):
    if result is None:return "Önce tara"
    if not expected.strip():return "İlan boş"
    if k in ("psu","case"):return "Elle doğrula"
    names=[n for n,_ in result.parts[k]]
    val=normalize(expected)
    if k=="ram":
        ct=meta.get("capacity_gb")
        if not isinstance(ct,(int,float)):
            m=re.search(r"(?i)\b(\d+)\s*GB\b",expected)
            ct=int(m[1]) if m else None
        typ=meta.get("ram_type","")
        if not typ:
            m=re.search(r"(?i)\b(?:LP)?DDR[1-6][X]?\b",expected)
            typ=m[0].upper() if m else ""
        total=result.installed_ram_total()
        if ct and total and abs(float(ct)-total)>RULES["ram_tolerans_gb"]:return "Kapasite farklı"
        if typ and result.ram_types and result.ram_types!={typ.upper()}:return "DDR türü farklı"
        if ct and not total:return "Kapasite doğrulanamadı"
        if typ and not result.ram_types:return "DDR doğrulanamadı"
        if ct and typ:return "Kapasite / DDR uyumlu"
        if ct:return "Kapasite uyumlu"
        if typ:return "DDR uyumlu"
        return "Elle doğrula"
    if not names:return UNKNOWN
    exact=val in map(normalize,names)
    if k in ("cpu","gpu"):
        ask=model_key(expected,k)
        found={model_key(n,k) for n in names}-{""}
        if exact or (ask and ask in found):
            if k=="gpu" and (meta.get("vram_gb") or re.search(r"\b\d+\s*gi?b\b",val)):
                return "Model uyumlu; VRAM doğrula"
            return "Model uyumlu"
        if k=="cpu" and ask and found and all(model_key(n,k) for n in names):return "Beklenen model görünmüyor"
        if k=="gpu" and ask and found:return "Beklenen model görünmüyor"
    if exact:return "Eşleşti"
    if k=="storage":
        n=normalize(str(meta.get("model") or expected))
        if n and len(n)>5 and any(n in normalize(x) for x in names):return "Model uyumlu"
        ct=meta.get("capacity_gb")
        internal=[sz for sz,bus in result.disk_sizes if bus.lower() in {b.lower() for b in RULES["dahili_disk_baglantilari"]}]
        if isinstance(ct,(int,float)) and any(abs(sz-ct)<=ct*RULES["disk_tolerans_orani"] for sz in internal):return "Kapasite uyumlu; modeli doğrula"
    return "Elle doğrula"

def make_report(result,selection,catalog,captured=None,history=None,checklist=None,note='',evidence=None,recovered=False):
    if result is None:raise ValueError("Önce donanımı tara.")
    now=time.strftime("%Y-%m-%d %H:%M:%S")
    lines=["YKT Ekspertiz v0.6.11"]
    if captured:lines.append(f"Son donanım taraması: {captured}")
    if recovered:lines.append("Kaynak: son kayıt okunamadı; önceki sağlam tarama gösteriliyor.")
    lines.extend([f"Rapor zamanı: {now}","","İLAN KARŞILAŞTIRMASI"])
    for k in CAT_KEYS:
        expected=selection.get(k,"")
        meta=dict(catalog[k]).get(expected,{})
        lines.append(f"{CATEGORIES[k]}: {expected or '—'} | {verdict(k,expected,meta,result)}")
    checks=compatibility(selection,catalog)
    if checks:lines+=["","KATALOG UYUM KONTROLÜ",*checks,"Soket/DDR eşitliği BIOS, QVL veya mekanik uyum garantisi değildir."]
    lines+=["","DONANIM"]
    for k,caption in CATEGORIES.items():
        lines.append(caption+":")
        if k=="ram" and result.ram_total and not result.installed_ram_total():
            lines.append(f"  {result.ram_total:g} GB kullanılabilir; takılı toplam doğrulanamadı.")
        lines += ["  "+n+(" | "+d if d else "") for n,d in result.parts[k]] or ["  Okunamadı"]
    if history is not None:
        lines+=["","ÖNCEKİ TARAMAYLA KIYAS",*(history or ["Karşılaştırılabilen parçalarda değişiklik yok."])]
    if checklist is not None:
        lines+=["","ALIM KONTROLÜ · Elle işaretlenen sonuçlar"]
        lines.extend(label+": "+RULES["alim_durumlari"].get(checklist.get(k),"Denenmedi") for k,label in RULES["alim_kontrolu"].items())
        if note.strip():lines.append("Alıcı notu: "+note.strip()[:600])
    if evidence:
        lines+=["","TEST ÖLÇÜMLERİ · Bu oturumdaki gözlemler"]
        labels=RULES["alim_kontrolu"]
        for k,v in evidence.items():
            label=("Otomatik tarama" if k=="auto" else labels.get(k)
                   or (labels[k[5:]]+" (otomatik)" if k.startswith("auto-") and k[5:] in labels else None))
            if label:lines.append(label+": "+v)
    lines+=["","NOTLAR",*result.notes,"Ön kontrol; performans veya donanım sağlığı garantisi değildir."]
    return ("\ufeff"+"\r\n".join(lines)+"\r\n").encode("utf-8")

def compatibility(selection,catalog):
    parts={k:dict(catalog[k]).get(selection.get(k,""),{}) for k in CAT_KEYS}
    pairs=(("cpu","socket","motherboard","socket","İşlemci / anakart soketi"),
           ("ram","ram_type","motherboard","ram_type","RAM / anakart DDR türü"))
    checks=[]
    for a,attr,b,other,label in pairs:
        av=parts[a].get(attr); bv=parts[b].get(other)
        if not isinstance(av,str) or not isinstance(bv,str) or not av.strip() or not bv.strip():continue
        if normalize(av)==normalize(bv):
            checks.append(f"{label}: {av} eşleşiyor")
        else:
            checks.append(f"{label}: {av} ≠ {bv}")
    return checks
