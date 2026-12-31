# The smithy of «Тихий берег»: the smith's house, his yard, himself, his goods and talk. Everything hangs on YARD, the middle of the work places.
# smithy.py <ops.json>; then tools/quest-marta/Program.cs puts the list into the map with "--quest smithy --own object-smithy-" (a second time: see "update" there).
import json,sys
ops=[]; YARD=(20474.0,10909.0); SMITH='smith_gordei'; ASIDE=6 # GameWorld.SmithAside
x,z=YARD
def item(**k): ops.append(dict(type='item.upsert',item=dict(kind='material',attacks=[],**k)))
item(id='m_ingot_iron',name='Слиток: железо',description='Выплавленный слиток, железо.',price=10,massGrams=500,pictureId='pic_ingot_iron')
item(id='m_coal',name='Каменный уголь',description='Чёрные блестящие куски. Топливо для горна.',price=5,massGrams=500,pictureId='pic_icon_coal')
ops.append(dict(type='character.upsert',character=dict(id=SMITH,name='Кузнец Гордей',role='neutral',socialRole='smith',maxHp=140,armor=1,moveSpeed=2.4,aggroRadius=0,
 attack=dict(damage=12,range=1.2,arcDegrees=80,windupMs=420,activeMs=120,recoveryMs=520),wornItemIds=[],rewardGold=0,rewardXp=0,lootItemIds=[],skillIds=[],motionSet='look:viking',respawnConditions=[],
 dialogueIds=['dlg_smith_gordei'],schedule=[],preferredJobs=[],dislikedJobs=[],shopItemIds=['m_ingot_iron','m_coal'],level=4,
 personality=dict(courage=70,greed=35,honesty=75,sociability=45,industriousness=90,curiosity=40,loyalty=60,suspicion=30,temper=40,kindness=50),
 capabilities=dict(canChangeJob=False,canRelocate=False,canFormRelationships=True,canSpreadRumors=True,canLie=False,canBreakSchedule=False,canAbandonRole=False,isScriptCritical=False),
 stats=dict(strength=9,constitution=8,dexterity=5,intelligence=5,willpower=6,perception=5,luck=5))))
TAUGHT='smith_gordei_taught'
def c(t): return dict(type=t,targetId=TAUGHT)
def a(i,text,to=None,act=None,see=None,do=None):
    r=dict(id=i,text=text,conditions=[],visibilityConditions=see or [],effects=do or [])
    if to:r['nextNodeId']=to
    if act:r['actionType']=act
    return r
def n(i,text,ch): return dict(id=i,speaker='npc',text=text,conditions=[],onEnterEffects=[],choices=ch)
shop=a('goods','Покажи железо и уголь.',act='open_shop'); bye=a('leave','Бывай.',act='close')
learn=a('learn','Научишь меня ковать?',to='taught',see=[c('flagFalse')],do=[dict(type='teach_craft',targetId='smith',amount=0),dict(type='set_flag',targetId=TAUGHT)])
how=a('how','Напомни, как ковать?',to='how',see=[c('flagTrue')])
ops.append(dict(type='dialogue.upsert',dialogue=dict(id='dlg_smith_gordei',name='Разговор: Кузнец Гордей',npcCharacterId=SMITH,startNodeId='start',conditions=[],nodes=[
 n('start','Говори громче, я от молота глуховат. Железо нужно или дело какое?',[shop,learn,how,bye]),
 n('taught','Научить не научу, а попробовать дам. Горн мой, железо твоё: два слитка и уголь на клинок. Испортишь, не плачь.',[a('ask','И как это делается?',to='how'),shop,bye]),
 n('how','Грей до жёлтого, а лучше до белого, но не дольше: сгорит. Бей, пока светится, по холодному не бей. Вытянул клинок, тогда в бочку, и вынимай вовремя. Потом точило. Всё, что скуёшь, твоё. Лишнее могу купить.',[shop,bye])])))
LIB='settlement_blacksmith_house'
def stroke(i,m,r,p): ops.append(dict(type='@stroke',id=i,material=m,radius=r,points=p))
def thing(i,lib,tx,tz,w=None,name=None): ops.append(dict(type='@lib',id=i,lib=lib,x=tx,z=tz,name=name,flip=False,door=None,layer=0,bottom=True,w=w,holds=[]))
stroke('smithy-clear','cover_erase',9,[[x-5,z-8],[x+6,z-8],[x+6,z],[x-5,z]])
stroke('smithy-yard','dirt',3,[[x-4,z+.2],[x+6,z+.2]])
stroke('smithy-path','road',1.4,[[x-5,z],[x-13,z-6.5],[x-22,z-7.5],[x-28,z-9.5]])
thing('object-smithy-house',LIB,x+.5,z-3.2,16,'Кузница')
for i,(l,tx,tz) in enumerate((('matter_v1_crate',x-5.2,z-2.2),('matter_v1_sack',x-4.2,z-2.0),('village_v1_lantern_post',x-6.4,z+1.6))): thing(f'object-smithy-{i+1}',l,tx,tz)
ops.append(dict(type='object.place',placement=dict(id='npc-smithy-smith',assetId='@marker',spaceId='world-main',x=x+ASIDE,z=z,width=1.5,height=1.5,rotation=0,kind='npc',name='Кузнец Гордей',layer=0,visible=True,locked=False,overrides=dict(links=dict(definitionId=SMITH)))))
json.dump(ops,open(sys.argv[1],'w',encoding='utf-8'),ensure_ascii=False); print(len(ops),'operations')
