"""Measure only with PIL. FFmpeg unpacks the source sheets at game scale."""
from pathlib import Path
from PIL import Image
import subprocess, json, hashlib
root=Path(__file__).resolve().parent
parts=root/'parts'
parts.mkdir(exist_ok=True)
def box(im,threshold=16):
    return im.getchannel('A').point(lambda a: 255 if a>=threshold else 0).getbbox()
def export(source,cell,key,maxw,maxh):
    src=root/'sources'/(source+'.png')
    im=Image.open(src)
    w,h=im.size
    x=y=0
    if cell is not None:
        w//=2
        h//=2
        x=cell%2*w
        y=cell//2*h
    cutoff=68 if key=='edge_1' else 15
    a,b,c,d=box(im.crop((x,y,x+w,y+h)),cutoff)
    assert min(a,b,w-c,h-d)>2,(key,a,b,c,d,w,h)
    factor=min((maxw-16)/(c-a),(maxh-16)/(d-b))
    sw,sh=round((c-a)*factor),round((d-b)*factor)
    f=f"format=rgba,crop={c-a}:{d-b}:{x+a}:{y+b},scale={sw}:{sh}:flags=area,format=rgba,lut=a='if(lt(val,{cutoff}),0,val)',pad=iw+16:ih+16:8:8:color=black@0"
    out=parts/('red_'+key+'.png')
    subprocess.run(['ffmpeg','-loglevel','error','-y','-i',str(src),'-vf',f,'-frames:v','1',str(out)],check=True)
    pic=Image.open(out)
    l,t,r,u=box(pic,1)
    assert min(l,t,pic.width-r,pic.height-u)>=8 and pic.width<=maxw and pic.height<=maxh
    print(key,pic.size,(l,t,r,u))
    return dict(id='rock_field_v1_red_'+key,key='red_'+key,file=out.name,imageWidth=pic.width,imageHeight=pic.height,sourceRect=[l,t,r-l,u-t],source=src.name,cell=cell,pixelsPerMetre=96,sha256=hashlib.sha256(out.read_bytes()).hexdigest())
specs=[('mass',None,'big_1',692,562),('elements',0,'fang_1',288,540),('elements',1,'slab_1',560,256),('elements',2,'mid_1',259,230),('elements',3,'pile_1',381,170),('detritus',0,'mid_2',302,256),('detritus',1,'small_1',121,124),('detritus',2,'scree_1',433,221),('detritus',3,'edge_1',577,176)]
records=[export(*s) for s in specs]
(root/'preview-parts.json').write_text(json.dumps(records,indent=2)+'\n','utf-8')
