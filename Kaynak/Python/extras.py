import json
from model import ROOT,RULES,CATEGORIES,normalize,write_file
from report_store import read_json

CHECKS=RULES["alim_kontrolu"]
STATES=RULES["alim_durumlari"]
FILE="alim-kontrolu.json"

def load_checklist(folder=ROOT):
    d=read_json(folder/FILE,100_000)
    if d.get("schema")!=1:return {},""
    items=d.get("items") or {}
    return ({k:v for k,v in items.items() if k in CHECKS and isinstance(v,str) and v in STATES}
            if isinstance(items,dict) else {},str(d.get("note") or "")[:600])

def save_checklist(items,note,folder=ROOT):
    write_file(folder,FILE,json.dumps({"schema":1,"items":items,"note":note.strip()[:600]},ensure_ascii=False).encode(),replace=True)

def identities(r,key):
    names=[n.strip() for n,_ in r.parts[key] if n and n.strip()]
    if key=="ram":
        if not r.installed_ram_total():return []
        return [" · ".join(x for x in (f"{r.ram_total:g} GB"," / ".join(sorted(r.ram_types)),f"{len(names)} modül" if names else "") if x)]
    if key=="storage":return [n for n in names if n!="Disk modeli okunamadı"]
    return names

def compare(before,after):
    if before is None or after is None:return []
    changes=[]
    for key in RULES["karsilastirma_bilesenleri"]:
        old=identities(before,key);new=identities(after,key)
        if not old or not new:
            if old or new:changes.append(CATEGORIES[key]+": Bir taramada okunamadı; değişiklik doğrulanmadı.")
        elif sorted(map(normalize,old))!=sorted(map(normalize,new)):
            changes.append(CATEGORIES[key]+": "+" / ".join(old)+" → "+" / ".join(new))
    return changes

def pixel_outcome(shown, completed):
    return "5/5 renk gezildi. Ölü piksel sonucu gözle işaretlenir." if completed else f"Renk testi yarıda kapatıldı ({shown}/5 renk gösterildi)."
