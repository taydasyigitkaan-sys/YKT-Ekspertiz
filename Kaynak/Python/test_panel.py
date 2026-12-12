"""Guided checks. Signal measurements in the Windows EXE use native APIs."""
import json
import queue
import sys
import threading
import time
import tkinter as tk
from tkinter import ttk
from pathlib import Path
from extras import CHECKS, STATES, pixel_outcome
from donanim import Commands, scan

STEPS=json.loads((Path(__file__).resolve().parent.parent/"Ortak"/"test-adimlari.json").read_text(encoding="utf-8"))
BG="#0b1524"; PANE="#13263a"; TEXT="#eef6fb"; MINT="#79f2c4"

class TestPanel:
    def __init__(self,app):
        self.app=app;self.keys=list(CHECKS);self.index=0;self.closed=False;self.busy=False;self.usb=None
        self.w=tk.Toplevel(app.root,bg=BG);self.w.title("YKT Ekspertiz | Alım testleri");self.w.transient(app.root)
        self.w.geometry("700x432");self.w.minsize(620,410);self.w.protocol("WM_DELETE_WINDOW",self.close)
        self.w.bind("<Escape>",lambda _:self.close())
        self.cmd=Commands()
        frame=tk.Frame(self.w,bg=BG,padx=12,pady=10);frame.pack(fill="both",expand=True)
        top=tk.Frame(frame,bg=BG);top.pack(fill="x")
        tk.Label(top,text="YKT  /  ALIM TESTLERİ",bg=BG,fg=MINT).pack(side="left")
        self.auto=ttk.Button(top,text="Otomatik tara",command=lambda:self.measure("auto"));self.auto.pack(side="right")
        tabs=tk.Frame(frame,bg=BG);tabs.pack(fill="x",pady=(8,4))
        self.tabs=[]
        for i,name in enumerate(("Ekran","USB","Ses / mikrofon","Ağ","Pil","Kasa")):
            b=ttk.Button(tabs,text=name,command=lambda i=i:self.go(i))
            b.pack(side="left",expand=True,fill="x",padx=2);self.tabs.append(b)
        self.title=tk.Label(frame,bg=BG,fg=MINT,font=("TkDefaultFont",17,"bold"),anchor="w");self.title.pack(fill="x",pady=5)
        self.details=tk.Label(frame,bg=BG,fg=TEXT,anchor="nw",justify="left",wraplength=590,height=3)
        self.details.pack(fill="x",pady=3)
        frame.bind("<Configure>",lambda e:self.details.configure(wraplength=max(450,e.width-32)))
        bar=tk.Frame(frame,bg=BG);bar.pack(fill="x")
        self.action=ttk.Button(bar,command=self.act);self.action.pack(side="left")
        self.next_usb=ttk.Button(bar,text="2. Taktım, karşılaştır",command=lambda:self.measure("usb-compare"));self.next_usb.pack(side="left")
        nav=tk.Frame(frame,bg=BG);nav.pack(side="bottom",fill="x")
        self.back=ttk.Button(nav,text="← Geri",command=lambda:self.go(self.index-1));self.back.pack(side="left")
        self.next=ttk.Button(nav,command=lambda:self.close() if not self.key else self.go(self.index+1));self.next.pack(side="right")
        self.verdict_buttons=[]
        for k in ("passed","issue"):
            b=ttk.Button(nav,text=STATES[k],command=lambda k=k:self.mark(k));b.pack(side="left",padx=3);self.verdict_buttons.append(b)
        self.status=tk.Label(frame,bg=BG,fg=TEXT,anchor="w");self.status.pack(side="bottom",fill="x",pady=5)
        self.evidence=tk.Label(frame,bg=PANE,fg=TEXT,justify="left",wraplength=570,anchor="w",padx=8)
        self.evidence.pack(fill="both",expand=True,pady=6)
        self.events=queue.Queue();self.w.grab_set();self.render();self.w.after(80,self.poll)
    @property
    def key(self):return self.keys[self.index] if self.index<len(self.keys) else ""
    def go(self,index):
        if not self.busy:
            self.index=max(0,min(len(self.keys),index));self.render()
    def mark(self,status):
        if self.key and not self.busy:
            self.app.check_vars[self.key].set(STATES[status]);self.go(self.index+1)
    def render(self):
        key=self.key
        self.title.configure(text=f"{self.index+1} / {len(self.keys)}    {CHECKS[key]}" if key else "Test özeti")
        desc=STEPS.get(key,"Sonuçlar rapora yazılır. Otomatik okuma fiziksel sağlamlık onayı değildir.")
        if key=="audio":desc="Test sinyalini dinle. Python sürümünde mikrofonu işletim sisteminin ses giriş göstergesinde elle kontrol et."
        self.details.configure(text=desc)
        self.action.configure(text={"display":"Renk testini aç","usb":"1. Önce aygıtları oku","network":"Ağ aygıtlarını oku","battery":"Pil durumunu oku","audio":"Test sesini çal"}.get(key,"—"))
        self.evidence.configure(text="Ölçüm sürüyor…" if self.busy else self.app.test_evidence.get(key or "auto",self.app.test_evidence.get("auto-"+key,"Henüz ölçüm yok. Uygun değilse atla.")))
        self.status.configure(text="Elle verilen sonuç: "+self.app.check_vars[key].get() if key else "Elle işaretlenen: "+str(sum(v.get()!=STATES["unchecked"] for v in self.app.check_vars.values()))+"/6")
        self.next.configure(text="Atla →" if key else "Kapat")
        for b in self.tabs+[self.auto,self.next]:b.configure(state="disabled" if self.busy else "normal")
        self.back.configure(state="normal" if self.index and not self.busy else "disabled")
        for b in self.verdict_buttons:b.configure(state="normal" if key and not self.busy else "disabled")
        self.next_usb.configure(state="normal" if key=="usb" and self.usb is not None and not self.busy else "disabled")
        self.action.configure(state="normal" if key in ("display","usb","audio","network","battery") and not self.busy else "disabled")
    def record(self,key,value):
        self.app.test_evidence[key]=time.strftime("%d.%m %H:%M:%S")+" · "+value
    def act(self):
        key=self.key
        if key=="display":
            w=tk.Toplevel(self.w);w.attributes("-fullscreen",True);w.attributes("-topmost",True)
            shades=("white","black","red","green","blue");names=("Beyaz","Siyah","Kırmızı","Yeşil","Mavi");n=0
            text=tk.Label(w,bg="black",fg="white",padx=8,pady=5);text.place(x=12,y=12)
            def show():
                w.configure(bg=shades[n]);text.configure(text=f"{names[n]}  {n+1}/5   •   Boşluk / Tıkla: ileri   •   Esc: çık")
            def advance(_):
                nonlocal n
                n+=1
                if n==len(shades):w.destroy()
                else:show()
            for evt in ("<space>","<Right>","<Button-1>"):w.bind(evt,advance)
            w.bind("<Escape>",lambda _:w.destroy());show();w.grab_set();w.focus_force();self.w.wait_window(w)
            if not self.closed:
                self.w.grab_set();self.record(key,pixel_outcome(min(n+1,len(shades)),n==len(shades)));self.render()
        elif key=="audio":
            if sys.platform=="win32":
                import winsound
                winsound.PlaySound("SystemAsterisk",winsound.SND_ALIAS|winsound.SND_ASYNC)
            else:self.w.bell()
            self.record(key,"Sistem sesi istendi; duyulup duyulmadığını elle işaretle.");self.render()
        elif key in ("usb","network","battery"):self.measure(key)
    def measure(self,key):
        if self.busy:return
        if key=="usb":self.usb=None
        self.busy=True;self.render()
        def run():
            try:self.events.put((key,scan(self.cmd),None))
            except Exception as e:self.events.put((key,None,type(e).__name__))
        threading.Thread(target=run,daemon=True).start()
    def poll(self):
        if self.closed:return
        try:key,result,error=self.events.get_nowait()
        except queue.Empty:self.w.after(80,self.poll);return
        self.busy=False
        if error:self.record(key if key!="usb-compare" else "usb","Ölçüm alınamadı ("+error+").")
        elif not any(result.parts.values()):self.record(key if key!="usb-compare" else "usb","Sistem verisi okunamadı.")
        else:
            p=result.parts
            if key=="auto":
                self.record("auto"," · ".join(f"{k}: {len(p[k])}" for k in ("cpu","gpu","ram","storage","motherboard"))+" kayıt. Yük testi değil.")
                self.record("auto-usb",f"{len(p['usb'])} aygıt kaydı. Fiziksel port sayısı değil.")
                self.record("auto-network",f"{len(p['net'])} ağ aygıtı bildirildi. Bağlantıyı ayrıca elle doğrula.")
                self.record("auto-battery"," / ".join(" ".join(x) for x in p["battery"][:2]) or "Pil bilgisi bildirilmedi.")
                self.index=len(self.keys)
            elif key=="usb":
                self.usb=set(p["usb"]);self.record("usb",f"{len(self.usb)} kayıt; aygıtı tak ve yeniden oku.")
            elif key=="usb-compare":
                now=set(p["usb"]);added=now-self.usb;self.usb=now
                self.record("usb",("Yeni kayıt: "+", ".join(sorted(n for n,d in added)[:3])) if added else "Yeni model kaydı görünmedi. Aynı modelde aygıtlar ayırt edilemeyebilir.")
            elif key=="network":self.record(key,f"{len(p['net'])} ağ aygıtı bildirildi. Fiziksel bağlantı ve interneti ayrıca kontrol et.")
            else:self.record(key," / ".join(" ".join(x) for x in p[key][:2]) or "Pil bilgisi bildirilmedi.")
        self.render();self.w.after(80,self.poll)
    def close(self):
        self.closed=True;self.cmd.close();self.w.destroy()
