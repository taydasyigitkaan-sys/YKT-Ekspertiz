from datetime import datetime as DT, timezone
from pathlib import Path
import json, math
from donanim import Result
from model import ROOT, CAT_KEYS, write_file

def time_utc(): return DT.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%S.%fZ")
def local_time(s,fmt="%d.%m %H:%M"):
    try:return DT.fromisoformat(s.replace("Z","+00:00")).astimezone().strftime(fmt)
    except (ValueError,AttributeError):return "—"

def save_scan(r,captured,folder=ROOT):
    d={"schema":1,"captured_at":captured,
       "parts":{k:[{"name":n,"detail":v} for n,v in rows] for k,rows in r.parts.items()},
       "ram_total_gb":r.ram_total,"ram_total_source":"system" if r.ram_total_is_system else None,"ram_types":sorted(r.ram_types),
       "disks":[{"capacity_gb":cap,"bus":bus} for cap,bus in r.disk_sizes]}
    raw=json.dumps(d,ensure_ascii=False,allow_nan=False).encode()
    old,current_raw=_read_scan(folder/"son-tarama.json")
    backup=load_scan(folder,True)
    if old and parse_capture(old[1])<parse_capture(captured) and (not backup or parse_capture(old[1])>parse_capture(backup[1])):
        write_file(folder,"onceki-tarama.json",current_raw,replace=True)
    write_file(folder,"son-tarama.json",raw,replace=True)

def parse_capture(value):
    if not isinstance(value,str):raise ValueError("Geçersiz tarama zamanı.")
    value=DT.fromisoformat(value.replace("Z","+00:00"))
    return (value if value.tzinfo is not None else value.replace(tzinfo=timezone.utc)).astimezone(timezone.utc)

def _read_scan(path):
    try:
        with path.open("rb") as f: raw=f.read(3_000_001)
        if len(raw)>3_000_000:return None,None
        value=decode_scan(json.loads(raw.decode("utf-8-sig")))
        return value,raw if value else None
    except (OSError,ValueError,OverflowError,RecursionError):
        return None,None

def load_history(folder=ROOT):
    current,previous=load_scan(folder),load_scan(folder,True)
    return (current,previous,False) if current else (previous,None,previous is not None)


def read_json(path,limit):
    if not path.is_file() or path.stat().st_size>limit:return {}
    d=json.loads(path.read_text(encoding="utf-8-sig"))
    return d if isinstance(d,dict) else {}

def load_scan(folder=ROOT,previous=False):
    return _read_scan(folder/("onceki-tarama.json" if previous else "son-tarama.json"))[0]

def decode_scan(d):
    if not isinstance(d,dict) or type(d.get("schema")) is not int or d["schema"]!=1:return None
    parse_capture(d.get("captured_at"))
    r=Result()
    parts=d.get("parts") or {}
    if not isinstance(parts,dict):return None
    for k,rows in parts.items():
        if k not in r.parts or not isinstance(rows,list):continue
        for row in rows[:300]:
            if isinstance(row,dict) and isinstance(row.get("name"),str) and isinstance(row.get("detail"),str):r.add(k,row["name"],row["detail"],unique=k!="storage")
    if not any(r.parts.values()):return None
    def numeric(value):
        return type(value) in (int,float) and 0<=value<=1e16 and math.isfinite(value)
    total=d.get("ram_total_gb")
    r.ram_total=total if numeric(total) else None
    r.ram_total_is_system=d.get("ram_total_source")=="system"
    types=d.get("ram_types")
    if isinstance(types,list):
        r.ram_types={x for x in types[:300] if isinstance(x,str) and 0<len(x)<17}
    disks=d.get("disks")
    if isinstance(disks,list):
        for x in disks[:300]:
            if isinstance(x,dict) and numeric(x.get("capacity_gb")) and x["capacity_gb"]>0:
                r.disk_sizes.append((x["capacity_gb"],str(x.get("bus") or "")))
    return r,d["captured_at"]


def save_selection(selection,folder=ROOT):
    write_file(folder,"son-ilan.json",json.dumps(selection,ensure_ascii=False).encode(),replace=True)

def load_selection(folder=ROOT):
    d=read_json(folder/"son-ilan.json",100_000)
    return {k:d[k][:180] for k in CAT_KEYS if isinstance(d.get(k),str)}
