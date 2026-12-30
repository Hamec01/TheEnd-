# Everything of the quest "И нету веры в павших" in one place: all places hang on the points below, so that it can be moved later.
# Careful: since then the map was changed by hand. The room is 26 x 16 at x -1005 with pillars and finds, Lorik (look village_man_8, b_ragged_cloak) sits by the tavern: running this again would undo it.
# quest_lorik.py <ops.json>; then tools/quest-marta/Program.cs puts the list into the map with "--quest quest_lorik_pavshie --own object-lorik-".
import json,sys
OUT=sys.argv[1]; ops=[]
Q='quest_lorik_pavshie'; AFTER='quest_lorik_house'
BEG=(20430.5,10893.6); HOUSE=(20597.0,12540.0)
ROOM=dict(id='room-lorik-house',name='Дом под песком',kind='ruin',x=-1000,z=100,width=16,depth=10); rx,rz=ROOM['x'],ROOM['z']; MAGE=(rx+8.4,rz+3.4)
def c(t,target=None,value=None,exp=None):
    r={'type':t}
    if target is not None:r['targetId']=target
    if value is not None:r['value']=value
    if exp is not None:r['expectedValue']=exp
    return r
T=lambda f:c('flagTrue',f); F=lambda f:c('flagFalse',f); OLD=lambda f,h:c('flagOlder',f,h); YOUNG=lambda f,h:c('flagNotOlder',f,h); ACT=c('questActive',Q); HAS=lambda i:c('hasItem',i,1)
def e(t,target='log',**k): return {'type':t,'targetId':target,**k}
SET=lambda f:e('set_flag',f)
LOR,LORD,SK,HERO='q_lorik','q_lorik_dead','q_lorik_skeleton','char_1'
ROBE,STAFF,BOOK,HEAL='b_exile_robe','w_milesana_staff','q_mage_notebook','skill_heal'
# ---------- Things, their materials, the skill ----------
def item(**k): k.setdefault('attacks',[]); ops.append(dict(type='item.upsert',item=k))
def made(*parts): return dict(parts=[dict(part=p,materialId=m,quantity=q) for p,m,q in parts])
item(id='m_tree_amber',name='Древесный янтарь',kind='material',description='Застывшая смола дерева Аурелии. Тёплая на ощупь даже ночью. Лекари Школы Жизни вставляют её в посохи.',price=45,massGrams=120,pictureId='pic_icon_amber')
item(id=ROBE,name='Мантия изгнанника',kind='armor',description='Мантия лекаря Школы Жизни. Герб Сада Аурелии с груди спорот, остались следы от нитки.',price=140,armor=4,slot='body',weight='light',visualModuleId='work_clothes_15',manaBonus=35,spellSaving=.2,rarity=3,
 composition=made(('полотно','m_cloth',6),('подклад','m_wool',2),('шнуровка','m_flax',2),('серебряная нить','m_wire',1),('пояс','m_straps',1)))
item(id=STAFF,name='Посох Милесаны',kind='weapon',description='Ореховый посох с янтарём в серебряной лилии. На древке вырезано: «Милесане, чтобы не болела».',price=260,slot='mainHand',twoHanded=True,weight='light',damageStat='willpower',visualModuleId='materials_staff',healPower=.4,manaBonus=15,rarity=3,
 attack=dict(damage=15,range=1.9,arcDegrees=110,windupMs=300,activeMs=130,recoveryMs=420),
 attacks=[dict(id='slash',name='Рубящий',type='slash',damage=15,windupMs=240,activeMs=140,recoveryMs=680,reach=2.0,traceRadius=.09,arcFrom=-70,arcTo=70,maxTargets=2),dict(id='thrust',name='Колющий',type='thrust',damage=13,windupMs=210,activeMs=100,recoveryMs=640,reach=2.1,reachFrom=.6,traceRadius=.08,maxTargets=1)],
 composition=made(('древко','m_billet_walnut',4),('навершие','m_tree_amber',1),('лилия вокруг янтаря','m_ingot_silver',1),('обмотка','m_straps',1)))
LETTER=['О Милесана, я найду способ оживить тебя. Сорок лет прошло... А я, кажется, вот-вот нашёл то, что искал.','Говорят, есть некий Хозяин, и он может воскрешать мёртвых. Нужно просто схватить тебя, посадить в клетку... Не надолго. Ради твоего же блага!','Отплыть в край огненных теней, и там нам подарят второй шанс, который у нас отняли.','Я нанял одного из лучших наёмников, его зовут Лорик. Отдал последние деньги за корабль...','Любимая, скоро мы будем вместе.']
item(id=BOOK,name='Записная книжка мага',kind='quest',description=' '.join(LETTER),price=0,canDrop=True,canSell=False,showInQuestInventory=True,linkedQuestId=Q,composition=made(('листы','m_flax',2),('обложка','m_leather',1)))
ops.append(dict(type='skill.upsert',skill=dict(id=HEAL,name='Исцеление',description='Навык Школы Жизни. Возвращает 30% здоровья и останавливает кровь. Можно читать на ходу.',shape='heal',damage=0,range=1,radius=1,speed=1,windupMs=600,delayMs=0,cooldownMs=10000,healShare=.3,manaCost=30,icon='skill_heal')))
# ---------- People ----------
def person(i,name,look,**k):
    ch=dict(id=i,name=name,role='neutral',maxHp=70,armor=0,moveSpeed=3,aggroRadius=0,attack=dict(damage=4,range=1.1,arcDegrees=80,windupMs=480,activeMs=120,recoveryMs=600),wornItemIds=[],rewardGold=0,rewardXp=0,lootItemIds=[],skillIds=[],motionSet='look:'+look,mortalityPolicy='permanent_death',
      personality=dict(courage=35,greed=45,honesty=35,sociability=40,industriousness=30,curiosity=30,loyalty=30,suspicion=50,temper=25,kindness=10),
      capabilities=dict(canChangeJob=False,canRelocate=False,canFormRelationships=True,canSpreadRumors=True,canLie=True,canBreakSchedule=False,canAbandonRole=False,isScriptCritical=False),level=3,stats=dict(strength=9,constitution=7,dexterity=8,intelligence=5,willpower=3,perception=7,luck=3)); ch.update(k); ops.append(dict(type='character.upsert',character=ch))
person(LOR,'Лорик','telfaren_nomad',maxHp=95,dialogueIds=['dlg_lorik']); person(LORD,'Лорик','telfaren_nomad')
person(SK,'Скелет','citizen',role='hostile',level=4,maxHp=150,armor=2,moveSpeed=2.4,aggroRadius=6,rewardXp=150,attack=dict(damage=13,range=1.3,arcDegrees=100,windupMs=560,activeMs=130,recoveryMs=700),rises=dict(times=2,riseSeconds=2.6,handDamage=9,diesBesideId='object-lorik-mage'))
# ---------- Talks ----------
def N(i,text,who='npc',to=None,ch=None,when=None,do=None,emo=None):
    n=dict(id=i,speaker=who,text=text,conditions=when or [],onEnterEffects=do or [],choices=ch or [])
    if to:n['nextNodeId']=to
    if emo:n['emotion']=emo
    return n
def A(i,text,to=None,do=None,see=None,need=None,why=None,close=False,start=False):
    a=dict(id=i,text=text,conditions=need or [],visibilityConditions=see or [],effects=do or [])
    if need: a['showWhenUnavailable']=True; a['lockedReason']=why
    if to:a['nextNodeId']=to
    if start:a['actionType']='start_quest';a['actionTargetId']=Q
    elif close:a['actionType']='close'
    return a
def dlg(i,name,npc,start,nodes): ops.append(dict(type='dialogue.upsert',dialogue=dict(id=i,name=name,npcCharacterId=npc,startNodeId=start,conditions=[],nodes=nodes)))
FREE=[c('questNotCompleted',Q),F('lorik_begun'),F('lorik_shamed')]
give=lambda i:A(i,'На, держи, вояка. (5 золотых)',to='thanks',do=[e('take_gold',amount=5),SET('lorik_paid')],need=[c('goldAtLeast',None,5)],why='нет пяти золотых')
agree=lambda i,t:A(i,t,to='show',start=True)
ROADS=[A('l_shame','Да нахрен тебя с твоим магом и скелетом! Нет в тебе чести.',to='shame',do=[SET('lorik_shamed')]),agree('l_go','Скелет, говоришь? Интересно. Показывай, где это было.'),A('l_attack','А ты, значит, живой остался? Это я поправлю.',to='attacked'),A('l_later','Я подумаю. Ещё вернусь.',to='later',do=[SET('lorik_waits')])]
ENDED=[T('lorik_gifted'),T('lorik_gold'),T('lorik_nothing')]
dlg('dlg_lorik','Лорик',LOR,'offer',[
 N('offer','Эй, добрый человек... Не проходи мимо. Монеты не найдётся? Старому солдату на хлеб.',when=FREE+[F('lorik_paid')],ch=[give('l_give'),A('l_no','Нет у меня для тебя ничего.',to='no')],emo='sad'),
 N('no','И на том спасибо. Другие хоть сапогом не забывают.',ch=[A('l_no_end','Уйти.',close=True)],emo='disgust'),
 N('thanks','Пять золотых... Благодарю. А знаешь, у меня ведь тоже было оружие. И я мог нехило сражаться. Не веришь?',ch=[A('l_beggar','Мне не интересны рассказы нищего!',to='beggar'),A('l_listen','Продолжай, я слушаю.',to='story')],emo='happy'),
 N('beggar','Ну да. Никому не интересны.',ch=[A('l_beggar_end','Уйти.',close=True)],emo='sad'),
 N('more','Опять ты. Монету я помню. Дослушать пришёл?',when=FREE+[T('lorik_paid'),F('lorik_waits')],ch=[A('l_listen2','Рассказывай.',to='story'),A('l_more_end','Нет.',close=True)]),
 N('story','Лет пятнадцать назад, в пустыне. Один маг попросил с ним... хотя не важно. Важно, что там скелет. Да-да, нечисть, мать его!',to='story2',emo='angry'),
 N('story2','Мага он порешил, а я сбежал. Потом меня из гильдии вышвырнули, понимаешь? Вот так вся моя жизнь под откос и пошла.',to='story3',emo='sad'),
 N('story3','Маг подох, а мантия и посох его там так и лежат. Хочешь, место покажу? Вдруг угондошишь скелета. Может, и мне что-то принесёшь?',ch=ROADS,emo='neutral'),
 N('shame','Чести... Я её там и оставил. Рядом с магом. Может, схожу да заберу.',ch=[A('l_shame_end','Уйти.',close=True)],emo='pain'),
 N('attacked','А... вот ты из каких. Ну давай. Хоть кто-то дело до конца доведёт.',ch=[A('l_attack_end','(Напасть.)',close=True,do=[SET('lorik_attacked'),e('hunt_hero',LOR),e('call_guards',LOR,amount=60)])],emo='angry'),
 N('later','Хорошо. Я буду на этом же месте.',ch=[A('l_later_end','Уйти.',close=True)]),
 N('thought','Ну что? Подумал?',when=FREE+[T('lorik_waits')],ch=[agree('l_yes','Да. Показывай, где это было.'),A('l_nope','Нет.',to='nope')]),
 N('nope','Дело хозяйское. Скелет никуда не денется. И я тоже.',ch=[A('l_nope_end','Уйти.',close=True)]),
 N('show','Вот где-то тут, далеко на юге, в песках. Развалины, а за ними дом, его песком занесло, но вход видать. Ты только поосторожней: скелет реально могучий какой-то. Магия как-никак, не фокусы там какие-то.',ch=[A('l_show_end','Разберусь.',close=True)],emo='surprised'),
 N('wait','Ещё живой? И он, выходит, тоже. Развалины далеко на юге, в песках Тел\'фарена. Место я тебе отметил.',when=[ACT,F('lorik_book')],ch=[A('l_wait_end','Иду.',close=True)]),
 # He knows more than he has told.
 N('back','Вернулся... Живой. И как там? Угондошил?',when=[ACT,T('lorik_book')],ch=[A('l_truth','Ты ведь и не должен был убивать скелета. Так же?',to='truth'),A('l_take','На, держи мантию и посох.',to='took',do=[e('remove_item',ROBE,amount=1),e('remove_item',STAFF,amount=1)],need=[HAS(ROBE),HAS(STAFF)],why='мантии и посоха при тебе нет')],emo='surprised'),
 N('took','Погоди... и всё? Ни о чём не спросишь?',to='took2',emo='surprised'),
 N('took2','Тогда я сам скажу. Пятнадцать лет вру, что он был воин и нежить. А это она была. Его она. Ступай, пока я не передумал и не взвыл.',ch=[A('l_took_end','Уйти.',do=[SET('lorik_unasked'),SET('lorik_gifted')],close=True)],emo='pain'),
 N('truth','Нет... Откуда тебе это известно?',to='truth2',emo='surprised'),
 N('truth2','Из его записной книжки. Там и твоё имя есть.',who='player',to='truth3'),
 N('truth3','Моя задача была схватить этого скелета, и всё. Живьём, если так можно сказать. В клетку и на корабль. Но не вышло...',to='truth4',emo='sad'),
 N('truth4','Он к ней без оружия пошёл. Руки протянул. А я увидел кости и ударил. Вот тогда она и рассыпалась в первый раз. А как собралась, никого уже не узнавала.',ch=[
  A('l_things','(Отдать ему посох и мантию.)',to='things',do=[e('remove_item',ROBE,amount=1),e('remove_item',STAFF,amount=1)],need=[HAS(ROBE),HAS(STAFF)],why='мантии и посоха при тебе нет'),
  A('l_gold','(Дать Лорику 100 золотых.)',to='gold',do=[e('take_gold',amount=100)],need=[c('goldAtLeast',None,100)],why='нет ста золотых'),
  A('l_nothing','Я не думаю, что ты чего-то заслужил... Лорик.',to='nothing')],emo='pain'),
 N('things','Её посох... Нет, пропивать я его не стану. Отнесу в Сад Аурелии, лекарям. Должен же я хоть что-то довезти до места.',ch=[A('l_things_end','Донеси.',do=[SET('lorik_gifted')],close=True)],emo='sad'),
 N('gold','Сто золотых. Столько же он мне тогда вперёд дал... Куплю лопату. Похороню их по-людски, рядом. А на остальное и напиться не грех.',ch=[A('l_gold_end','Похорони.',do=[SET('lorik_gold')],close=True)],emo='sad'),
 N('nothing','И не спорю. Я себе это пятнадцать лет говорю, только молча. Спасибо, что вслух.',ch=[A('l_nothing_end','Уйти.',do=[SET('lorik_nothing')],close=True)],emo='neutral'),
 N('stays','Иди. Мне тут ещё сидеть.',when=[T('lorik_nothing')],ch=[A('l_stays_end','Уйти.',close=True)],emo='sad'),
 N('closed','А, это ты... Не нашёл, значит? Ну и ладно. Может, и к лучшему.',when=[T('lorik_closed')],ch=[A('l_closed_end','(Промолчать и уйти.)',close=True)]),
 N('shamed','Чего тебе ещё? Про честь я понял.',when=[T('lorik_shamed')],ch=[A('l_shamed_end','Уйти.',close=True)],emo='angry'),
 N('goes','Собираюсь понемногу. Дорога длинная.',when=[T('lorik_begun')],ch=[A('l_goes_end','Уйти.',close=True)]),
])
dlg('dlg_lorik_choice','Любовь зла',LOR,'think',[N('think','Понятно... Любовь зла.',who='player',when=[],ch=[A('l_ask','Лорик знал. Вернуться и спросить его.',do=[SET('lorik_ask')],close=True),A('l_close','Пусть всё остаётся как есть. (Закончить квест.)',do=[SET('lorik_closed')],close=True)],emo='sad')])
# ---------- Scenes ----------
def L(who,text,**k):
    r=dict(text=text,**k)
    if who:r['speakerCharacterId']=who
    return r
def scene(i,name,lines,end): ops.append(dict(type='scene.upsert',scene=dict(id=i,name=name,lines=lines,endEffects=end,staged=True)))
scene('scene_lorik_dead','Скелет повержен',[L(None,'Скелет дополз до мага, лёг рядом и больше не шевелится. Костяная рука лежит у того на груди.',pause=3.5),L(HERO,'Жесть какая...',emotion='surprised')],[SET('lorik_skeleton_dead')])
read=[L(None,'Записная книжка мага. Чернила выцвели, разобрать можно только последние страницы.',pause=3)]+[L(None,'«'+t+'»') for t in LETTER]+[L(None,'Дальше листы слиплись. На последнем нарисована лилия, а под ней слова исцеления, каким учат в Школе Жизни.',pause=4)]
scene('scene_lorik_book','Записная книжка',read,[e('teach_skill',HEAL),SET('lorik_book')])
scene('scene_lorik_found','Лорик у мага',[L(None,'Рядом с магом лежит Лорик. Пришёл сюда один и оружия не взял.',pause=3.5),L(HERO,'Дошёл всё-таки...',emotion='sad')],[SET('lorik_found')])
# ---------- The quest ----------
def tr(i,pr,when,step=None,out=None,do=None,obj=False):
    t=dict(id=i,priority=pr,requireObjectives=obj,conditions=when,effects=do or [])
    if step:t['targetStepId']=step
    if out:t['outcomeId']=out
    return t
def wait(i,text='Ждать'): return [dict(id='wait_'+i,type='choice',targetId='lorik_never_'+i,count=1,text=text,navigationHint='hidden')]
def ob(i,t,target,text,**k): return dict(id=i,type=t,targetId=target,count=1,text=text,**k)
def step(i,title,text,trs,objs,enter=None): return dict(id=i,title=title,journalText=text,objectives=objs,transitions=trs,onEnterEffects=enter or [],onCompleteEffects=[])
DEADL=c('npcDead',LOR); ends=[tr('closed',70,[T('lorik_closed')],out='closed'),tr('unasked',66,[T('lorik_unasked')],out='unasked'),tr('gifted',65,[T('lorik_gifted')],out='gifted'),tr('gold',64,[T('lorik_gold')],out='gold'),tr('nothing',63,[T('lorik_nothing')],out='nothing'),tr('no_one',50,[DEADL],out='no_one')]
steps=[
 step('go','Развалины в песках','Лорик показал место: развалины далеко на юге, в песках Тел\'фарена, за ними дом, занесённый песком. Внутри скелет.',[tr('knows',60,[T('lorik_book')],'ask'),tr('inside',50,[c('heroInRoom',ROOM['id'])],'fight')],[ob('find','reachMarker','lorik_house_door','Найти дом под песком',targetX=HOUSE[0]-1,targetZ=HOUSE[1]+5,searchRadius=30,navigationHint='approximate_area')],[SET('lorik_begun')]),
 step('fight','Скелет','Скелет сидит над телом мага и никого к нему не подпускает.',[tr('knows',60,[T('lorik_book')],'think'),tr('fell',50,[T('lorik_skeleton_dead')],'search')],[ob('kill','defeat',SK,'Победить скелета')]),
 step('search','Осмотреть дом','Скелет лёг рядом с магом. Осмотреть останки мага и забрать его вещи.',[tr('read',50,[T('lorik_book')],'think')],wait('search','Осмотреть останки мага')),
 step('think','Любовь зла','Скелета звали Милесана, и маг хотел её вернуть. Лорик знал об этом с самого начала.',[tr('ask',80,[T('lorik_ask')],'ask'),*ends],wait('think','Решить, что делать дальше')),
 step('ask','Спросить Лорика','Вернуться к Лорику и спросить, что было на самом деле.',ends,[ob('tell','talk',LOR,'Поговорить с Лориком')])]
def outc(i,title,text,status,gold=0,xp=0): return dict(id=i,title=title,completeText=text,status=status,rewardGold=gold,rewardXp=xp)
OUTS=[outc('closed','Любовь зла','Ты забрал вещи мага и никому ничего не сказал. Лорик так и сидит у таверны.','completed',0,180),
 outc('unasked','Без вопросов','Ты отдал Лорику вещи и ни о чём не спросил. Он рассказал сам.','completed',0,260),
 outc('gifted','Довезти хоть что-то','Лорик понёс посох и мантию в Сад Аурелии. Первое дело за пятнадцать лет, которое он взялся довести до конца.','completed',0,320),
 outc('gold','Лопата и вино','Лорик взял сто золотых и пошёл хоронить мага и Милесану. Рядом.','completed',0,300),
 outc('nothing','Вслух','Ты сказал Лорику то, что он сам себе говорил пятнадцать лет. Он остался у таверны.','completed',0,260),
 outc('no_one','Спросить больше некого','Лорик мёртв. Почему всё вышло так, знает только записная книжка.','completed',0,180)]
ops.append(dict(type='quest.upsert',quest=dict(id=Q,name='И нету веры в павших',giverCharacterId=LOR,summary="Старый солдат, что просит милостыню у таверны «Тихий берег», рассказал о скелете и вещах мёртвого мага.",offerText='Угондошь скелета.',hailText='Эй, добрый человек! Не проходи мимо!',progressText='Развалины далеко на юге, в песках Тел\'фарена.',completeText='Любовь зла.',rewardGold=0,rewardXp=0,rewardItemIds=[],category='side',startMode='offer_and_accept',steps=steps,outcomes=OUTS,conditions=[],navigationHint='exact_marker')))
# What happens in the house happens whoever sent the hero there; it is not seen in the journal.
def quiet(i,trs): return dict(id=i,title='Тишина',journalText='',objectives=wait(i),onCompleteEffects=[],onEnterEffects=[],transitions=trs)
found=tr('found',70,[OLD('lorik_shamed',6),F('lorik_found'),T('lorik_skeleton_dead'),c('heroInRoom',ROOM['id']),c('heroNotTalking')],'met',do=[e('play_scene','scene_lorik_found')])
ops.append(dict(type='quest.upsert',quest=dict(id=AFTER,name='Дом под песком',giverCharacterId=LOR,summary='Что случается в доме. В журнале не видно.',offerText='',progressText='',completeText='',rewardGold=0,rewardXp=0,category='hidden',startMode='hidden_start',steps=[
 quiet('watch',[tr('dies',60,[c('npcDead',SK),F('lorik_skeleton_dead')],'saw',do=[e('play_scene','scene_lorik_dead')]),tr('reads',50,[HAS(BOOK),F('lorik_book'),c('heroNotTalking')],'reading',do=[e('play_scene','scene_lorik_book')]),found]),
 quiet('saw',[tr('seen',50,[T('lorik_skeleton_dead')],'watch')]),
 quiet('met',[tr('known',50,[T('lorik_found')],'watch')]),
 quiet('reading',[tr('chooses',60,[T('lorik_book'),ACT,c('heroNotTalking')],'watch',do=[e('start_dialogue','dlg_lorik_choice',secondaryId=LOR)]),tr('read',50,[T('lorik_book'),c('questNotCompleted',Q),c('heroNotTalking'),F('lorik_begun')],'watch')])],
 outcomes=[outc('end','Конец','','completed')],navigationHint='hidden')))
# ---------- Where they are ----------
MARK='@marker'
def npc(i,who,name,x,z,places=None):
    o=dict(links=dict(definitionId=who))
    if places:o['presence']=dict(places=[dict(x=round(a[0],2),z=round(a[1],2),conditions=a[2],**(a[3] if len(a)>3 else {})) for a in places])
    ops.append(dict(type='object.place',placement=dict(id=i,assetId=MARK,spaceId='world-main',x=x,z=z,width=1.5,height=1.5,rotation=0,kind='npc',name=name,layer=0,visible=True,locked=False,overrides=o)))
SIT=dict(facing='left')
npc('npc-lorik',LOR,'Лорик',*BEG,[(*BEG,[F('lorik_shamed'),F('lorik_gifted'),F('lorik_gold')],SIT),(*BEG,[T('lorik_shamed'),YOUNG('lorik_shamed',1)],SIT),(*BEG,[T('lorik_gifted'),YOUNG('lorik_gifted',1)],SIT),(*BEG,[T('lorik_gold'),YOUNG('lorik_gold',1)],SIT)])
npc('npc-lorik-dead',LORD,'Лорик',MAGE[0]+2.0,MAGE[1]+.9,[(MAGE[0]+2.0,MAGE[1]+.9,[OLD('lorik_shamed',6)],dict(pose='lying',facing='left'))])
npc('npc-lorik-skeleton',SK,'Скелет',MAGE[0]-1.45,MAGE[1]+.35)
def thing(i,lib,x,z,name=None,flip=False,door=None,layer=0,bottom=False,w=None,holds=None): ops.append(dict(type='@lib',id=i,lib=lib,x=x,z=z,name=name,flip=flip,door=door,layer=layer,bottom=bottom,w=w,holds=[dict(itemId=a,quantity=b) for a,b in holds or []]))
P='quest_lorik_'; I='interiors_v1_'; M='matter_v1_'; DS='telfaren_desert_v1_'
ops.append(dict(type='room.upsert',room=ROOM)); n=0
def inside(lib,x,z,**k):
    global n; n+=1; thing(f'object-lorik-in-{n}',lib,rx+x,rz+z,bottom=True,**k)
thing('object-lorik-mage',P+'mage_body',*MAGE,name='Останки мага',bottom=True,holds=[(STAFF,1),(ROBE,1),(BOOK,1)])
inside(P+'cage_old',13.6,3.0,name='Погнутая клетка'); inside(I+'shelf',2.2,.25); inside(I+'shelf',3.8,.25); inside(I+'bed',1.2,3.4); inside(I+'table',5.6,1.9); inside(I+'chair',4.2,1.6)
inside(I+'plate_earthenware',5.2,1.12,layer=1); inside(I+'mug_clay',5.95,1.08,layer=2); inside(I+'mug_clay',6.2,1.16,layer=3) # two cups
inside(M+'pot',11.4,.8,holds=[('m_cave_salt',2)]); inside(M+'crate',10.2,.9,holds=[('m_cloth',2),('m_flax',1)]); inside(M+'basket',15.0,7.4)
for x,z,f in((2.2,8.9,False),(14.2,9.2,True),(12.4,1.5,False)): inside(P+'sand_drift_in',x,z,layer=-1,flip=f)
hx,hz=HOUSE
thing('object-lorik-house',P+'buried_house',hx,hz,name='Дом, занесённый песком',door=ROOM['id'])
for i,(l,x,z,f) in enumerate(((P+'ruin_wall_long',-10,4.5,False),(P+'ruin_wall_corner',9.5,6,True),(P+'ruin_wall_long',8.5,-8,True),(P+'ruin_wall_corner',-11.5,-6,False),(P+'ruin_column',-6.5,11,False),(P+'ruin_column',5.8,12.5,True),(P+'ruin_column',13.5,.5,False),(DS+'sand_broken_pots',-4.6,8,False),(DS+'sand_beast_bones',3.4,17,False),(DS+'desert_scrub',14,9.5,False),(DS+'sand_pebbles',-13,9,False))): thing(f'object-lorik-ruin-{i+1}',l,hx+x,hz+z,flip=f)
ops.append(dict(type='zone.upsert',zone=dict(id='telf_buried_house',name='Дом под песком',type='location',shape='circle',x=hx,z=hz+3,radius=22,requiresDiscovery=True,description='Развалины к югу от дороги и дом, который занесло песком.')))
json.dump(ops,open(OUT,'w',encoding='utf-8'),ensure_ascii=False); print(len(ops),'operations')
