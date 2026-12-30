"""Package Composer renders into moving review; never alter source horse art."""
from pathlib import Path
import json,html
from PIL import Image,ImageDraw,ImageFont
HERE=Path(__file__).resolve().parent
manifest=json.loads((HERE/'manifest.json').read_text('utf-8'))
preview=HERE/'preview';preview.mkdir(exist_ok=True)
font=ImageFont.truetype('C:/Windows/Fonts/arial.ttf',18)
cards=[]
contact=Image.new('RGB',(1536,((len(manifest['actions'])+3)//4)*410),(39,34,30));draw=ImageDraw.Draw(contact)
for index,a in enumerate(manifest['actions']):
 for view in ('right','left'):
  files=sorted((HERE/'frames'/a['id']/view).glob('*.png'))
  assert len(files)==a['previewFrames'],(a['id'],view,len(files))
  frames=[Image.open(p).convert('RGB') for p in files]
  duration=[round((i+1)*1000/a['previewFps'])-round(i*1000/a['previewFps']) for i in range(len(frames))]
  frames[0].save(preview/(a['id']+'-'+view+'.webp'),save_all=True,append_images=frames[1:],duration=duration,loop=0,quality=88,method=4)
  if view=='right':
   im=frames[len(frames)//2].copy();im.thumbnail((384,374));x=index%4*384;y=index//4*410
   contact.paste(im,(x,y+34));draw.text((x+8,y+7),a['label'],font=font,fill='#efddc3')
 cards.append('<section><h2>'+html.escape(a['label'])+'</h2><div class="pair">'+''.join('<img src="preview/'+a['id']+'-'+v+'.webp" alt="'+v+'" loading="lazy">' for v in ('right','left'))+'</div><p>'+html.escape(a['id'])+' · '+str(a['durationMs'])+' мс · <a href="review/'+a['id']+'/xray-right.png">X-Ray RIGHT</a> · <a href="review/'+a['id']+'/xray-left.png">LEFT</a> · <a href="review/'+a['id']+'/diagnostics.json">JSON</a></p></section>')
contact.save(preview/'all-actions.jpg',quality=92)
combat=[a for a in manifest['actions'] if a.get('weapon')]
for mode,column in [('rig',1),('depth',2),('skeleton',3),('normal',0)]:
 for view in ('right','left'):
  sheet=Image.new('RGB',(1200,len(combat)*228),(39,34,30));d=ImageDraw.Draw(sheet)
  for row,a in enumerate(combat):
   im=Image.open(HERE/'review'/a['id']/('xray-'+view+'.png')).convert('RGB')
   diag=json.loads((HERE/'review'/a['id']/'diagnostics.json').read_text('utf-8'))
   markers=diag['markers'];chosen=[round(i*(len(markers)-1)/5) for i in range(6)]
   d.text((8,row*228+3),a['label']+' · '+view+' · '+mode,font=font,fill='#efddc3')
   for col,phase in enumerate(chosen):
    crop=im.crop((column*320,72+phase*356,(column+1)*320,72+phase*356+320));crop=crop.resize((200,200),Image.Resampling.LANCZOS)
    sheet.paste(crop,(col*200,row*228+26))
  sheet.save(preview/('combat-'+mode+'-'+view+'.jpg'),quality=94)
variant_files=sorted((HERE/'variants').glob('*.png'))
if variant_files:
 sheet=Image.new('RGB',(1536,((len(variant_files)+3)//4)*410),(39,34,30));d=ImageDraw.Draw(sheet)
 for i,p in enumerate(variant_files):
  im=Image.open(p).convert('RGB');im.thumbnail((384,374));x=i%4*384;y=i//4*410;sheet.paste(im,(x,y+34));d.text((x+8,y+7),p.stem,font=font,fill='#efddc3')
 sheet.save(preview/'breed-fits.jpg',quality=94)
(HERE/'index.html').write_text('''<!doctype html><html lang="ru"><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>Чиби · посадка и верховой бой</title><style>body{margin:0;background:#211e1a;color:#ecdecc;font:16px/1.5 system-ui}main{max-width:1180px;padding:24px;margin:auto}section{padding:18px;border:1px solid #5f4939;margin:20px 0;border-radius:12px;background:#302a23}h1,h2{font-family:Georgia,serif}img{max-width:100%;height:auto}.pair{display:flex}.pair img{width:50%}a{color:#e4b578}</style><main><h1>Чиби · живая посадка и верховой бой</h1><p>18 движений на гнедом: независимый наклон корпуса и головы, облегчение в седле, повод и хват. Готовая внешность чиби сохранена. Движения коня и его покадровые якоря взяты из horse-strips-v1.</p><p><a href="asset-composer-project.json" download>Открыть проект в Asset Composer</a> · <a href="manifest.json">Движения и размеры обзора</a> · <a href="NEXT_STAGE.md">Сдача и ограничения</a></p><p>Нативные клипы: 24 кадра/с. Обзор: 12 кадров/с, камера неизменна в пределах каждого движения и общая для RIGHT/LEFT. Одноразовые действия здесь повторяются для просмотра. Предпросмотры с зелёной подложкой; прозрачные художественные источники находятся внутри проекта.</p><p>В Composer: «Персонажи» → выбрать коня → «Всадник и верховой бой». Выбор 16 вариантов использует их собственный PPM. Прыжок доступен только при наличии прыжка у выбранного коня; поклон на колено — у Золотой Дюны. Бой использует имеющийся у породы ход, без выдумывания отсутствующих лент.</p>'''+''.join(cards)+'</main></html>',encoding='utf-8')
print('PACKAGED',len(cards),'actions,',len(cards)*2,'moving previews')
