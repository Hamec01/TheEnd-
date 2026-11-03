"""Prepare a new catalogue from lore; --apply uses the admin's validated atomic import.
Full pre-reset backup and preserved blacksmith hashes are written before any replacement.
"""
import copy
import hashlib
import json
import sys
import urllib.request
from datetime import datetime, timezone
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / 'engine/output/content-rebuild'
OUT.mkdir(parents=True, exist_ok=True)
API = 'http://127.0.0.1:3000/api/content/'

def api(path, body=None):
    req = urllib.request.Request(API + path, data=None if body is None else json.dumps(body, ensure_ascii=False).encode(), headers={'Content-Type': 'application/json'})
    with urllib.request.urlopen(req, timeout=60) as res:
        return json.load(res)

backup = OUT / 'before-reset.json'
if not backup.exists():
    backup.write_text(json.dumps(api('export'), ensure_ascii=False, indent=2), encoding='utf-8')
old = json.loads(backup.read_text(encoding='utf-8'))
data = copy.deepcopy(old['content'])
now = datetime.now(timezone.utc).isoformat()
stamp = dict(createdAt=now, updatedAt=now)
tag = 'new-world-v1'

def material(id, name, category, description, lore, hardness=30, density=30, durability=40, damage=1, armor=1, price=1):
    return dict(id=id, name=name, category=category, region='Терамор', rarity='common', properties=[], averageMarketPrice=price,
                gameplayDescription=description, loreDescription=lore, isEnabled=True, **stamp,
                craftingProperties=dict(tags=[tag], roles=['main_material'], professions=['blacksmithing'], tier='common',
                    physical=dict(hardness=hardness, density=density, durability=durability),
                    blacksmith=dict(canBeMainMaterial=True, damageMultiplier=damage, armorMultiplier=armor)))

data['materials'] = [
 material('nw_zeptrite_ore','Зептиритовая руда','metal','Сырая руда. Два куска и один уголь дают слиток; сама руда для клинка непригодна.','Зептирит добывают в глубинах Терамора. Источник: «Заметки Бромбли: Металлы». Рудная форма и выход плавки — игровой рецепт.',50,85,60),
 material('nw_zeptrite','Зептиритовый слиток','metal','Тяжёлый прочный металл с тусклым жёлтым блеском. Твёрдость 70/100, плотность 85/100, долговечность 80/100. Множители основы: урон ×1.10, защита ×1.20.','По Бромбли зептирит — тяжёлый прочный металл Терамора для доспехов и инструментов. Короткий меч и числовые свойства — новая игровая интерпретация.',70,85,80,1.1,1.2,8),
 material('nw_gnomeheart','Древесина «Сердце Гнома»','wood','Плотная заготовка для рукояти. Изолирует ладонь от нагретого металла; не усиливает урон клинка.','«Сердце Гнома» — невысокое прочное дерево Терамора с грубой корой и толстыми ветвями, используемое гномами в строительстве. Источник: «Заметки Бромбли: Деревья». Применение в рукояти — игровой дизайн.',45,35,65,price=4),
 material('nw_charcoal','Древесный уголь','other','Топливо горна; расходуется при плавке и ковке. В материальный состав готового предмета не входит.','Обычный ремесленный расходник. Не новый магический металл.',5,10,5),
 material('nw_leather','Выделанная кожа','leather','Гибкая прочная кожа для обмотки рукояти и ремней нагрудника.','Обычная выделанная кожа местных мастерских; добавлена для первой ремесленной цепочки.',15,15,45,price=3),
 material('nw_linen','Льняное полотно','cloth','Мягкая подкладка под нагрудник. Предохраняет одежду от трения пластин.','Обычная ткань деревенской мастерской; добавлена для первой ремесленной цепочки.',5,8,25,price=2),
]
def stack(id, quantity): return dict(materialId=id, quantity=quantity)
def item(id,name,kind,slot,composition,description,damage=0,armor=0,price=0):
    return dict(id=id,name=name,type=kind,slot=slot,rarity='common',price=price,stackable=False,maxStack=1,isEnabled=True,
      damageMin=damage,damageMax=damage,armorValue=armor,handsRequired=1,damageCategory='physical',physicalType='slash',
      requiredStats={},bonuses={},gameplayDescription=description,loreDescription='Материалы и происхождение указаны в составе. Предмет создан для новой деревни Терамора.',
      composition=composition,tags=[tag],**stamp)
data['items']=[
 item('nw_zeptrite_sword','Короткий зептиритовый меч','weapon','rightHand',[stack('nw_zeptrite',3),stack('nw_gnomeheart',1),stack('nw_leather',1)],'Короткий клинок для тесного боя. Основа урона 18, зептирит ×1.10 → 20 урона за реальное попадание. Рукоять из Сердца Гнома, кожаная обмотка.',18,price=120),
 item('nw_zeptrite_armor','Зептиритовый нагрудник','armor','chest',[stack('nw_zeptrite',5),stack('nw_linen',2),stack('nw_leather',2)],'Единый слот брони чиби, без сапог и перчаток. Основа защиты 20, зептирит ×1.20 → 24% снижения физического урона.',armor=20,price=160),
 item('nw_old_sword','Меч Тихона','quest','none',[stack('nw_zeptrite',2),stack('nw_gnomeheart',1)],'Старый клинок со сбитой кромкой. Память о товарище Тихона; вернуть владельцу, для боя не пригоден.'),
]
def recipe(id,name,inputs,outmat=None,outitem=None,fee=0,seconds=3):
    return dict(id=id,name=name,description='Материалы списываются при начале работы. Кузнец берёт оплату, самостоятельная работа у горна бесплатна.',status='active',recipeType='smelting' if outmat else 'blacksmith_craft',professionId='blacksmithing',stationType='forge',requiredProfessionLevel=1,inputMaterials=inputs,inputItems=[],outputMaterials=outmat or [],outputItems=outitem or [],goldCost=fee,timeSeconds=seconds,successChance=100,failureMode='none',isRepeatable=True,isEnabled=True,tags=[tag],**stamp)
data['craftingRecipes']=[
 recipe('nw_smelt','Плавка зептирита',[stack('nw_zeptrite_ore',2),stack('nw_charcoal',1)],[stack('nw_zeptrite',1)],fee=1),
 recipe('nw_forge_sword','Ковка короткого меча',data['items'][0]['composition']+[stack('nw_charcoal',1)],outitem=[dict(itemId='nw_zeptrite_sword',quantity=1)],fee=8,seconds=8),
 recipe('nw_forge_armor','Ковка нагрудника',data['items'][1]['composition']+[stack('nw_charcoal',1)],outitem=[dict(itemId='nw_zeptrite_armor',quantity=1)],fee=12,seconds=10),
]
def objective(id,type,target,text): return dict(id=id,type=type,targetId=target,description=text,requiredCount=1,required=True)
def quest(id,title,description,goals,gold,npc):
    return dict(id=id,title=title,adminDescription=description,playerDescription=description,category='npc',status='active',npcId=npc,isRepeatable=False,isHidden=False,steps=[dict(id=id+'_step',questId=id,title=title,journalText=description,order=1,objectives=goals)],triggers=[],conditions=[],rewards=[dict(id=id+'_reward',type='gold',amount=gold)],failureConsequences=[],flags={'newWorld':True},**stamp)
data['quests']=[
 quest('nw_well_memory','Память на дне','Тихон просит вернуть меч погибшего товарища из колодца. Для него это память, а не товар.',[objective('find_sword','collect_item','nw_old_sword','Поднять меч из колодца и вернуть Тихону')],60,'npc_village_elder_v1'),
 quest('nw_first_forge','Клинок, который выдержит','Руден предложил сделать меч и нагрудник из зептирита, проверить их на арене и рассказать о результате. Работа кузнеца тоже засчитывается.',[objective('craft_sword','craft_item','nw_zeptrite_sword','Выковать или заказать короткий меч'),objective('craft_armor','craft_item','nw_zeptrite_armor','Выковать или заказать нагрудник'),objective('arena_win','survive_battle','arena','Победить в бою на арене')],80,'npc_village_blacksmith_v1'),
]
data['quests'][0]['flags']['worldRules']=dict(mineMaterialId='nw_zeptrite_ore',mineCapacity=40,wellItemId='nw_old_sword',arenaNpcId='npc_village_enemy_v1')
def cond(type,key): return dict(id=type+'_'+key,type=type,key=key)
def choice(id,text,next=None,conditions=None,actions=None): return dict(id=id,text=text,nextNodeId=next,conditions=conditions or [],actions=actions or [])
def action(type,quest): return dict(type=type,questId=quest)
def node(id,text,choices): return dict(id=id,speaker='npc',text=text,choices=choices)
def dialogue(id,npc,title,nodes): return dict(id=id,npcId=npc,title=title,status='active',startNodeId='hello',nodes=nodes,**stamp)
data['dialogues']=[
 dialogue('nw_tikhon','npc_village_elder_v1','Тихон: память о товарище',[
  node('hello','Не стой на мокром камне: он скользкий. Я когда-то учил молодых держаться в строю… а вчера сам выронил меч в колодец.',[
   choice('ask','Почему тебе так дорог этот меч?','memory'),
   choice('accept','Я достану его.','waiting',[cond('quest_not_started','nw_well_memory')],[action('start_quest','nw_well_memory')]),
   choice('return','Вот твой меч.','thanks',[cond('quest_ready','nw_well_memory')],[action('complete_quest','nw_well_memory')]),
   choice('after','Как ты теперь?','thanks',[cond('quest_completed','nw_well_memory')])]),
  node('memory','Он принадлежал человеку, который прикрыл мой отход. Клинок тупой, память — нет. Не отдавай его на переплавку.',[choice('back','Понимаю.','hello')]),
  node('waiting','Спасибо. Не лезь вниз сам — подними его крюком на верёвке. Я подожду возле дома.',[choice('back','Скоро вернусь.','hello')]),
  node('thanks','Сохранил ты мне больше, чем кусок металла. Возьми монеты. У Рудена есть работа; он ворчит, зато учит честно.',[choice('back','Береги себя.','hello')])]),
 dialogue('nw_ruden','npc_village_blacksmith_v1','Руден: дело мастера',[
  node('hello','Сначала посмотри на материал, потом на цену. Плохой клинок ломается ровно тогда, когда нужен больше всего.',[
   choice('material','Почему зептирит?','metal'),
   choice('accept','Хочу сделать своё снаряжение.','task',[cond('quest_not_started','nw_first_forge'),cond('quest_completed','nw_well_memory')],[action('start_quest','nw_first_forge')]),
   choice('finish','Снаряжение выдержало арену.','respect',[cond('quest_ready','nw_first_forge')],[action('complete_quest','nw_first_forge')])]),
  node('metal','Тераморский зептирит тяжёлый и прочный. Для короткого клинка сгодится. В нагруднике он раскрывается лучше. Рукоять сделаем из Сердца Гнома, подкладку — из льна.',[choice('back','Покажи работу.','hello')]),
  node('task','Добудь руду у шахты. Уголь и остальное купишь у меня. Выплавь слитки, сделай меч и нагрудник, надень их и поговори с Борном. Закажешь мне — тоже работа, но платить придётся.',[choice('back','Возьмусь.','hello')]),
  node('respect','Теперь ты знаешь цену каждому слитку. Вот оплата за испытание. Если вещь подвела — скажи прямо: гордость металл не чинит.',[choice('back','Договорились.','hello')])]),
 dialogue('nw_born','npc_village_guard_v1','Борн: правила арены',[
  node('hello','Оружие доставай на площадке. Здесь испытывают умение, а не выясняют, кто громче кричит.',[choice('rules','Расскажи о противниках.','rules'),choice('character','Ты всегда такой строгий?','past')]),
  node('rules','Число соперников и сложность выбираешь сам. Следи за замахом и уходи с линии удара. Проиграешь — вернёшься в деревню с вещами. Победишь — получишь награду.',[choice('back','Я готов выбрать бой.','hello')]),
  node('past','Когда-то я пропустил пьяную драку мимо ушей. С тех пор проверяю ворота дважды. Лучше показаться скучным, чем снова собирать раненых.',[choice('back','Понимаю.','hello')])]),
]
def routine(activity,speech,x,z,seconds): return dict(activity=activity,speech=speech,offset=dict(x=x,z=z),seconds=seconds)
baseNpc = old['content']['npcs'][-4:]
data['npcs']=[]
specs=[
 ('blacksmith','Руден','Упрямый, внимательный мастер. Уважает честное признание ошибок и терпеть не может хвастовство.','nw_ruden',[routine('Проверяет заготовки','Трещина мала, беда от неё большая.',0,0,12),routine('Раздувает горн','Ровный жар. Не спешить.',1,0,10),routine('Отдыхает','Работа любит терпеливых.',0,1,5)]),
 ('elder','Тихон','Сдержанный бывший солдат. Заботится о молодых; прячет тоску за сухими советами.','nw_tikhon',[routine('Чинит верёвку','Узел сперва проверь, потом доверяй.',0,0,10),routine('Осматривает дорогу','К вечеру камень снова отсыреет.',2,0,8),routine('Отдыхает у дома','Не всякий долг платят монетой.',0,1,10)]),
 ('guard','Борн','Дисциплинированный, справедливый и тревожный после старой ошибки. Предупредит прежде, чем накажет.','nw_born',[routine('Проверяет вход','На площадке без толкотни.',0,0,6),routine('Патрулирует','Держите проход свободным.',1,1,5),routine('Проверяет ограду','Дважды проверить лучше, чем жалеть.',-1,0,6)]),
 ('enemy','Лис','Осторожный и корыстный боец. Ищет лёгкую добычу, но не готов умирать ради чужого кошелька.',None,[]),
]
for role,name,personality,dialogueId,steps in specs:
    prior=next(n for n in old['content']['npcs'] if n['id']==f'npc_village_{role}_v1')
    npc=copy.deepcopy(prior);npc.update(name=name,description=personality,personality=personality,adminNotes='Новый NPC для деревни Терамора. Характер, диалог и распорядок исполняются C#.',dialogueId=dialogueId,dialogues=[dict(dialogueId=dialogueId,priority=1)] if dialogueId else [],worldRoutine=steps,worldRecipeIds=[r['id'] for r in data['craftingRecipes']] if role=='blacksmith' else [],questBindings=[dict(questId='nw_well_memory' if role=='elder' else 'nw_first_forge',role='giver')] if role in ['elder','blacksmith'] else [],canGiveQuests=role in ['elder','blacksmith'],canTrade=role=='blacksmith',traderId='nw_ruden_shop' if role=='blacksmith' else None,canTalk=role!='enemy',behavior=dict(dailyRoutineText=' → '.join(s['activity'] for s in steps),aggressionRadius=5 if role=='enemy' else 0,fleeAtHpPercent=25 if role=='enemy' else 0),combat=dict(level=1,role='melee',hp=42,damageMin=7,damageMax=7,skillIds=[]),**stamp)
    data['npcs'].append(npc)
data['merchants']=[dict(id='nw_ruden_shop',name='Руден',city='Терамор',type='blacksmith',isEnabled=True,priceMultiplier=1,materialTradingEnabled=True,items=[dict(itemId=i['id'],stock=2,infiniteStock=False,priceMultiplier=1,isEnabled=True) for i in data['items'] if i['type']!='quest'],materialTrades=[dict(materialId=m['id'],buys=False,sells=True,isEnabled=True) for m in data['materials'] if m['id'] not in ['nw_zeptrite_ore','nw_zeptrite']],**stamp)]
# Content redesigned by the user. Preserve all code/assets and the blacksmith framework/configuration.
for key in ['skills','questItems','questInteractions','questMarkers','itemSets','runeComplexes','equipmentVisualBindings','skillAnimationBindings','runtimeAssemblyRules']:
    data[key]=[]
# Old world records are retained; remove exact references to retired content, preserving geometry/lore.
replaced=['materials','items','craftingRecipes','npcs','dialogues','quests','merchants','skills','questItems','questInteractions','questMarkers','itemSets','runeComplexes','equipmentVisualBindings','skillAnimationBindings','runtimeAssemblyRules']
retired={x['id'] for k in replaced for x in old['content'].get(k,[]) if isinstance(x,dict) and 'id' in x} - {x['id'] for k in replaced for x in data.get(k,[]) if isinstance(x,dict) and 'id' in x}
changes=[]
def clean(value,path):
    if isinstance(value,list): return [clean(v,path+f'[{i}]') for i,v in enumerate(value) if not (isinstance(v,str) and v in retired)]
    if isinstance(value,dict):
        result={}
        for k,v in value.items():
            if isinstance(v,str) and v in retired and k!='id': changes.append(path+'.'+k);continue
            result[k]=clean(v,path+'.'+k)
        return result
    return value
# World references remain historical in the archived export. Live runtime loads only this new graph.
for key in ['cities','locations','worldMap','trees','biomes','battleMaps','professionWorkshops','carpenterItemTemplates']:
    if key in data: data[key]=clean(data[key],key)
preserved=[k for k in old['content'] if k.startswith('blacksmith')]
assert all(data[k]==old['content'][k] for k in preserved)
codepaths=list((ROOT/'apps/frontend/src/features/blacksmith').glob('*'))+list((ROOT/'packages/rpg-domain/src').glob('*blacksmith*'))
hashes={str(p.relative_to(ROOT)):hashlib.sha256(p.read_bytes()).hexdigest() for p in codepaths if p.is_file()}
(OUT/'blacksmith-preserved.json').write_text(json.dumps(dict(collections=preserved,sha256=hashes),ensure_ascii=False,indent=2),encoding='utf-8')
(OUT/'reference-cleanup.json').write_text(json.dumps(changes,ensure_ascii=False,indent=2),encoding='utf-8')
envelope={**old,'content':data,'exportedAt':now}
(OUT/'new-content.json').write_text(json.dumps(envelope,ensure_ascii=False,indent=2),encoding='utf-8')
print('Prepared:', {k:len(data[k]) for k in replaced}, 'references cleaned:',len(changes))
if '--apply' in sys.argv or '--dry-run' in sys.argv:
    result=api('import',dict(mode='replace',dryRun='--apply' not in sys.argv,content=data))
    (OUT/'import-result.json').write_text(json.dumps({k:v for k,v in result.items() if k!='snapshot'},ensure_ascii=False,indent=2),encoding='utf-8')
    print('Import:',result.get('dryRun'), 'warnings:',len(result.get('warnings',[])))
