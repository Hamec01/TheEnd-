# The standing skeleton of the game, cut out of the painted lying one (remains-v1/bones_human.png): skull, ribs with the spine, forearm with its hand, a loose bone.
# Until the artist draws a skeleton of its own. Each part looks right; its pivot is in the manifest, pixels.
import json,os
from PIL import Image,ImageDraw,ImageFilter
import numpy as np
HERE=os.path.dirname(os.path.abspath(__file__)); A=os.path.join(HERE,'..','assets'); OUT=os.path.join(A,'skeleton-v1'); S=4
src=Image.open(os.path.join(A,'remains-v1','bones_human.png')).convert('RGBA')
def cut(poly,turn,flip=False,out=2,grow=1.0):
    big=src.resize((src.width*S,src.height*S),Image.LANCZOS); mask=Image.new('L',big.size,0); ImageDraw.Draw(mask).polygon([(x*S,y*S) for x,y in poly],fill=255); mask=mask.filter(ImageFilter.GaussianBlur(S*.35))
    a=np.asarray(big).astype(float); al=np.clip((a[...,3]-150)/80,0,1)*np.asarray(mask)/255; a[...,3]=al*255 # the painted shadow on the ground goes
    im=Image.fromarray(a.astype('uint8'),'RGBA').crop(mask.getbbox())
    pre=np.asarray(im).astype(float); pre[...,:3]*=pre[...,3:]/255; im=Image.fromarray(pre.astype('uint8'),'RGBA').rotate(turn,Image.BICUBIC,expand=True)
    if flip: im=im.transpose(Image.FLIP_LEFT_RIGHT)
    im=im.crop(im.getbbox()); im=im.resize((round(im.width*out/S),round(im.height*out/S)),Image.LANCZOS)
    p=np.asarray(im).astype(float); al=p[...,3:]; p[...,:3]=np.where(al>0,np.clip(p[...,:3]*255/np.maximum(al,1),0,255),0); return Image.fromarray(p.astype('uint8'),'RGBA').filter(ImageFilter.UnsharpMask(1.6,60,2))
parts={
 'skull':cut([(207,92),(199,84),(198,66),(206,50),(222,38),(243,33),(266,37),(284,48),(296,66),(301,86),(296,106),(284,121),(274,126),(271,133),(258,134),(249,133),(240,129),(231,122),(224,113),(222,108),(214,99)],30),
 'ribs':cut([(94,90),(104,87),(120,87),(127,92),(129,82),(137,73),(150,71),(156,68),(172,66),(182,66),(189,72),(195,79),(202,84),(204,96),(203,112),(197,113),(194,106),(186,104),(179,108),(176,117),(166,124),(158,128),(154,133),(142,133),(130,126),(127,116),(112,120),(98,112)],90,True),
 'arm':cut([(24,120),(30,117),(39,121),(37,115),(44,114),(62,119),(78,120),(100,124),(110,126),(118,136),(121,146),(114,151),(104,153),(92,153),(86,146),(78,144),(66,141),(48,137),(34,136),(25,130)],20),
 'bone':cut([(20,122),(20,112),(28,108),(40,109),(60,98),(72,84),(80,79),(92,82),(99,92),(98,102),(88,110),(76,108),(50,116),(38,119),(32,124)],24)}
pivots={'skull':(.46,.9),'ribs':(.5,1.0),'arm':(.08,.5),'bone':(.5,.5)}; sizes={'skull':1.12,'ribs':.56,'arm':.66,'bone':.5} # width in metres
os.makedirs(OUT,exist_ok=True); m={'pack':'skeleton-v1','parts':{}}
for n,im in parts.items(): im.save(os.path.join(OUT,n+'.png')); m['parts'][n]={'file':n+'.png','pivot':[round(im.width*pivots[n][0],1),round(im.height*pivots[n][1],1)],'metres':sizes[n]}
json.dump(m,open(os.path.join(OUT,'manifest.json'),'w',encoding='utf-8'),ensure_ascii=False,indent=1)
