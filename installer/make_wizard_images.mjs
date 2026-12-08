// Deterministic GearWin product icon and installer artwork; no runtime/build dependency.
// GS mark is a four-colour raster adaptation of gs-applabs/gs-applabs assets/logo.svg, 96px.
import { writeFileSync, mkdirSync } from 'node:fs';
import { dirname, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
const root = resolve(dirname(fileURLToPath(import.meta.url)), '..');
const logoRle = "MP0RYP0lTP01PP1BNP1JLP1RJP1ZHP1hGP1lEFHGTRBB5kEIPfY9BDUO4Q45ADUK8Qo1ADEK+Q5hCv0FBmEG/QkKWQb9EQpVBv0VBlEG/RkKTQbtCiEGTQbpEh0GTQbpEh0GSQrpEh0KRQrtCiEKRQr9HQpFCv0dCkUK/R0KRQr9HQpFCv0dCkUK/R0KRQr9HQpFCl0CIyUCHwJFCkUKVTcVM0EKRQpNAjsRN0EKRQpJAh8GEwINGwoPRQpFCkUCEwIhAhETaQpFCkUTPQIPbQpFCkECD0ECD20KRQpBDwJBAg8CaQpFCkEPSRdlCkUKQQ9JIwJVCkUKPQIPFScNK00KRQo9Ag8VJxECK0UKRQo9Ag8VJxkCJ0EKRQpBDxkSDykbAj0KRQpBEykPMRc9CkUKQRMpDzUTPQpFCkECEyUPNRM9CkUKRRchDzUTPQpFCkkXAhECEwkLAhECE0EKRQpJAkMFAjtBCkUKUTsJO0UKRQpVAisCEQIrAkkKRQphAg8GKQoHBlUKRQr9HQpFCv0dCkUK/R0KRQr9HQpFCv0dCkUK/R0KRQr9HQpFCv0dCkUK/R0KRQo5CgkOCQ4JAhUGDQoNCjUKRQo5CgkCBQIJAgUCCQIVBg0CAQYFBj0KRQo5AgECCQYBAgkGAQIJAhEOCQIBAg0KNQpFCjkKCQoNCg0CEQ4JAgUCDQY1CkUKNQYBBgUCFQIVAhECBQIJAgEGEQI1CkUKNQIJAgUCFQIVCgkCBQIJCg0KNQpFCv0dCkUK/R0KRQr9HQpJBv0dBk0G/R0GTQb9HQZNCv0ZBlEG/RUKUQr9EQZZCv0JBmEG/QUKZQr5CjEANQrxCjUAOQ7hDjUEPfY9CEHqPRBNxlEQ/WUY/WEc/Vkk/VEs/Uk0/UE8/TVM/SVg/REw";
function hardware(png) {
 const C={blue:[46,128,191],cyan:[52,172,198],dark:[35,59,86],slate:[87,112,139],light:[181,208,225],gold:[222,170,75],green:[33,135,118],purple:[105,106,194],ink:[25,42,66],silver:[216,226,237],mint:[98,199,168]};
 const rect=(x,y,w,h,r=0)=>(a,b)=>{if(a<x||a>x+w||b<y||b>y+h)return false;let dx=Math.max(x+r-a,0,a-(x+w-r)),dy=Math.max(y+r-b,0,b-(y+h-r));return dx*dx+dy*dy<=r*r;};
 const circle=(x,y,r)=>(a,b)=>Math.hypot(a-x,b-y)<=r;
 const ring=(x,y,outer,inner)=>(a,b)=>{let d=Math.hypot(a-x,b-y);return d<=outer&&d>=inner;};
 const poly=pts=>(x,y)=>{let ok=false;for(let i=0,j=pts.length-1;i<pts.length;j=i++){let a=pts[i],b=pts[j];if((a[1]>y)!==(b[1]>y)&&x<(b[0]-a[0])*(y-a[1])/(b[1]-a[1])+a[0])ok=!ok;}return ok;};
 const line=(x1,y1,x2,y2,t)=>(x,y)=>{let dx=x2-x1,dy=y2-y1,q=Math.max(0,Math.min(1,((x-x1)*dx+(y-y1)*dy)/(dx*dx+dy*dy)));return Math.hypot(x-x1-q*dx,y-y1-q*dy)<=t/2;};
 const icons={};
 function make(name,fn){let shapes=[];let add=(col,s)=>shapes.push([C[col],s]);fn(add);icons[name]=png(320,208,(x,y)=>{let count=0,counts=new Map(),best=null,bestN=0;for(let j=0;j<3;j++)for(let i=0;i<3;i++){let a=(x+(i+.5)/3)*240/320,b=(y+(j+.5)/3)*156/208;for(let k=shapes.length-1;k>=0;k--){let [col,s]=shapes[k];if(s(a,b)){count++;let n=(counts.get(col)||0)+1;counts.set(col,n);if(n>bestN){bestN=n;best=col;}break;}}}return count?[...best,Math.round(255*count/9)]:[0,0,0,0];});}
 make("cpu",a=>{for(let k=0;k<8;k++){let q=68+k*14;a("gold",rect(q,12,7,18,1));a("gold",rect(q,126,7,18,1));}for(let k=0;k<6;k++){let q=36+k*16;a("gold",rect(43,q,20,7,1));a("gold",rect(177,q,20,7,1));}a("blue",rect(60,24,120,108,10));a("dark",rect(77,41,86,74,7));a("cyan",rect(90,52,60,52,6));for(let i=0;i<3;i++){a("light",rect(98+i*18,61,7,34,2));}a("gold",circle(70,34,3));});
 make("ram",a=>{a("green",rect(15,48,210,61,6));a("mint",rect(22,52,196,5,2));for(let i=0;i<7;i++){let x=28+i*26;a("dark",rect(x,64,19,30,3));a("slate",rect(x+3,67,13,4,1));}for(let i=0;i<29;i++){if(i===13||i===14)continue;a("gold",rect(25+i*6.6,100,4,15,1));}a("silver",circle(20,78,2));a("silver",circle(220,78,2));});
 make("gpu",a=>{a("slate",rect(14,32,14,100,2));a("silver",rect(10,38,10,14,1));a("silver",rect(10,67,10,14,1));a("purple",rect(28,38,196,84,8));a("dark",rect(40,47,172,65,6));for(let cx of [85,166]){a("slate",circle(cx,79,29));a("ink",circle(cx,79,25));for(let i=0;i<6;i++){let t=i*Math.PI/3,px=cx+Math.cos(t)*14,py=79+Math.sin(t)*14;a("cyan",circle(px,py,8));}a("light",circle(cx,79,7));}for(let i=0;i<12;i++)a("gold",rect(54+i*7,122,5,8,1));});
 make("disk",a=>{a("blue",rect(53,15,134,126,11));a("slate",circle(116,73,48));a("silver",circle(116,73,41));a("light",ring(116,73,32,29));a("slate",circle(116,73,11));a("cyan",circle(116,73,5));a("dark",circle(168,114,11));a("dark",line(168,114,128,78,8));a("gold",line(128,78,119,70,4));for(let x of [65,175])for(let y of [26,130])a("silver",circle(x,y,3));});
 make("ssd",a=>{a("blue",rect(50,22,140,111,12));a("cyan",rect(61,32,118,9,3));for(let i=0;i<3;i++){a("dark",rect(67+i*37,50,30,42,4));a("slate",rect(73+i*37,56,18,7,1));}a("slate",rect(76,106,88,9,2));for(let i=0;i<12;i++)a("gold",rect(79+i*7,124,5,12,1));});
 make("nvme",a=>{a("green",rect(15,54,211,48,6));a("mint",rect(19,58,200,4,1));for(let i=0;i<4;i++){let x=36+i*35;a("dark",rect(x,65,28,26,3));a("slate",rect(x+5,70,18,5,1));}a("purple",rect(180,65,20,26,3));for(let i=0;i<6;i++)a("gold",rect(213,58+i*7,14,4,1));a("gold",ring(25,78,7,3));});
 return icons;
}
function art(logoRle) {
 const alphabet="ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/";
 function b64(a){let s="";for(let i=0;i<a.length;i+=3){let x=a[i],y=a[i+1]||0,z=a[i+2]||0;s+=alphabet[x>>2]+alphabet[((x&3)<<4)|(y>>4)]+(i+1<a.length?alphabet[((y&15)<<2)|(z>>6)]:"=")+(i+2<a.length?alphabet[z&63]:"=");}return s;}
 function un64(s){let out=[];for(let i=0;i<s.length;i+=4){let a=alphabet.indexOf(s[i]),b=alphabet.indexOf(s[i+1]),c=alphabet.indexOf(s[i+2]),d=alphabet.indexOf(s[i+3]);out.push((a<<2)|(b>>4));if(c>=0)out.push(((b&15)<<4)|(c>>2));if(d>=0)out.push(((c&3)<<6)|d);}return out;}
 let lm=[];for(let v of un64(logoRle)){for(let j=0;j<(v>>2)+1;j++)lm.push(v&3);}if(lm.length!==9216)throw Error("logo raster length "+lm.length);
 const be=n=>[n>>>24,(n>>>16)&255,(n>>>8)&255,n&255],le=n=>[n&255,(n>>>8)&255,(n>>>16)&255,n>>>24];
 function crc(a){let c=-1;for(let b of a){c^=b;for(let j=0;j<8;j++)c=(c>>>1)^((c&1)?0xedb88320:0);}return (c^-1)>>>0;}
 function chunk(name,data){let a=[...name].map(x=>x.charCodeAt(0)).concat(data);return be(data.length).concat(a,be(crc(a)));}
 function zip(a){let out=[0x78,0x01],s1=1,s2=0;for(let i=0;i<a.length;i+=65535){let v=a.slice(i,i+65535),n=v.length;out=out.concat([i+n===a.length?1:0,n&255,n>>8,(~n)&255,((~n)>>8)&255],v);}for(let n of a){s1=(s1+n)%65521;s2=(s2+s1)%65521;}return out.concat(be(((s2<<16)|s1)>>>0));}
 function png(w,h,pixel){let palette=[],lut=new Map(),rows=[];for(let y=0;y<h;y++){rows.push(0);for(let x=0;x<w;x++){let p=pixel(x,y);let key=p.join(",");let i=lut.get(key);if(i===undefined){i=palette.length;palette.push(p);lut.set(key,i);if(i>=256)throw Error("palette overflow");}rows.push(i);}}return [137,80,78,71,13,10,26,10].concat(chunk("IHDR",be(w).concat(be(h),[8,3,0,0,0])),chunk("PLTE",palette.flatMap(p=>p.slice(0,3))),chunk("tRNS",palette.map(p=>p[3])),chunk("IDAT",zip(rows)),chunk("IEND",[]));}
 const colors=[[20,127,186],[69,103,206],[33,151,192]];
 const gears=[[.24,.27,.198,colors[0],8],[.76,.27,.198,colors[1],8],[.50,.65,.29,colors[2],10]];
 function gearAt(u,v){for(let [cx,cy,r,col,n] of gears){let x=(u-cx)/r,y=(v-cy)/r,dist=Math.hypot(x,y),a=Math.atan2(y,x),tooth=Math.cos(a*n);if(dist>.32&&dist<((tooth>.38)?1:.78))return col;}return null;}
 function icoPixel(x,y,w){let c=[0,0,0],n=0;for(let j=0;j<4;j++)for(let i=0;i<4;i++){let p=gearAt((x+(i+.5)/4)/w,(y+(j+.5)/4)/w);if(p){n++;c=p;}}return n?[...c,Math.round(n*255/16)]:[0,0,0,0];}
 function small(s){return png(s,s,(x,y)=>icoPixel(x,y,s));}
 function large(w,h){return png(w,h,(x,y)=>{let u=(x+.5)/w,v=(y+.5)/h;let bgstep=Math.min(15,Math.floor((v*.85+u*.15)*16));let bg=[12+bgstep,28+bgstep*2,53+bgstep*3,255];let xx=(u-.11)/.78,yy=(v-.075)/(.78*w/h);if(xx>=0&&xx<1&&yy>=0&&yy<1){let g=gearAt(xx,yy);if(g)return [Math.min(255,g[0]+53),Math.min(255,g[1]+35),Math.min(255,g[2]+25),255];}
 if(u>.15&&u<.85&&Math.abs(v-.61)<.0025)return [77,109,155,255];
 let sz=.56,lx=(u-(1-sz)/2)/sz,ly=(v-.685)/(sz*w/h);if(lx>=0&&lx<1&&ly>=0&&ly<1){let p=lm[Math.floor(ly*96)*96+Math.floor(lx*96)];if(p)return [[0,0,0,0],[20,29,45,255],[93,161,245,255],[248,250,252,255]][p];}return bg;});}
 function buildIco(pixel) {
 const sizes=[16,24,32,48,64,128,256],le16=n=>[n&255,(n>>8)&255],le32=n=>[n&255,(n>>>8)&255,(n>>>16)&255,n>>>24];
 // Windows DIB ICO: 32-bit BGRA XOR data, bottom-up, followed by DWORD-aligned 1-bit AND mask.
 function frame(s){const stride=Math.ceil(s/32)*4,mask=new Uint8Array(stride*s),pixels=new Uint8Array(s*s*4);for(let y=0;y<s;y++){for(let x=0;x<s;x++){const [r,g,b,a]=pixel(x,y,s),row=s-y-1,off=(row*s+x)*4;pixels[off]=b;pixels[off+1]=g;pixels[off+2]=r;pixels[off+3]=a;if(a===0)mask[row*stride+(x>>3)]|=128>>(x&7);}}
  const header=[...le32(40),...le32(s),...le32(s*2),...le16(1),...le16(32),...le32(0),...le32(pixels.length+mask.length),...le32(0),...le32(0),...le32(0),...le32(0)];return header.concat(Array.from(pixels),Array.from(mask));}
 const data=sizes.map(frame);let offset=6+sizes.length*16,header=[0,0,1,0,...le16(sizes.length)];for(let i=0;i<sizes.length;i++){let s=sizes[i]%256,b=data[i];header.push(s,s,0,0,1,0,32,0,...le32(b.length),...le32(offset));offset+=b.length;}return header.concat(...data);
}
 function ico(){return buildIco(icoPixel);}
 let output={};for(let [n,f] of [[100,1],[125,1.25],[150,1.5],[200,2]]){output[`installer/wizard/large-${n}.png`]=large(Math.round(164*f),Math.round(314*f));output[`installer/wizard/small-${n}.png`]=small(Math.round(55*f));}output["wpf/OptimizerWpf/AppIcon.ico"]=ico();for(const [kind,data] of Object.entries(hardware(png))) output[`wpf/OptimizerWpf/Assets/${kind}-icon.png`]=data;return {output,b64};
}
const { output } = art(logoRle);
for (const [path, data] of Object.entries(output)) {
  const dst = resolve(root, path);
  mkdirSync(dirname(dst), {recursive: true});
  writeFileSync(dst, Uint8Array.from(data));
}
