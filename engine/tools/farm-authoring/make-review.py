from pathlib import Path
import json,argparse
parser=argparse.ArgumentParser();parser.add_argument('--species',nargs='+');parser.add_argument('--output',default='farm-actions');args=parser.parse_args()
engine=Path(__file__).resolve().parents[2]
m=json.loads((engine/'assets/chibi-farm-v1/manifest.json').read_text('utf-8'))
if args.species:
    assert set(args.species)<={s['id']for s in m['species']}
    m={**m,'species':[s for s in m['species']if s['id']in args.species],'animations':[a for a in m['animations']if a['beast']in args.species]}
html='''<!doctype html><meta charset="utf-8"><title>THE END · Домашние животные</title>
<style>body{background:#181b18;color:#eee;font:16px system-ui;margin:24px}button,select{font:inherit;margin:4px;padding:8px}main{display:flex;flex-wrap:wrap;gap:12px}.card{width:280px;background:#344037;padding:12px;border-radius:8px}.sprite{width:256px;height:192px;background-size:2048px 192px;background-repeat:no-repeat}small{color:#bbb}h1{font-size:24px}</style>
<h1>THE END · Домашние животные</h1><p>Видов: __COUNT__. Стрелки вправо/влево отражаются один раз. Смерть — один раз, с удержанием последнего кадра.</p>
<div id="actions"></div><button id="restart">Сначала</button><button id="pause">Пауза</button><select id="direction"><option value="right">Вправо</option><option value="left">Влево</option></select><select id="bg"><option value="#344037">Тёмная земля</option><option value="#5d7837">Трава</option></select><main></main>
<script>const pack=__DATA__;let action='walk',start=performance.now(),paused=false,freeze=0;const main=document.querySelector('main');
function render(){main.innerHTML='';for(const s of pack.species){const a=pack.animations.find(a=>a.beast===s.id&&a.action===action);if(!a)continue;const card=document.createElement('div');card.className='card';card.style.background=document.querySelector('#bg').value;const title=document.createElement('div');title.textContent=s.name;card.append(title);const el=document.createElement('div');el.className='sprite';el.style.backgroundImage='url(../../assets/chibi-farm-v1/'+a.directions[document.querySelector('#direction').value]+')';el.dataset.id=a.id;card.append(el);const text=document.createElement('small');text.textContent=action+' · '+a.fps+' к/с · '+(a.loop?'цикл':'один раз');card.append(text);main.append(card)}start=performance.now();freeze=0}
for(const name of ['idle','walk','run','eat','sleep','hurt','death','attack','guard','sit','alert','voice']){const b=document.createElement('button');b.textContent=({idle:'Стоит',walk:'Идёт',run:'Бежит',eat:'Ест',sleep:'Спит',hurt:'Больно',death:'Смерть',attack:'Атака',guard:'Угроза',sit:'Сидит',alert:'Настороже',voice:'Голос'})[name];b.onclick=()=>{action=name;render()};document.querySelector('#actions').append(b)}
document.querySelector('#restart').onclick=()=>{start=performance.now();freeze=0};document.querySelector('#direction').onchange=render;document.querySelector('#bg').onchange=render;
document.querySelector('#pause').onclick=()=>{if(paused)start=performance.now()-freeze;else freeze=performance.now()-start;paused=!paused;document.querySelector('#pause').textContent=paused?'Продолжить':'Пауза'};
function tick(now){const t=paused?freeze:now-start;for(const el of document.querySelectorAll('.sprite')){const a=pack.animations.find(a=>a.id===el.dataset.id);let i=Math.floor(t*a.fps/1000);i=a.loop?i%8:Math.min(i,7);el.style.backgroundPosition=(-i*256)+'px 0'}requestAnimationFrame(tick)}render();requestAnimationFrame(tick);
</script>'''.replace('__DATA__',json.dumps(m,ensure_ascii=False)).replace('__COUNT__',str(len(m['species'])))
out=engine/'art-reviews'/args.output;out.mkdir(parents=True,exist_ok=True)
(out/'review.html').write_text(html,'utf-8')
