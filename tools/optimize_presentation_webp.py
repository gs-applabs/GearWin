from pathlib import Path
from PIL import Image, ImageChops
from urllib.parse import unquote
import json,re,subprocess
root=Path.cwd()
folders=[root/'docs/product-snapshots',root/'docs/img',root/'assets/showcase']
sources=[p for folder in folders if folder.is_dir() for p in folder.rglob('*.png') if p.is_file()]
if not sources: raise RuntimeError('No scoped presentation PNGs')
mapping={}
report=[]
for p in sorted(sources):
    q=p.with_suffix('.webp')
    with Image.open(p) as im:
        original=im.convert('RGBA')
        original.save(q,format='WEBP',lossless=True,method=6,exact=True)
        with Image.open(q) as result:
            assert result.size==original.size and result.convert('RGBA').tobytes()==original.tobytes(),str(p)
    mapping[p.resolve()]=q.resolve()
    report.append({'source':p.as_posix().removeprefix(root.as_posix()+'/'),'webp':q.as_posix().removeprefix(root.as_posix()+'/'),'png_bytes':p.stat().st_size,'webp_bytes':q.stat().st_size})
# Update existing presentation references only; keep original PNGs for legacy links and capture workflows.
files=[root/'README.md',*root.glob('README-*.md'),*root.glob('*.html'),*root.glob('catalog.js'),*root.glob('docs/*.md'),*root.glob('docs/product-snapshots/README.md'),*root.glob('assets/showcase/README.md')]
for f in set(files):
    if not f.is_file():continue
    s=f.read_text(encoding='utf-8-sig')
    def rewrite(m):
        v=m.group(0)
        if '://' in v or v.startswith('//'):return v
        raw=unquote(v)
        if (f.parent/raw).resolve() in mapping:return v[:-4]+'.webp'
        if f.name=='README.md' and f.parent==root and (root/raw).resolve() in mapping:return v[:-4]+'.webp'
        return v
    # Paths in HTML attributes and Markdown link targets, including Unicode and percent encoding.
    changed=re.sub(r'(?<=["(])[^"()\s<>]+\.png(?=[" )])',rewrite,s,flags=re.I)
    if changed!=s:f.write_text(changed,encoding='utf-8')
totals={'count':len(report),'png_bytes':sum(r['png_bytes'] for r in report),'webp_bytes':sum(r['webp_bytes'] for r in report),'source_commit':__import__('os').environ.get('GITHUB_SHA'),'pixel_comparison':'exact RGBA equality','legacy_png_retained':True,'files':report}
dest=root/'docs/WEBP-REPORT.json';dest.parent.mkdir(exist_ok=True)
dest.write_text(json.dumps(totals,ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
print(json.dumps({k:v for k,v in totals.items() if k!='files'}))
