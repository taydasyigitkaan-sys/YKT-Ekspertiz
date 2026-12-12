#!/usr/bin/env python3
import sys
sys.dont_write_bytecode=True
import queue, threading, time, os, subprocess
from pathlib import Path
import tkinter as tk
from tkinter import ttk, messagebox
from donanim import Commands, UNKNOWN, scan
from test_panel import TestPanel
from extras import CHECKS, STATES, compare, load_checklist, save_checklist
from report_store import time_utc, local_time, save_scan, load_scan, load_history, save_selection, load_selection
from model import (CAT_KEYS,CATEGORIES,CAT_SOURCE,ROOT,get_catalog,make_report,
                   normalize,read_catalog,verdict,write_file,compatibility)

BG="#0b1524"; PANE="#13263a"; TEXT="#eef6fb"; MUTED="#b2c5d8"; ACCENT="#79f2c4"; HERO="#101f33"; LINE="#29465d"

class App:
    def __init__(self,root):
        self.root=root;self.commands=Commands();self.events=queue.Queue()
        self.closed=False;self.busy=set();self.result=None;self.scan_at=None;self.previous=None;self.recovered_history=False;self.only_diff=False;self.check_open=False
        self.catalog,self.catalog_name=read_catalog()
        root.title("YKT Ekspertiz")
        root.geometry("1100x764");root.minsize(810,690);root.configure(bg=BG)
        root.protocol("WM_DELETE_WINDOW",self.close)
        style=ttk.Style(root);style.theme_use("clam")
        style.configure(".",font=("TkDefaultFont",10),background=BG,foreground=TEXT)
        style.configure("TFrame",background=BG)
        style.configure("TButton",background=PANE,foreground=TEXT,padding=(10,7))
        style.map("TButton",background=[("active","#28485a")],foreground=[("disabled",MUTED)])
        style.configure("Accent.TButton",background=ACCENT,foreground="#142d29")
        style.map("Accent.TButton",background=[("active","#a5f5d8")],foreground=[("disabled","#26362f")])
        


        style.configure("Treeview",background=PANE,fieldbackground=PANE,foreground=TEXT,rowheight=27,borderwidth=0)
        style.configure("Treeview.Heading",background="#28485a",foreground=TEXT)
        style.map("Treeview",background=[("selected","#386680")],foreground=[("selected","#fff")])
        style.configure("TCombobox",fieldbackground="#122436",background="#213c53",foreground=TEXT,arrowcolor=ACCENT,padding=4)
        style.map("TCombobox",fieldbackground=[("focus","#122436")],foreground=[("focus",TEXT)])

        top=tk.Frame(root,bg=HERO,highlightbackground=LINE,highlightthickness=1);top.pack(fill="x",padx=20,pady=(16,11))
        left=tk.Frame(top,bg=HERO);left.pack(side="left",padx=15,pady=13)
        self.logo=tk.PhotoImage(file=str(Path(__file__).resolve().with_name("logo.png")))
        root.iconphoto(True,self.logo)
        tk.Label(left,image=self.logo,bg=HERO,borderwidth=0).pack()
        brand=tk.Frame(top,bg=HERO);brand.pack(side="left",pady=13,fill="x",expand=True)
        tk.Label(brand,text="DONANIM RAPORU  /  SÜRÜM 0.6.11",bg=HERO,fg=ACCENT,font=("TkDefaultFont",9,"bold")).pack(anchor="w")
        tk.Label(brand,text="YKT Ekspertiz",bg=HERO,fg=TEXT,font=("TkDefaultFont",27,"bold")).pack(anchor="w")
        tk.Label(brand,text="Donanım taraması ve ilan karşılaştırması",bg=HERO,fg=MUTED,font=("TkDefaultFont",10)).pack(anchor="w")
        tk.Label(top,text="YEREL ÇALIŞIR",bg="#173b43",fg=ACCENT,padx=11,pady=6,font=("TkDefaultFont",9,"bold")).pack(side="right",padx=18)
        bar=ttk.Frame(root,padding=(22,0,22,12));bar.pack(fill="x")
        self.scan_button=ttk.Button(bar,text="Donanımı tara",style="Accent.TButton",command=self.start_scan);self.scan_button.pack(side="left")
        self.update_button=ttk.Button(bar,text="Kataloğu güncelle",command=self.update);self.update_button.pack(side="left",padx=7)
        self.save_button=ttk.Button(bar,text="Raporu kaydet",command=self.save,state="disabled");self.save_button.pack(side="left")
        self.stamp=tk.StringVar(value="Son tarama: —")
        tk.Label(bar,textvariable=self.stamp,bg=BG,fg=MUTED).pack(side="right")
        metrics=tk.Frame(root,bg=BG);metrics.pack(fill="x",padx=20,pady=(0,12))
        self.metric_vars={}
        for i,(k,label) in enumerate((("found","EŞLEŞTİ"),("diff","FARK VAR"),("catalog","DOĞRULANMADI"))):
            metrics.columnconfigure(i,weight=1,uniform="metric")
            card=tk.Frame(metrics,bg=PANE,highlightbackground=LINE,highlightthickness=1)
            card.grid(row=0,column=i,sticky="nsew",padx=(0 if i==0 else 5,0 if i==2 else 5))
            self.metric_vars[k]=tk.StringVar(value="—")
            tk.Label(card,text=label,bg=PANE,fg=MUTED,font=("TkDefaultFont",8,"bold")).pack(anchor="w",padx=12,pady=(6,1))
            tk.Label(card,textvariable=self.metric_vars[k],bg=PANE,fg=ACCENT,font=("TkDefaultFont",19,"bold")).pack(anchor="w",padx=12,pady=(0,6))
        self.status=tk.StringVar(value="Hazır. Katalog internet olmadan da açılır.")
        tk.Label(root,textvariable=self.status,bg=BG,fg=MUTED,anchor="w",padx=22,pady=9).pack(side="bottom",fill="x")

        foot=tk.Frame(root,bg=PANE,highlightbackground=LINE,highlightthickness=1);foot.pack(side="bottom",fill="x",padx=20,pady=(8,0))
        tk.Label(foot,text="▣  Ekspertiz Rapor",bg=PANE,fg=TEXT,font=("TkDefaultFont",13,"bold")).pack(side="left",padx=11,pady=8)
        tk.Label(foot,text="Son tarama, katalog ve kayıtlı raporlar",bg=PANE,fg=MUTED).pack(side="left")
        ttk.Button(foot,text="Klasörü aç",command=self.open_folder).pack(side="right",padx=8,pady=5)
        self.last_report=None
        self.last_button=ttk.Button(foot,text="Son raporu aç",command=self.open_last,state="disabled")
        self.last_button.pack(side="right",padx=(3,0),pady=5)
        self.find_last_report()
        area=tk.Frame(root,bg=BG);area.pack(expand=True,fill="both",padx=20)
        tools_row=tk.Frame(area,bg=BG)
        tools_row.pack(side="bottom",fill="x")
        self.compat=tk.Label(tools_row,text="",bg=BG,fg=MUTED,anchor="w",wraplength=416,justify="left")
        self.compat.pack(side="left",expand=True,fill="x")
        ttk.Button(tools_row,text="Alım kontrolü",command=self.toggle_checklist).pack(side="right",padx=2)
        ttk.Button(tools_row,text="Öncekiyle kıyasla",command=self.show_history).pack(side="right",padx=2)
        self.filter_button=ttk.Button(tools_row,text="Sadece farklar",command=self.toggle_filter)
        self.filter_button.pack(side="right",padx=2)
        self.detail_stack=tk.Frame(area,bg=BG)
        self.detail_stack.pack(side="bottom",fill="x",pady=(4,0))
        self.detail_layer=tk.Frame(self.detail_stack,bg=BG)
        self.detail_layer.pack(fill="x")
        self.detail_expanded=False
        buttons=tk.Frame(self.detail_layer,bg=BG);buttons.pack(side="right",anchor="n")
        self.expand_button=ttk.Button(buttons,text="Genişlet",state="disabled",command=self.toggle_details)
        self.expand_button.pack(side="left",padx=2,pady=2)
        self.copy_button=ttk.Button(buttons,text="Ayrıntıyı kopyala",command=self.copy_details,state="disabled")
        self.copy_button.pack(side="right",padx=3,pady=2)
        self.detail_box=tk.Text(self.detail_layer,height=2,wrap="word",bg=BG,fg=MUTED,relief="flat",padx=7,pady=4,takefocus=True)
        self.detail_box.pack(side="left",expand=True,fill="x")
        def scroll_detail(event):
            units=-1 if getattr(event,"num",None)==4 else 1 if getattr(event,"num",None)==5 else -1 if event.delta>0 else 1
            self.detail_box.yview_scroll(units*3,"units")
            return "break"
        for sequence in ("<MouseWheel>","<Button-4>","<Button-5>"):
            self.detail_box.bind(sequence,scroll_detail)
        def detail_key(amount):
            self.detail_box.yview_scroll(amount,"pages")
            return "break"
        self.detail_box.bind("<Prior>",lambda e:detail_key(-1))
        self.detail_box.bind("<Next>",lambda e:detail_key(1))
        self.detail_box.bind("<Control-Home>",lambda e:(self.detail_box.yview_moveto(0),"break")[1])
        self.detail_box.bind("<Control-End>",lambda e:(self.detail_box.yview_moveto(1),"break")[1])
        self.check_panel=tk.Frame(self.detail_stack,bg=BG)
        self.check_vars={};self.test_evidence={}
        self.status_ids=list(STATES.keys())
        self.note_var=tk.StringVar()
        for j,(key,label) in enumerate(CHECKS.items()):
            col=j%3; row=j//3
            tile=tk.Frame(self.check_panel,bg=PANE)
            tile.grid(row=row,column=col,sticky="nsew",padx=3,pady=2)
            tk.Label(tile,text=label,bg=PANE,fg=TEXT,anchor="w",padx=6,font=("TkDefaultFont",9,"bold")).pack(fill="x")
            var=tk.StringVar(value=STATES["unchecked"]);self.check_vars[key]=var
            group=tk.Frame(tile,bg=PANE);group.pack(fill="x",padx=3,pady=(1,3))
            for n,(sid,txt,color) in enumerate((("unchecked","Denenmedi","#2f495e"),("passed","Sorun yok","#1a5143"),("issue","Sorun var","#674027"))):
                group.columnconfigure(n,weight=1,uniform="state")
                tk.Radiobutton(group,text=txt,value=STATES[sid],variable=var,indicatoron=False,selectcolor=color,
                    bg=PANE,fg=TEXT,activebackground="#27475d",activeforeground=TEXT,relief="flat",bd=0,
                    highlightthickness=1,highlightbackground=LINE,font=("TkDefaultFont",8),padx=2,pady=3
                    ).grid(row=0,column=n,sticky="ew",padx=1)
        for j in range(3):self.check_panel.columnconfigure(j,weight=1,uniform="checks")
        note=tk.Frame(self.check_panel,bg=BG);note.grid(row=2,column=0,columnspan=3,sticky="ew",pady=2)
        ttk.Button(note,text="Testleri başlat",command=lambda:TestPanel(self)).pack(side="right",padx=4)
        tk.Label(note,text="Alıcı notu",bg=BG,fg=MUTED,anchor="w",padx=5).pack(side="left")
        ttk.Entry(note,textvariable=self.note_var).pack(side="left",expand=True,fill="x")
        self.detail_text("Ayrıntıları görmek için bileşenin üstüne tıkla.")
        columns=("Bileşen","İlandaki","Bu bilgisayar","Durum")
        header=tk.Frame(area,bg=PANE);header.pack(fill="x")
        def layout(box):
            for i,w in enumerate((20,29,33,18)):
                box.columnconfigure(i,weight=w,uniform="table")
        layout(header)
        for i,title in enumerate(columns):
            tk.Label(header,text=title,bg=PANE,fg=ACCENT,anchor="w",padx=8,pady=8,font=("TkDefaultFont",10,"bold")).grid(row=0,column=i,sticky="nsew")
        shell=tk.Frame(area,bg=BG);shell.pack(fill="both",expand=True)
        canvas=tk.Canvas(shell,bg=PANE,highlightthickness=0,takefocus=True);canvas.pack(side="left",expand=True,fill="both")
        canvas.bind("<Prior>",lambda e:canvas.yview_scroll(-1,"pages"))
        canvas.bind("<Next>",lambda e:canvas.yview_scroll(1,"pages"))
        canvas.bind("<Button-1>",lambda e:canvas.focus_set())
        rows=tk.Frame(canvas,bg=PANE);layout(rows)
        item=canvas.create_window(0,0,anchor="nw",window=rows)
        def fit_scroll(event=None):
            width=max(1,canvas.winfo_width())
            canvas.itemconfigure(item,width=width)
            indices=[int(w.grid_info()["row"]) for w in rows.grid_slaves() if w.grid_info()]
            if not indices:
                canvas.configure(scrollregion=(0,0,width,0))
                return
            step=max(1,rows.grid_bbox(0,min(indices),3,min(indices))[3])
            content=max(rows.winfo_reqheight(),len(set(indices))*step)
            # Padding at the bottom lets the last whole row land exactly on a row boundary.
            canvas.configure(yscrollincrement=step,scrollregion=(0,0,width,content+canvas.winfo_height()%step))
        self.table_rows=rows;self.table_canvas=canvas;self.fit_scroll=fit_scroll
        rows.bind("<Configure>",fit_scroll)
        canvas.bind("<Configure>",fit_scroll)
        def wheel(e):
            direction=-1 if getattr(e,"num",None)==4 or getattr(e,"delta",0)>0 else 1
            canvas.yview_scroll(direction,"units")
            return "break"
        def bind_wheel(target):
            for key in ("<MouseWheel>","<Button-4>","<Button-5>"): target.bind(key,wheel,add=True)
            for child in target.winfo_children():bind_wheel(child)
        self.boxes={};self.results={};self.observed={};self.row_widgets={}
        order=("cpu","gpu","ram","storage","motherboard","psu","case","bios","display","net","audio","usb","battery","system")
        for row,k in enumerate(order):
            rows.rowconfigure(row,minsize=34,weight=1,uniform="component")
            color=PANE if row%2==0 else "#172d43"
            caption=tk.Label(rows,text=CATEGORIES[k],bg=color,fg=TEXT,anchor="w",padx=8,pady=8,cursor="hand2")
            caption.grid(row=row,column=0,sticky="nsew",pady=1)
            caption.bind("<Button-1>",lambda e,k=k:self.show_details(k))
            if k in CAT_KEYS:
                box=ttk.Combobox(rows,values=(),width=24)
                box.grid(row=row,column=1,padx=5,pady=4,sticky="ew")
                box.bind("<KeyRelease>",lambda e,k=k:self.filter(e,k))
                box.bind("<<ComboboxSelected>>",lambda e:self.refresh_checks())
                self.boxes[k]=box
            else: tk.Label(rows,text="—",bg=color,fg=MUTED,anchor="w",padx=8).grid(row=row,column=1,sticky="nsew")
            observed=tk.Label(rows,text="—",bg=color,fg=TEXT,anchor="w",padx=8,wraplength=295,justify="left")
            observed.grid(row=row,column=2,sticky="nsew",pady=1);self.observed[k]=observed
            observed.configure(cursor="hand2")
            observed.bind("<Button-1>",lambda e,k=k:self.show_details(k))
            result=tk.Label(rows,text="Önce tara",bg=color,fg=MUTED,anchor="w",padx=7,wraplength=155,justify="left")
            result.grid(row=row,column=3,sticky="nsew",pady=1);self.results[k]=result
            self.row_widgets[k]=rows.grid_slaves(row=row)
        bind_wheel(canvas)
        self.restore()
        self.refresh_catalog()
        self.refresh_checks()
        self.root.after(100,self.poll)

    def choices(self,k,query=""):
        titles=[title for title,_ in self.catalog[k]]
        if self.result:
            titles+= [name for name,_ in self.result.parts[k]]
        terms=normalize(query).split()
        return tuple(x for x in dict.fromkeys(titles) if all(t in normalize(x) for t in terms))

    def refresh_catalog(self):
        for k,box in self.boxes.items(): box.configure(values=self.choices(k))
    def restore(self):
        try:
            saved,self.previous,self.recovered_history=load_history()
            if saved:
                self.result,self.scan_at=saved
                self.show_inventory()
                self.save_button.configure(state="normal")
                self.status.set("Son kayıt okunamadı. Önceki sağlam tarama gösteriliyor." if self.recovered_history else "Son kayıt yüklendi. Güncel veri için yeniden tara.")
        except (ValueError,OSError,TypeError): pass
        try:
            for k,value in load_selection().items(): self.boxes[k].set(value)
        except (ValueError,OSError): pass
        try:
            checks,note=load_checklist();self.note_var.set(note)
            for k,v in checks.items():self.check_vars[k].set(STATES[v])
        except (ValueError,OSError,TypeError):pass

    def find_last_report(self):
        try:
            reports=[p for p in ROOT.glob("YKT_Rapor_*.txt") if p.is_file()]
            self.last_report=max(reports,key=lambda p:p.stat().st_mtime_ns) if reports else None
        except OSError:self.last_report=None
        self.last_button.configure(state="normal" if self.last_report else "disabled")

    def open_last(self):
        self.find_last_report()
        if not self.last_report:return
        try:
            if os.name=="nt":os.startfile(str(self.last_report))
            else:subprocess.Popen(["open" if sys.platform=="darwin" else "xdg-open",str(self.last_report)])
        except OSError as exc:self.status.set("Rapor açılamadı: "+str(exc))

    def copy_details(self):
        data=self.detail_box.get("1.0","end").strip()
        if not data:return
        self.root.clipboard_clear();self.root.clipboard_append(data)
        self.status.set("Ayrıntılar panoya kopyalandı.")

    def open_folder(self):
        try:
            ROOT.mkdir(parents=False,exist_ok=True)
            if os.name=="nt": os.startfile(str(ROOT))
            else: subprocess.Popen(["open" if sys.platform=="darwin" else "xdg-open",str(ROOT)])
        except OSError as e: self.status.set("Klasör açılamadı: "+str(e))

    def filter(self,event,k):
        if event.keysym not in ("Up","Down","Return","Escape","Tab"):
            box=self.boxes[k]; box.configure(values=self.choices(k,box.get()))
            self.refresh_checks()
        if event.keysym in ("Up","Down") and not self.choices(k,self.boxes[k].get()):
            self.boxes[k].configure(values=self.choices(k))

    def selected(self): return {k:box.get().strip()[:180] for k,box in self.boxes.items()}

    def refresh_checks(self):
        mismatches=0;matches=0;unknown=0
        for k,expected in self.selected().items():
            meta=dict(self.catalog[k]).get(expected,{})
            status=verdict(k,expected,meta,self.result)
            if "farklı" in status or "görünmüyor" in status:mismatches+=1
            elif status in ("Model uyumlu","Kapasite / DDR uyumlu","Kapasite uyumlu","DDR uyumlu","Eşleşti"):matches+=1
            elif self.result is not None and (expected or status=="Okunamadı"):unknown+=1
            eq=status in ("Model uyumlu","Kapasite / DDR uyumlu","Kapasite uyumlu","DDR uyumlu","Eşleşti")
            diff="farklı" in status or "görünmüyor" in status
            self.results[k].configure(text="✓ Eşleşti" if eq else "! Fark var" if diff else "—" if status=="Önce tara" else "İlan seç" if status=="İlan boş" else status,fg=ACCENT if eq else "#ffba91" if diff else MUTED,bg="#144340" if eq else "#5b3f23" if diff else "#1b3044")

        for k,v in (("found",matches),("diff",mismatches),("catalog",unknown)):
            self.metric_vars[k].set(str(v) if self.result is not None and any(self.selected().values()) else "—")
        checks=compatibility(self.selected(),self.catalog)
        self.compat.configure(text="Uyum kontrolü: "+(" · ".join(checks) if checks else "katalogdan işlemci, anakart veya RAM seç."),fg="#ffba91" if any("≠" in x for x in checks) else MUTED)
        self.filter_rows(self.only_diff)

    def start(self,k,func):
        if self.closed or k in self.busy:return
        self.busy.add(k)
        def work():
            try: self.events.put((k,func(),None))
            except Exception as exc: self.events.put((k,None,str(exc)))
        threading.Thread(target=work,daemon=True).start()

    def start_scan(self):
        self.scan_button.configure(state="disabled")
        self.status.set("Donanım okunuyor. İstersen pencereyi kapatıp taramayı durdurabilirsin.")
        self.start("scan",lambda:scan(self.commands))

    def update(self):
        self.update_button.configure(state="disabled")
        self.status.set("Açık parça kataloğu indiriliyor. Donanım bilgisi gönderilmiyor.")
        self.start("catalog",get_catalog)

    def toggle_filter(self):
        self.only_diff=not self.only_diff
        self.filter_button.configure(text="Tüm satırlar" if self.only_diff else "Sadece farklar")
        self.filter_rows(True)

    def filter_rows(self,feedback=False):
        visible=0
        for k,widgets in self.row_widgets.items():
            status=self.results[k].cget("text")
            show=not self.only_diff or (k in CAT_KEYS and "Fark var" in status)
            rn=next(iter(widgets)).grid_info().get("row") if widgets else None
            for w in widgets:
                w.grid() if show else w.grid_remove()
            if widgets:
                # Hidden children retain their own grid options via grid_remove.
                if rn is None:rn=list(self.row_widgets).index(k)
                self.table_rows.rowconfigure(int(rn),minsize=34 if show else 0,weight=1 if show else 0,uniform="component" if show else "")
            if show:visible+=1
        self.root.after_idle(self.fit_scroll)
        if feedback:self.table_canvas.yview_moveto(0)
        if feedback:self.status.set(("Sadece "+str(visible)+" ilan farkı gösteriliyor." if visible else "Gösterilecek ilan farkı yok.") if self.only_diff else "Tüm bileşenler gösteriliyor.")

    def toggle_checklist(self):
        self.check_open=not self.check_open
        if self.check_open:
            self.detail_layer.pack_forget();self.check_panel.pack(fill="x")
            self.status.set("Testleri başlat ile kontrolleri dene; ölçümler ve seçimler rapora eklenir.")
        else:
            self.check_panel.pack_forget();self.detail_layer.pack(fill="x")

    def checklist(self):
        reverse={v:k for k,v in STATES.items()}
        return {k:reverse.get(v.get(),"unchecked") for k,v in self.check_vars.items()}

    def show_history(self):
        if self.check_open:self.toggle_checklist()
        if not self.previous or not self.result:
            self.detail_text("Önceki tarama yok. İkinci taramadan sonra farklar burada görünür.")
            return
        changes=compare(self.previous[0],self.result)
        line=f"Önceki tarama: {local_time(self.previous[1])} → Son tarama: {local_time(self.scan_at)}"
        self.detail_expanded=True
        self.detail_text(line+"\n"+("\n".join(changes) if changes else "Karşılaştırılabilen parçalarda değişiklik yok."),copy=True)

    def update_detail_size(self):
        wide=self.detail_expanded and self.detail_ready
        self.expand_button.configure(text="Daralt" if wide else "Genişlet")
        self.detail_box.configure(height=7 if wide else 2)

    def toggle_details(self):
        self.detail_expanded=not self.detail_expanded
        self.update_detail_size()

    def detail_text(self,value,copy=False):
        self.detail_ready=copy
        for button in (self.copy_button,self.expand_button):
            button.configure(state="normal" if copy else "disabled")
        self.update_detail_size()
        self.detail_box.configure(state="normal")
        self.detail_box.delete("1.0","end")
        self.detail_box.insert("1.0",value)
        self.detail_box.mark_set("insert","1.0")
        self.detail_box.yview_moveto(0)
        self.detail_box.configure(state="disabled")

    def show_details(self,key):
        if self.check_open:self.toggle_checklist()
        if not self.result:
            self.detail_text("Ayrıntıları görmek için önce donanımı tara.")
            return
        rows=self.result.parts[key]
        self.detail_text(CATEGORIES[key]+"\n"+("\n".join(n+(" · "+d if d else "") for n,d in rows) or UNKNOWN),copy=True)

    def short_value(self,key,rows):
        if not rows:return UNKNOWN
        if key=="ram" and self.result.ram_total:
            total=f"{self.result.ram_total:g} GB";types=" / ".join(sorted(self.result.ram_types))
            count="" if rows[0][0] in ("Kullanılabilir toplam",total) else f"{len(rows)} modül"
            if not self.result.installed_ram_total():total+=" kullanılabilir"
            return " · ".join(x for x in (total,types,count) if x)
        if key=="storage" and len(rows)>1:
            total=sum(x[0] for x in self.result.disk_sizes)
            size=f"{total/1000:.2f} TB toplam" if total>=1000 else f"{total:.1f} GB toplam" if total>0 else ""
            return " · ".join(x for x in (f"{len(rows)} disk",size,"Ayrıntıları gör") if x)
        if key=="cpu":
            import re
            return re.sub(r"\((?:R|TM)\)","",re.sub(r"^\d+(?:st|nd|rd|th)\s+Gen\s+","",rows[0][0],flags=re.I),flags=re.I).strip()
        return rows[0][0]+(" +"+str(len(rows)-1) if len(rows)>1 else "")

    def show_inventory(self):
        for k,rows in self.result.parts.items():
            self.observed[k].configure(text=self.short_value(k,rows))
            if k not in CAT_KEYS:self.results[k].configure(text="Okundu" if rows else UNKNOWN,fg=ACCENT if rows else MUTED)
        self.stamp.set("Son tarama: "+local_time(self.scan_at))
        self.detail_text("Ayrıntıları görmek için bileşenin veya okunan modelin üstüne tıkla.")

    def poll(self):
        if self.closed:return
        while True:
            try:k,value,error=self.events.get_nowait()
            except queue.Empty:break
            self.busy.discard(k)
            (self.scan_button if k=="scan" else self.update_button).configure(state="normal")
            if error:
                self.status.set(("Tarama tamamlanamadı: " if k=="scan" else "Güncelleme olmadı; eski katalog korundu: ")+error[:145])
            elif k=="scan":
                if not any(value.parts.values()):
                    self.status.set("Donanım okunamadı; önceki tarama korundu.")
                    continue
                self.result=value;self.scan_at=time_utc();self.recovered_history=False
                self.show_inventory();self.refresh_catalog();self.refresh_checks()
                self.save_button.configure(state="normal")
                try:
                    save_scan(value,self.scan_at)
                    self.previous=load_scan(previous=True)
                    self.status.set("Son tarama Ekspertiz Rapor klasörüne kaydedildi.")
                except OSError as e: self.status.set("Tarama okundu, klasöre yazılamadı: "+str(e))
            else:
                c,blob=value
                try:write_file(ROOT,"katalog-guncel.json",blob,replace=True)
                except OSError:
                    self.status.set("Ekspertiz Rapor klasörüne yazılamadı; mevcut katalog değiştirilmedi.")
                    continue
                self.catalog=c;self.catalog_name="katalog-guncel.json";self.refresh_catalog()
                self.refresh_checks();self.status.set("Katalog güncellendi.")
        self.root.after(100,self.poll)

    def save(self):
        try:
            checks=self.checklist();note=self.note_var.get()[:600]
            save_checklist(checks,note)
            save_selection(self.selected())
            changes=compare(self.previous[0],self.result) if self.previous else None
            blob=make_report(self.result,self.selected(),self.catalog,local_time(self.scan_at,"%Y-%m-%d %H:%M:%S"),changes,checks,note,self.test_evidence,self.recovered_history)
            name="YKT_Rapor_"+time.strftime("%Y%m%d_%H%M%S")+"_"+str(time.time_ns()%10**9)+".txt"
            path=write_file(ROOT,name,blob)
            self.last_report=path;self.last_button.configure(state="normal")
            self.status.set("Kaydedildi: "+path.name)
        except (ValueError,OSError) as e:
            messagebox.showerror("Rapor kaydedilemedi","Ekspertiz Rapor klasörüne yazılamadı. Başka yere kayıt yapılmadı.\n"+str(e),parent=self.root)

    def close(self):
        if self.closed:return
        self.closed=True
        self.commands.close()
        self.root.destroy()

if __name__=="__main__":
    root=tk.Tk()
    app=App(root)
    root.mainloop()
