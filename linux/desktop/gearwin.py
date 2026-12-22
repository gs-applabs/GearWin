#!/usr/bin/env python3
"""Native Linux desktop. The existing GearWin CLI owns every hardware reading."""
import argparse
import concurrent.futures
import json
import math
import os
from pathlib import Path
import re
import subprocess
import tempfile
import tkinter as tk
from tkinter import ttk, filedialog, messagebox

DEVICE = re.compile(r"(?:sd[a-z]{1,6}|nvme[0-9]{1,6}n[1-9][0-9]{0,5})\Z")
def obj(v): return v if isinstance(v, dict) else {}
def rows(v, limit=2048): return [x for x in v[:limit] if isinstance(x,dict)] if isinstance(v,list) else []
def num(v): return v if type(v) in (int,float) and math.isfinite(v) else None
def fmt(v,unit=""):
    n=num(v)
    return "—" if n is None else f"{n:,.2f}".rstrip("0").rstrip(".")+unit
def gib(v): return fmt(v/1073741824," GiB") if num(v) is not None and v>=0 else "—"
def flag(v): return "Yes" if v is True else "No" if v is False else "—"
def txt(v): return str(v)[:240] if isinstance(v,(str,int,float)) and not isinstance(v,bool) else "—"
def validate(v):
    if not isinstance(v,dict) or v.get("schemaVersion")!=1 or not isinstance(v.get("memory"),dict):
        raise ValueError("Unsupported diagnostic result.")
    return v

def backend_json(backend,args,allowed=(0,)):
    with tempfile.TemporaryFile() as output, tempfile.TemporaryFile() as errors:
        p=subprocess.run([str(backend),*args],stdout=output,stderr=errors,stdin=subprocess.DEVNULL,cwd="/",timeout=40,check=False)
        if p.returncode not in allowed: raise RuntimeError("Backend unavailable.")
        if output.tell()>4*1024*1024: raise ValueError("Report too large.")
        output.seek(0);return json.load(output)

def query_packages(backend):
    data=backend_json(backend,["linux-packages"])
    if obj(data).get("schemaVersion")!=1 or obj(data.get("profile")).get("operatingSystem")!="linux" or obj(data.get("inventory")).get("operatingSystem")!="linux":raise ValueError("Unsupported Linux package review.")
    return data

def query_system(backend):
    data=backend_json(backend,["linux-system"])
    if obj(data).get("schemaVersion")!=1 or not isinstance(data.get("processes"),dict):raise ValueError("Unsupported Linux system review.")
    return data

def query(backend,device=None):
    if device is not None and not DEVICE.fullmatch(device): raise ValueError("Invalid whole disk.")
    args=["health"]+ (["--smart-device",device] if device else [])
    data=validate(backend_json(backend,args,(0,3) if device else (0,)))
    if device and obj(data.get("liveSmart")).get("device")!=device: raise ValueError("Device not confirmed.")
    return data

class Desktop:
    def __init__(self,root,backend,provider=query):
        self.root,self.backend,self.provider=root,backend,provider
        self.executor=concurrent.futures.ThreadPoolExecutor(max_workers=1)
        self.future=self.snapshot=self.package_snapshot=self.system_snapshot=None
        self.future_kind=None
        self.dark=True
        root.title("GearWin — Linux System Care");root.geometry("1080x760");root.minsize(720,560)
        root.protocol("WM_DELETE_WINDOW",self.close)
        self.style=ttk.Style(root);self.style.theme_use("clam");self.theme()
        self.status=tk.StringVar(value="Ready — no measurement yet")
        self.scope=tk.StringVar(value="Explicit observations only. No background scan.")
        self.device=tk.StringVar();self.metrics={};self.trees={};self.coverage={};self.scroll_pages=[]
        outer=ttk.Frame(root,padding=20);outer.pack(fill="both",expand=True)
        head=ttk.Frame(outer);head.pack(fill="x")
        ttk.Label(head,text="GEARWIN  /  LINUX",style="Brand.TLabel").pack(anchor="w")
        ttk.Label(head,text="System Care",style="Title.TLabel").pack(side="left")
        ttk.Button(head,text="Light / Dark",command=self.toggle).pack(side="right")
        toolbar=ttk.Frame(outer,padding=(0,12,0,8));toolbar.pack(fill="x")
        self.refresh_button=ttk.Button(toolbar,text="Scan system",command=self.refresh,style="Accent.TButton")
        self.refresh_button.pack(side="left")
        self.export_button=ttk.Button(toolbar,text="Export JSON",command=self.export,state="disabled")
        self.export_button.pack(side="left",padx=8)
        ttk.Label(toolbar,textvariable=self.status,style="Muted.TLabel",wraplength=460).pack(side="left",padx=8)
        self.footer=ttk.Label(outer,text="Read-only diagnostics · Unknown is not zero · No physical health guarantee",style="Muted.TLabel",wraplength=650)
        self.footer.pack(side="bottom",anchor="w",fill="x",pady=(10,0))
        self.tabs=ttk.Notebook(outer);self.tabs.pack(fill="both",expand=True,pady=(8,0))
        page=self.tab("Overview");grid=ttk.Frame(page);grid.pack(fill="x")
        for i,(key,title) in enumerate((("cpu","CPU non-idle"),("ram","Memory used"),("swap","Swap used"))):
            grid.columnconfigure(i,weight=1,uniform="metric")
            card=ttk.Frame(grid,style="Card.TFrame",padding=16);card.grid(row=0,column=i,sticky="nsew",padx=(0,8 if i<2 else 0))
            ttk.Label(card,text=title,style="Card.TLabel").pack(anchor="w")
            v=tk.StringVar(value="—");detail=tk.StringVar(value="Not observed")
            ttk.Label(card,textvariable=v,style="Value.TLabel").pack(anchor="w",pady=8)
            bar=ttk.Progressbar(card,maximum=100,mode="determinate")
            label=ttk.Label(card,textvariable=detail,style="CardMuted.TLabel",wraplength=180);label.pack(anchor="w",pady=(5,0))
            self.metrics[key]=(v,detail,bar,label)
        self.load=tk.StringVar(value="—");self.uptime=tk.StringVar(value="—")
        summary=ttk.Frame(page);summary.pack(fill="x",pady=(12,0))
        for i,(title,v) in enumerate((("Load average · 1 / 5 / 15 minutes",self.load),("Uptime",self.uptime))):
            summary.columnconfigure(i,weight=1,uniform="summary")
            card=ttk.Frame(summary,style="Card.TFrame",padding=16);card.grid(row=0,column=i,sticky="nsew",padx=(0,8 if i==0 else 0))
            ttk.Label(card,text=title,style="CardMuted.TLabel",wraplength=240).pack(anchor="w")
            ttk.Label(card,textvariable=v,style="Value.TLabel").pack(anchor="w")
        ttk.Label(page,text="Observation scope",style="Section.TLabel").pack(anchor="w",pady=(12,4))
        scope_holder=ttk.Frame(page);scope_holder.pack(fill="both",expand=True)
        self.scope_text=tk.Text(scope_holder,height=4,width=1,wrap="word",relief="flat",font=("Sans",10),padx=8,pady=8,highlightthickness=0,takefocus=True)
        scroll=ttk.Scrollbar(scope_holder,orient="vertical",command=self.scope_text.yview)
        self.scope_text.configure(yscrollcommand=scroll.set);scroll.pack(side="right",fill="y");self.scope_text.pack(side="left",fill="both",expand=True)
        self.show_scope(self.scope.get());self.theme()
        storage=self.tab("Storage")
        self.section(storage,"blocks","Kernel block devices · capacity is not free space",("Device","Capacity","Read-only","Removable","Rotational"),(180,140,110,110,110))
        self.section(storage,"io","Observed I/O · not a benchmark; rates are not summed",("Device","Read rate","Write rate"),(240,180,180))
        sensors=self.tab("Sensors")
        self.section(sensors,"thermal","Thermal zones · kernel labels, not confirmed component identities",("Zone","Kernel label","Temperature"),(180,300,160))
        self.section(sensors,"hwmon","Hardware monitor · unknown units remain raw",("Device","Driver","Channel / label","Reading"),(130,180,260,150))
        smart=self.tab("SMART")
        ttk.Label(smart,text="Explicit selected-device SMART",style="Section.TLabel").pack(anchor="w")
        ttk.Label(smart,text="Requires installed smartctl, kernel identity and existing permissions. May wake a disk. No self-test or settings change.",style="Muted.TLabel",wraplength=650).pack(anchor="w",pady=8)
        control=ttk.Frame(smart);control.pack(fill="x")
        self.devices=ttk.Combobox(control,state="readonly",textvariable=self.device,width=24);self.devices.pack(side="left")
        self.smart_button=ttk.Button(control,text="Read selected SMART",command=self.read_smart,state="disabled");self.smart_button.pack(side="left",padx=8)
        self.smart_status=tk.StringVar(value="No explicit SMART read requested.")
        ttk.Label(smart,textvariable=self.smart_status,style="Section.TLabel",wraplength=650).pack(anchor="w",pady=12)
        self.table(smart,"smart",("Field","Reported observation"),(280,400))
        packages=self.tab("Packages")
        controls=ttk.Frame(packages);controls.pack(fill="x")
        ttk.Label(controls,text="Native package and application review",style="Section.TLabel",wraplength=390).pack(side="left")
        self.package_button=ttk.Button(controls,text="Review local metadata",command=self.scan_packages,style="Accent.TButton")
        self.package_button.pack(side="right")
        self.package_status=tk.StringVar(value="Not reviewed. No network refresh or installation.")
        ttk.Label(packages,textvariable=self.package_status,style="Muted.TLabel",wraplength=650).pack(anchor="w",pady=8)
        self.table(packages,"backends",("Backend","Review status","Scope"),(120,180,360))
        ttk.Label(packages,text="Local update metadata — raw manager evidence, not an update count",style="Section.TLabel",wraplength=650).pack(anchor="w",pady=(12,0))
        self.table(packages,"updates",("Backend","Local metadata line"),(120,570))
        ttk.Label(packages,text="Desktop application inventory — XDG, Flatpak and Snap exports",style="Section.TLabel",wraplength=650).pack(anchor="w",pady=(12,0))
        self.table(packages,"applications",("Application","Desktop identity","Version"),(220,280,140))
        network=self.tab("Network")
        self.section(network,"network","Linux interfaces · cumulative counters, not a speed test",("Interface","Type","State","Link Mbit/s","Received","Sent"),(130,100,100,130,130,130))
        system=self.tab("System")
        control=ttk.Frame(system);control.pack(fill="x")
        ttk.Label(control,text="Linux system review",style="Section.TLabel").pack(side="left")
        self.system_button=ttk.Button(control,text="Review system",command=self.scan_system,style="Accent.TButton")
        self.system_button.pack(side="right")
        self.system_status=tk.StringVar(value="Not reviewed. No system changes.")
        ttk.Label(system,textvariable=self.system_status,style="Muted.TLabel",wraplength=650).pack(anchor="w",pady=8)
        self.section(system,"processes","Processes · snapshot, not CPU utilization or a complete ranking",("PID","Name","State","Resident MiB","Threads"),(85,180,180,130,100))
        self.section(system,"startup","XDG startup entries · launch conditions not evaluated",("Identity","Scope","Name","Hidden","Conditions"),(210,90,170,100,100))
        self.section(system,"modules","Loaded kernel modules · not driver-update availability",("Module","Size KiB","References"),(300,140,130))
        self.service_status=tk.StringVar(value="Service manager not reviewed")
        ttk.Label(system,textvariable=self.service_status,style="Section.TLabel",wraplength=650).pack(anchor="w",pady=10)
        self.table(system,"services",("Native service listing",),(720,))
    def theme(self):
        bg,card,fg,muted,accent,edge=("#101925","#1c293b","#edf4fc","#a8bfd5","#559ee7","#334963") if self.dark else ("#eef3f8","#ffffff","#142a40","#465c70","#1760ad","#cad7e4")
        self.root.configure(bg=bg)
        for style in ("TFrame","TNotebook","TLabel"):
            self.style.configure(style,background=bg,foreground=fg)
        self.style.configure("Card.TFrame",background=card)
        for style in ("Card.TLabel","CardMuted.TLabel","Value.TLabel"):
            self.style.configure(style,background=card,foreground=muted if style=="CardMuted.TLabel" else fg)
        self.style.configure("Card.TLabel",font=("Sans",12,"bold"));self.style.configure("Value.TLabel",font=("Sans",23,"bold"))
        self.style.configure("Brand.TLabel",foreground=accent,font=("Sans",11,"bold"))
        self.style.configure("Title.TLabel",font=("Sans",28,"bold"));self.style.configure("Muted.TLabel",foreground=muted)
        self.style.configure("Section.TLabel",font=("Sans",12,"bold"))
        self.style.configure("TButton",background=card,foreground=fg,padding=8,bordercolor=edge,lightcolor=edge,darkcolor=edge,focuscolor=accent)
        self.style.map("TButton",background=[("active",edge)])
        self.style.configure("Accent.TButton",background=accent,foreground="#ffffff")
        self.style.map("Accent.TButton",background=[("active","#2366a8")])
        self.style.configure("TNotebook",background=bg,bordercolor=edge,lightcolor=edge,darkcolor=edge)
        self.style.configure("TNotebook.Tab",background=card,foreground=fg,padding=(11,8),bordercolor=edge,lightcolor=edge,darkcolor=edge)
        self.style.map("TNotebook.Tab",background=[("selected",accent)],foreground=[("selected","#ffffff")])
        self.style.configure("TProgressbar",background=accent,troughcolor=edge,bordercolor=card,lightcolor=accent,darkcolor=accent)
        self.style.configure("TScrollbar",background=edge,troughcolor=card,bordercolor=edge,lightcolor=edge,darkcolor=edge,arrowcolor=muted,gripcount=0)
        self.style.configure("Treeview",background=card,fieldbackground=card,foreground=fg,rowheight=28,bordercolor=edge,lightcolor=edge,darkcolor=edge)
        self.style.configure("Treeview.Heading",background=edge,foreground=fg,font=("Sans",10,"bold"),bordercolor=edge,lightcolor=edge,darkcolor=edge)
        self.style.map("Treeview",background=[("selected",accent)],foreground=[("selected","#ffffff")])
        self.style.configure("TCombobox",fieldbackground=card,foreground=fg,background=edge,bordercolor=edge,lightcolor=edge,darkcolor=edge,arrowcolor=fg)
        self.style.map("TCombobox",fieldbackground=[("readonly",card)],foreground=[("readonly",fg)])
        for canvas,_ in getattr(self,"scroll_pages",[]):canvas.configure(background=bg)
        if hasattr(self,"scope_text"):
            self.scope_text.configure(background=card,foreground=fg,insertbackground=fg,selectbackground=accent,selectforeground="#ffffff")
    def show_scope(self,value):
        self.scope.set(value);self.scope_text.configure(state="normal");self.scope_text.delete("1.0","end");self.scope_text.insert("1.0",value);self.scope_text.configure(state="disabled")
    def toggle(self): self.dark=not self.dark;self.theme()
    def tab(self,title):
        shell=ttk.Frame(self.tabs,padding=14);self.tabs.add(shell,text=title)
        canvas=tk.Canvas(shell,highlightthickness=0,borderwidth=0,takefocus=True,background=self.style.lookup("TFrame","background"))
        scroll=ttk.Scrollbar(shell,orient="vertical",command=canvas.yview)
        canvas.configure(yscrollcommand=scroll.set);scroll.pack(side="right",fill="y");canvas.pack(side="left",fill="both",expand=True)
        frame=ttk.Frame(canvas);window=canvas.create_window(0,0,anchor="nw",window=frame)
        def layout(_=None):
            width=max(1,canvas.winfo_width());height=max(canvas.winfo_height(),frame.winfo_reqheight())
            canvas.itemconfigure(window,width=width,height=height);canvas.configure(scrollregion=(0,0,width,height))
        canvas.bind("<Configure>",layout);frame.bind("<Configure>",layout)
        canvas.bind("<Button-4>",lambda e:canvas.yview_scroll(-3,"units"));canvas.bind("<Button-5>",lambda e:canvas.yview_scroll(3,"units"))
        canvas.bind("<Up>",lambda e:canvas.yview_scroll(-1,"units"));canvas.bind("<Down>",lambda e:canvas.yview_scroll(1,"units"))
        self.scroll_pages.append((canvas,frame));return frame
    def section(self,parent,key,title,columns,widths):
        ttk.Label(parent,text=title,style="Section.TLabel",wraplength=650).pack(anchor="w",pady=(8,0))
        coverage=tk.StringVar(value="Not observed");self.coverage[key]=coverage
        ttk.Label(parent,textvariable=coverage,style="Muted.TLabel").pack(anchor="w")
        self.table(parent,key,columns,widths)
    def table(self,parent,key,columns,widths):
        holder=ttk.Frame(parent);holder.pack(fill="both",expand=True,pady=(4,0))
        tree=ttk.Treeview(holder,columns=columns,show="headings",height=5)
        y=ttk.Scrollbar(holder,orient="vertical",command=tree.yview);x=ttk.Scrollbar(holder,orient="horizontal",command=tree.xview)
        tree.configure(yscrollcommand=y.set,xscrollcommand=x.set)
        holder.rowconfigure(0,weight=1);holder.columnconfigure(0,weight=1)
        tree.grid(row=0,column=0,sticky="nsew");y.grid(row=0,column=1,sticky="ns");x.grid(row=1,column=0,sticky="ew")
        for col,width in zip(columns,widths):tree.heading(col,text=col);tree.column(col,width=width,minwidth=70,stretch=True)
        self.trees[key]=tree
    def fill(self,key,items):
        tree=self.trees[key];tree.delete(*tree.get_children())
        for item in items:tree.insert("","end",values=item)
    def metric(self,key,value,detail):
        v,d,bar,label=self.metrics[key];n=num(value);valid=n is not None and 0<=n<=100
        v.set(fmt(n,"%") if valid else "—");d.set(detail);bar.pack_forget()
        if valid:bar.configure(value=n);bar.pack(fill="x",before=label,pady=(0,5))
    def render(self,data):
        data=validate(data);m=obj(data.get("memory"))
        self.metric("cpu",data.get("cpuNonIdlePercent"),"Sample: "+fmt(data.get("cpuSampleMilliseconds")," ms"))
        self.metric("ram",m.get("usedPercent"),gib(m.get("availableBytes"))+" available / "+gib(m.get("totalBytes")))
        total,free=num(m.get("swapTotalBytes")),num(m.get("swapFreeBytes"))
        self.metric("swap",100*(total-free)/total if total is not None and total>0 and free is not None and 0<=free<=total else None,"No swap capacity reported" if total==0 else gib(free)+" free / "+gib(total))
        load=obj(data.get("loadAverage"));self.load.set(" / ".join(fmt(load.get(x)) for x in ("oneMinute","fiveMinutes","fifteenMinutes")))
        up=num(data.get("uptimeSeconds"));self.uptime.set(fmt(up/3600," h") if up is not None else "—")
        self.show_scope(data.get("scope")[:2048] if isinstance(data.get("scope"),str) else "Observation scope unavailable")
        for key,source in (("blocks","blockDevices"),("io","diskActivity"),("thermal","thermalZones"),("hwmon","hardwareMonitor")):
            v=obj(data.get(source));self.coverage[key].set("Unavailable" if v.get("sourceReadable") is not True else "Partial observation" if v.get("incomplete") is not False else "Kernel observation returned")
        blocks=rows(obj(data.get("blockDevices")).get("devices"),128)
        self.fill("blocks",[(txt(x.get("name")),gib(x.get("capacityBytes")),flag(x.get("readOnly")),flag(x.get("removable")),flag(x.get("rotational"))) for x in blocks])
        def rate(v):
            n=num(v)
            if n is None or n<0:return "—"
            return fmt(n," B/s") if 0<n<10485.76 else fmt(n/1048576," MiB/s")
        self.fill("io",[(txt(x.get("device")),rate(x.get("readBytesPerSecond")),rate(x.get("writeBytesPerSecond"))) for x in rows(obj(data.get("diskActivity")).get("devices"))])
        self.fill("thermal",[(txt(x.get("zone")),txt(x.get("type")),fmt(x.get("celsius")," °C")) for x in rows(obj(data.get("thermalZones")).get("zones"),64)])
        self.fill("hwmon",[(txt(x.get("device")),txt(x.get("driverLabel")),txt(x.get("channel"))+" / "+txt(x.get("label")),fmt(x.get("value")," "+txt(x.get("unit"))) if x.get("unit") else fmt(x.get("rawValue")," raw")) for x in rows(obj(data.get("hardwareMonitor")).get("channels"),128)])
        net=obj(data.get("network"))
        self.coverage["network"].set("Unavailable" if net.get("sourceReadable") is not True else "Partial observation" if net.get("incomplete") is not False else "Kernel observation returned")
        self.fill("network",[(txt(x.get("name")),txt(x.get("linkType")),txt(x.get("status")),fmt(x.get("linkBitsPerSecond")/1e6) if num(x.get("linkBitsPerSecond")) is not None else "—",gib(x.get("receivedBytes")),gib(x.get("sentBytes"))) for x in rows(net.get("interfaces"),128)])
        names=[x["name"] for x in blocks if isinstance(x.get("name"),str) and DEVICE.fullmatch(x["name"])]
        self.devices.configure(values=names)
        if self.device.get() not in names:self.device.set(names[0] if names else "")
        live=obj(data.get("liveSmart"));evidence=obj(live.get("evidence"))
        outcomes={"DeviceIdentityUnavailable":"Device identity unavailable","DeviceIdentityChanged":"Device identity changed; report discarded","SmartctlUnavailable":"Smartctl not installed in a standard system directory","InvalidExitStatus":"Invalid process exit status","ExitStatusMismatch":"Exit status mismatch; report discarded","TimedOut":"Read deadline exceeded","ReadUnavailable":"Read unavailable or report not confirmed","AcquisitionIncomplete":"Acquisition incomplete","ReportWithDiagnosticOutput":"Report returned with additional diagnostic output","ReportReturned":"Report returned — not a health verdict"}
        self.smart_status.set(txt(live.get("device"))+" · "+outcomes.get(live.get("status"),"Unconfirmed read outcome") if live else "No explicit SMART read requested.")
        fields=(("Protocol","protocol"),("Raw exit status","exitStatus"),("Reported pass","reportedPassed"),("Temperature °C","temperatureCelsius"),("Power-on hours","powerOnHours"),("Critical warning","criticalWarning"),("Endurance used %","percentageUsed"),("Available spare %","availableSparePercent"),("Media errors","mediaErrors"))
        self.fill("smart",[(label,flag(evidence.get(key)) if key=="reportedPassed" else txt(evidence.get(key))) for label,key in fields] if evidence else [])
        self.snapshot=data
        self.export_button.configure(state="normal");self.status.set("Observed UTC: "+txt(data.get("capturedAtUtc")))
    def render_packages(self,data):
        profile=obj(data.get("profile"));inventory=obj(data.get("inventory"));reviews=rows(data.get("updates"),32)
        by_manager={x.get("manager"):x for x in reviews}
        self.fill("backends",[(txt(x.get("manager")),txt(obj(by_manager.get(x.get("manager"))).get("status")),txt(obj(by_manager.get(x.get("manager"))).get("detail"))) for x in rows(profile.get("backends"),32)])
        self.fill("updates",[(txt(x.get("manager")),line[:1000]) for x in reviews for line in (x.get("localMetadataLines") or [])[:2048] if isinstance(line,str)])
        self.fill("applications",[(txt(x.get("name")),txt(x.get("id")),txt(x.get("version"))) for x in rows(inventory.get("applications"),2048)])
        warnings=inventory.get("warnings") or []
        self.package_status.set("Distribution: "+txt(profile.get("distributionId"))+" "+txt(profile.get("distributionVersion"))+" · local metadata only"+(" · "+ " ".join(x[:240] for x in warnings if isinstance(x,str))[:300] if warnings else ""))
        self.package_snapshot=data
        self.status.set("Package review returned — local metadata only")
    def render_system(self,data):
        for key in ("processes","startup","modules"):
            section=obj(data.get(key))
            self.coverage[key].set("Unavailable" if section.get("sourceReadable") is not True else "Partial observation" if section.get("incomplete") is not False else "Observation returned")
        def mib(v):return fmt(v/1048576) if num(v) is not None else "—"
        self.fill("processes",[(txt(x.get("pid")),txt(x.get("name")),txt(x.get("state")),mib(x.get("residentBytes")),txt(x.get("threads"))) for x in rows(obj(data.get("processes")).get("rows"),512)])
        self.fill("startup",[(txt(x.get("fileName")),txt(x.get("scope")),txt(x.get("name")),flag(x.get("hidden")),flag(x.get("hasDesktopConditions"))) for x in rows(obj(data.get("startup")).get("rows"),512)])
        self.fill("modules",[(txt(x.get("name")),fmt(x.get("sizeBytes")/1024) if num(x.get("sizeBytes")) is not None else "—",txt(x.get("referenceCount"))) for x in rows(obj(data.get("modules")).get("rows"),1024)])
        svc=obj(data.get("services"));self.service_status.set(txt(svc.get("manager"))+" · "+txt(svc.get("status")))
        self.fill("services",[(line[:1000],) for line in (svc.get("lines") or [])[:2048] if isinstance(line,str)])
        self.system_snapshot=data;self.system_status.set("Observed UTC: "+txt(data.get("capturedAtUtc")));self.status.set("Native system review returned")
    def scan_system(self):
        if self.future is not None:return
        self.system_status.set("Reading processes, startup, modules and native service manager…")
        self.status.set("Reading Linux system inventory…")
        self.future_kind="system"
        for button in (self.refresh_button,self.smart_button,self.export_button,self.package_button,self.system_button):button.configure(state="disabled")
        self.future=self.executor.submit(query_system,self.backend);self.root.after(60,self.poll)
    def scan_packages(self):
        if self.future is not None:return
        self.package_status.set("Reviewing local package manager and desktop inventory…")
        self.status.set("Reading local package metadata…")
        self.future_kind="packages"
        for button in (self.refresh_button,self.smart_button,self.export_button,self.package_button,self.system_button):button.configure(state="disabled")
        self.future=self.executor.submit(query_packages,self.backend);self.root.after(60,self.poll)
    def refresh(self): self.start(None)
    def read_smart(self):
        name=self.device.get()
        if DEVICE.fullmatch(name) and messagebox.askyesno("SMART observation","Read SMART for "+name+"? The disk may wake."):self.start(name)
    def start(self,device):
        if self.future is not None:return
        self.status.set("Reading selected device…" if device else "Observing system…")
        self.refresh_button.configure(state="disabled");self.smart_button.configure(state="disabled");self.export_button.configure(state="disabled")
        self.package_button.configure(state="disabled");self.system_button.configure(state="disabled");self.future_kind="health"
        self.future=self.executor.submit(self.provider,self.backend,device);self.root.after(60,self.poll)
    def poll(self):
        if not self.future.done():self.root.after(60,self.poll);return
        try:
            if self.future_kind=="packages":self.render_packages(self.future.result())
            elif self.future_kind=="system":self.render_system(self.future.result())
            else:self.render(self.future.result())
        except Exception:
            self.status.set("Observation unavailable — previous result, if present, is not current.")
            if self.future_kind=="packages":self.package_status.set("Review unavailable — any previous result is not current.")
            if self.future_kind=="system":self.system_status.set("Review unavailable — any previous result is not current.")
            if self.snapshot is not None:self.export_button.configure(state="normal")
        finally:
            self.future=None;self.future_kind=None;self.refresh_button.configure(state="normal");self.smart_button.configure(state="normal" if self.device.get() else "disabled");self.package_button.configure(state="normal");self.system_button.configure(state="normal");self.export_button.configure(state="normal" if self.snapshot is not None else "disabled")
    def export(self):
        if self.snapshot is None or self.future is not None:return
        path=filedialog.asksaveasfilename(defaultextension=".json",filetypes=[("JSON report","*.json")])
        if path:
            try:
                with open(path,"x",encoding="utf-8") as file:json.dump(self.snapshot,file,ensure_ascii=False,indent=2)
                self.status.set("Report saved")
            except OSError:messagebox.showerror("Export","Could not create a new report at that path.")
    def close(self):
        if self.future is not None:self.status.set("Observation running; close after it returns.");return
        self.executor.shutdown(wait=False);self.root.destroy()

def main():
    parser=argparse.ArgumentParser(description="GearWin native Linux desktop")
    parser.add_argument("--backend",type=Path,required=True)
    args=parser.parse_args()
    if not args.backend.is_absolute() or not args.backend.is_file() or not os.access(args.backend,os.X_OK):parser.error("Installed backend executable required.")
    root=tk.Tk();app=Desktop(root,args.backend);root.after(100,app.refresh);root.mainloop()
if __name__=="__main__":main()
