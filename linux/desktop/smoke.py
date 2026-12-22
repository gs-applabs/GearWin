#!/usr/bin/env python3
"""Actual native window and real kernel backend; no physical SMART read."""
import argparse
from pathlib import Path
import subprocess
import time
import tkinter as tk
from gearwin import Desktop,fmt,gib
def main():
    p=argparse.ArgumentParser()
    p.add_argument("--backend",type=Path,required=True);p.add_argument("--output",type=Path,required=True)
    a=p.parse_args();a.output.mkdir(parents=True,exist_ok=True)
    assert fmt(0)=="0" and fmt(None)=="—" and gib(1<<30)=="1 GiB"
    root=tk.Tk();app=Desktop(root,a.backend);deadline=time.monotonic()+50;app.refresh()
    while app.future is not None and time.monotonic()<deadline:root.update();time.sleep(.04)
    assert app.future is None and app.snapshot is not None,app.status.get()
    assert app.snapshot["memory"]["totalBytes"]>0
    assert app.metrics["ram"][0].get()!="—"
    assert app.export_button.cget("state")=="normal"
    for dark in (True,False):
        if app.dark!=dark:app.toggle()
        for i,name in enumerate(("overview","storage","sensors","smart")):
            app.tabs.select(i);root.update_idletasks();root.update();time.sleep(.2)
            subprocess.run(["import","-window","root",str(a.output/f"{'dark' if dark else 'light'}-{name}.png")],check=True,timeout=10)
    app.close();print("Native Linux desktop: live backend, eight actual screenshots, clean close.")
if __name__=="__main__":main()
