"""White feathers on the accepted brown hen, preserving skin, legs and poses."""
from pathlib import Path
from PIL import Image,ImageFilter
import json,base64,hashlib,colorsys
engine=Path(__file__).resolve().parents[2];pack=engine/'assets/chibi-farm-v1';out=engine/'art-reviews/white-hen-palette'
for p in [out,out/'svg',out/'frames']:p.mkdir(parents=True,exist_ok=True)
m=json.loads((pack/'manifest.json').read_text('utf-8'));motions=[a for a in m['animations']if a['beast']=='hen_brown'];jobs=[];hashes={};landmarks=[]
values=[0,.38,.68,.82,.91,.97,1]
palette={'hen_white':dict(name='Белая курица',baseId='hen_brown',description='Белые рисованные перья, сохранены красный гребень, клюв и лапы; исходные движения hen_brown.',r=values,g=[x*.99 for x in values],b=[x*.96 for x in values])}
for motion in motions:
    for i in range(8):
        src=pack/'frames'/f'hen_brown_{motion["action"]}-right-{i}.png';raw=src.read_bytes();hashes[src.as_posix()]=hashlib.sha256(raw).hexdigest()
        im=Image.open(src).convert('RGBA');alpha=im.getchannel('A');b=alpha.getbbox();px=im.load();rects=[]
        thick=alpha.point(lambda a:255 if a>80 else 0).filter(ImageFilter.MinFilter(19)).filter(ImageFilter.MaxFilter(19)).load()
        for y in range(b[1],b[3]):
            for x in range(b[0],b[2]):
                r,g,blue,a=px[x,y]
                if a<8:continue
                hue,sat,value=colorsys.rgb_to_hsv(r/255,g/255,blue/255)
                rx=(x-b[0])/(b[2]-b[0]);ry=(y-b[1])/(b[3]-b[1])
                # Track red skin by hue, and thin appendages by the actual silhouette,
                # so the comb/raised feet keep their colour while pecking or running.
                # Comb/wattle reds also include their warm painted highlights.
                # Keep the skin only near the head, not reddish body shadows.
                skin=(hue<.036 or hue>.975)and sat>.28 and value>.10 and rx>.52
                # A bounding-box fraction alone included an entire strip of
                # belly plumage. Feet are anatomical exceptions per pose:
                # sitting/sleeping hens have no exposed legs, fallen hens
                # expose them behind the folded wing rather than below it.
                action=motion['action']
                if action in ['sleep','sit']:
                    legs=False
                elif action=='death' and i>=3:
                    legs=x<205 and y>299
                else:
                    legs=y>=310
                    if action=='run':legs=ry>.72 and thick[x,y]<128
                # The beak is at the extreme right of the head, including
                # its shaded lower half. Do not select the orange neck.
                beak=.035<hue<.18 and sat>.18 and rx>.94 and value>.08
                if skin or legs or beak:rects.append(f'<rect x="{x}" y="{y}" width="1" height="1"/>')
        mask='<svg xmlns="http://www.w3.org/2000/svg" width="512" height="384">'+''.join(rects)+'</svg>'
        uri='data:image/png;base64,'+base64.b64encode(raw).decode();maskUri='data:image/svg+xml;base64,'+base64.b64encode(mask.encode()).decode()
        channels=''.join(f'<feFunc{c.upper()} type="table" tableValues="'+' '.join(map(str,palette['hen_white'][c]))+'"/>'for c in ['r','g','b'])
        svg=f'<svg xmlns="http://www.w3.org/2000/svg" width="512" height="384"><defs><filter id="feathers" x="0" y="0" width="1" height="1" color-interpolation-filters="sRGB"><feColorMatrix in="SourceGraphic" type="saturate" values="0" result="grey"/><feComponentTransfer in="grey" result="white">{channels}<feFuncA type="identity"/></feComponentTransfer><feImage href="{maskUri}" x="0" y="0" width="512" height="384" result="keep"/><feComposite in="SourceGraphic" in2="keep" operator="in" result="skin"/><feComposite in="skin" in2="white" operator="atop"/></filter></defs><image href="{uri}" width="512" height="384" filter="url(#feathers)"/></svg>'
        name=f'hen_white_{motion["action"]}-right-{i}';file=out/'svg'/(name+'.svg');file.write_text(svg,'utf-8')
        jobs.append(dict(id='hen_white',action=motion['action'],frame=i,svg=file.as_posix(),png=(out/'frames'/(name+'.png')).as_posix()));landmarks.append(dict(id='hen_white',action=motion['action'],frame=i,earNotch=None))
for name,value in [('jobs',jobs),('source-hashes',hashes),('landmarks',landmarks),('palette',palette)]:
    (out/(name+'.json')).write_text(json.dumps(value,ensure_ascii=False,indent=2)+'\n','utf-8')
print('Prepared',len(jobs),'white hen frames from',len(motions),'existing motions')
