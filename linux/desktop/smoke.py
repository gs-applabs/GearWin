#!/usr/bin/env python3
"""Actual installed native frontend + real kernel backend. No physical SMART read."""
import argparse
from pathlib import Path
import subprocess
import sys
import time
import tkinter as tk

def main():
    p=argparse.ArgumentParser()
    p.add_argument("--backend",type=Path,required=True)
    p.add_argument("--output",type=Path,required=True)
    p.add_argument("--capture",default="/usr/bin/import")
    a=p.parse_args()
    a.output.mkdir(parents=True,exist_ok=True)
    installed=a.backend.resolve().parent.parent
    sys.path.insert(0,str(installed))
    import gearwin
    assert Path(gearwin.__file__).resolve()==installed/"gearwin.py"
    assert gearwin.fmt(0)=="0" and gearwin.fmt(None)=="—" and gearwin.gib(1<<30)=="1 GiB"
    root=tk.Tk();app=gearwin.Desktop(root,a.backend);deadline=time.monotonic()+50;app.refresh()
    while app.future is not None and time.monotonic()<deadline:root.update();time.sleep(.04)
    assert app.future is None and app.snapshot is not None,app.status.get()
    assert app.snapshot["memory"]["totalBytes"]>0
    assert app.metrics["ram"][0].get()!="—"
    assert app.export_button.instate(["!disabled"])
    app.scan_packages();deadline=time.monotonic()+50
    while app.future is not None and time.monotonic()<deadline:root.update();time.sleep(.04)
    assert app.future is None and app.package_snapshot is not None,app.package_status.get()
    assert app.package_snapshot["profile"]["operatingSystem"]=="linux"
    assert all(x["manager"]!="winget" for x in app.package_snapshot["profile"]["backends"])
    app.scan_system();deadline=time.monotonic()+50
    while app.future is not None and time.monotonic()<deadline:root.update();time.sleep(.04)
    assert app.future is None and app.system_snapshot is not None,app.system_status.get()
    assert app.system_snapshot["processes"]["sourceReadable"] is True
    assert len(app.system_snapshot["processes"]["rows"])>0
    for width,height in ((1080,760),(720,560)):
        root.geometry(f"{width}x{height}")
        for dark in (True,False):
            if app.dark!=dark:app.toggle()
            for i,name in enumerate(("overview","storage","sensors","smart","packages","network","system")):
                app.tabs.select(i);root.update_idletasks();root.update();time.sleep(.15)
                assert app.footer.winfo_ismapped() and app.footer.winfo_rooty()+app.footer.winfo_height()<=root.winfo_rooty()+root.winfo_height()
                canvas,frame=app.scroll_pages[i]
                canvas.yview_moveto(0);root.update()
                subprocess.run([a.capture,"-window",hex(root.winfo_id()),str(a.output/f"{'dark' if dark else 'light'}-{name}-{width}.png")],check=True,timeout=10)
                canvas.yview_moveto(1);root.update()
                assert canvas.yview()[1] >= .99
                assert frame.winfo_height()>=frame.winfo_reqheight()
                canvas.yview_moveto(0)
    app.close();print("Installed native Linux GUI: live backend, twenty-eight native screenshots, scrolling and clean close.")
if __name__=="__main__":main()
