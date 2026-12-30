# Everything of the quest "Баба на выдачу" in one place, so that it can be moved to another corner of the world later: all places hang on the few points below.
import json,sys
OUT=sys.argv[1]; ops=[]
Q='quest_marta_na_vydachu'
YARD=(20573.5,10847.6); HOUSE=(20573.0,10838.2); C=(20424.0,10904.0); INN=(20424.0,10882.0)
TAV=dict(id='room-marta-tavern',name='Таверна «Тихий берег»',kind='house',x=-600,z=100,width=22,depth=12.5)
DAD=dict(id='room-marta-father',name='Дом отца Марты',kind='house',x=-800,z=100,width=10,depth=7)
def c(t,target=None,value=None,exp=None):
    r={'type':t}
    if target is not None:r['targetId']=target
    if value is not None:r['value']=value
    if exp is not None:r['expectedValue']=exp
    return r
T=lambda f:c('flagTrue',f); F=lambda f:c('flagFalse',f); OLD=lambda f,h:c('flagOlder',f,h); YOUNG=lambda f,h:c('flagNotOlder',f,h); ACT=c('questActive',Q); HOURS=lambda a,b:c('worldHourBetween',None,a,str(b))
def e(t,target='log',**k): return {'type':t,'targetId':target,**k}
SET=lambda f:e('set_flag',f)
HANGS,GUARDS_COME=10,82 # hours after the hero's news: he is found hanging from the first, the guards come by themselves at the second
# ---------- People ----------
FA,MA,INNK,LIZ,SUI,M1,M2,M3,M4,COB,SOL,TM,TW,GRD='q_marta_father q_marta q_innkeeper q_lizbet q_suitor q_tavern_1 q_tavern_2 q_tavern_3 q_tavern_4 q_cobbler q_soldier q_tenant_man q_tenant_woman q_burial_guard'.split()
HERO='char_1'
def person(i,name,look,hp=70,speed=2.8,weapon=None,level=1,dlg=None,brave=40,dmg=3,temper=0,kind=0):
    ch=dict(id=i,name=name,role='neutral',maxHp=hp,armor=0,moveSpeed=speed,aggroRadius=0,attack=dict(damage=dmg,range=1.1,arcDegrees=80,windupMs=520,activeMs=120,recoveryMs=620),wornItemIds=[],rewardGold=0,rewardXp=0,lootItemIds=[],skillIds=[],motionSet='look:'+look,mortalityPolicy='permanent_death',
      personality=dict(courage=brave,greed=30,honesty=75,sociability=20,industriousness=50,curiosity=30,loyalty=60,suspicion=30,temper=temper,kindness=kind),
      capabilities=dict(canChangeJob=False,canRelocate=False,canFormRelationships=True,canSpreadRumors=True,canLie=False,canBreakSchedule=False,canAbandonRole=False,isScriptCritical=False),level=level,stats=dict(strength=6,constitution=6,dexterity=5,intelligence=5,willpower=5,perception=6,luck=5))
    if weapon: ch['weaponItemId']=weapon
    if dlg: ch['dialogueIds']=[dlg]
    ops.append(dict(type='character.upsert',character=ch))
person(FA,'Отец Марты','village_man_8',hp=85,speed=3.0,weapon='w_axe',dlg='dlg_marta_father',brave=70,level=2,temper=55)
person(MA,'Марта','village_woman_7',hp=60,speed=3.0,dlg='dlg_marta',brave=60)
person(INNK,'Хозяин таверны','village_man_2',hp=90,dlg='dlg_marta_innkeeper',brave=60)
person(LIZ,'Лизбет','village_woman_1',hp=60,dlg='dlg_marta_lizbet')
person(SUI,'Пастух','village_man_3',dlg='dlg_marta_men'); person(M1,'Мужик в зелёном жилете','village_man_0',dlg='dlg_marta_men'); person(M2,'Мужик в синем камзоле','village_man_1',dlg='dlg_marta_men')
person(M3,'Толстый мужик','village_man_9',dlg='dlg_marta_men'); person(M4,'Старый рыбак','village_man_5',dlg='dlg_marta_men')
person(COB,'Сапожник','village_man_7',dlg='dlg_marta_cobbler'); person(SOL,'Солдат Арталона','artalon_warrior',hp=180,speed=3.2,weapon='w_artalon_spear',level=6,dlg='dlg_marta_soldier',brave=90,dmg=12)
person(TM,'Новый хозяин','village_man_6',dlg='dlg_marta_tenant_man',temper=20); person(TW,'Новая хозяйка','village_woman_2',dlg='dlg_marta_tenant_woman',brave=10,kind=50); person(GRD,'Стражник у дома','paladin',hp=160,weapon='w_sword',level=4,dlg='dlg_marta_burial',brave=80,dmg=10)
M5,M6,M7,M8,FAH='q_tavern_5','q_tavern_6','q_tavern_7','q_tavern_8','q_marta_father_hanged'
person(M5,'Лодочник','village_man_4',dlg='dlg_marta_guests'); person(M6,'Рыбачка','village_woman_0',dlg='dlg_marta_guests'); person(M7,'Жена рыбака','village_woman_3',dlg='dlg_marta_guests'); person(M8,'Погонщик','village_man_6',dlg='dlg_marta_guests')
person(FAH,'Отец Марты','village_man_8')
# ---------- Dialogues ----------
def N(i,text,who='npc',to=None,ch=None,when=None,do=None,char=None):
    n=dict(id=i,speaker=who,text=text,conditions=when or [],onEnterEffects=do or [],choices=ch or [])
    if to:n['nextNodeId']=to
    if char:n['speakerCharacterId']=char
    return n
def A(i,text,to=None,do=None,see=None,close=False,start=False):
    a=dict(id=i,text=text,conditions=[],visibilityConditions=see or [],effects=do or [])
    if to:a['nextNodeId']=to
    if start:a['actionType']='start_quest';a['actionTargetId']=Q
    elif close:a['actionType']='close'
    return a
def dlg(i,name,npc,start,nodes,when=None): ops.append(dict(type='dialogue.upsert',dialogue=dict(id=i,name=name,npcCharacterId=npc,startNodeId=start,conditions=when or [],nodes=nodes)))
agree=A('marta_agree','Ладно, доведу я твою дочь.',to='sent',start=True); refuse=A('marta_refuse','Нет, сватовство не по моей части.',to='refused',do=[SET('marta_refused')])
FREE=[c('questNotCompleted',Q),F('marta_begun')]
dlg('dlg_marta_father','Отец Марты',FA,'offer',[
 N('offer','Стой, добрый человек. Меч при тебе, ноги целые, глаза в разные стороны не глядят. Значит, годишься. Дочь у меня есть, Марта. Замуж её выдать хочу.',to='o2',when=FREE+[F('marta_refused')]),
 N('o2','За меня, что ли?',who='player',to='o3'),
 N('o3','Тьфу на тебя! Нет. За лесом, на берегу, деревня. Там в таверне нынче конкурс невест на выдачу. Доведи её, чтоб волки да лихие люди не тронули, и побудь рядом, пока не сговорятся. Вернёшься с доброй вестью, дам пятьсот золотых. Три года копил.',ch=[agree,A('marta_ask','А что с ней не так, раз сам не ведёшь?',to='frank'),refuse]),
 N('frank','Да всё с ней так! Работящая, не хворая, зубы все свои. Ну, не красавица. Худая, что жердь, и подержаться не за что. Зато язык есть, на троих хватит, ещё и соседям останется.',to='frank2'),
 N('frank2','Я б и сам отвёл... да мне там в глаза смеяться станут. В прошлый год уже смеялись. Я тогда всю дорогу назад молчал, и она молчала. Второй раз я так не дойду.',ch=[agree,refuse]),
 N('refused','Ну и ступай. Другого найду, посговорчивее.',ch=[A('go','Уйти.',close=True)]),
 N('again','А, вернулся. Ну что, совесть заела или кошель похудел? Марта всё ещё не выдана.',when=FREE+[T('marta_refused')],ch=[agree,A('marta_ask2','А что с ней не так, раз сам не ведёшь?',to='frank'),refuse]),
 N('sent','Вот и договорились. Марта! Выходи, пришли за тобой!',ch=[A('ok','Жду.',close=True)]),
 N('wait','Чего стоишь? По дороге на закат, краем леса, а там на берегу и деревня. Береги её.',when=[ACT,F('marta_wed_cobbler'),F('marta_wed_soldier'),F('marta_nobody'),F('marta_dead'),F('marta_gone')],ch=[A('ok2','Иду.',close=True)]),
 # 43 -> 46
 N('cob','Один вернулся. Значит, взяли? Кто? Говори, не тяни!',when=[ACT,T('marta_wed_cobbler')],to='cob2'),
 N('cob2','Сапожник. За корову, свинью и пятьсот золотых.',who='player',to='cob3'),
 N('cob3','Сапожник? Корова и пятьсот? Я-то думал... Эх. Ладно, выдача есть выдача. Но и тебе тогда половина. Держи двести пятьдесят, и не спорь.',to='cob4'),
 N('cob4','Она хоть улыбалась?',ch=[A('cob_yes','(Промолчать.)',to='cob5'),A('cob_no','Сказала, чтоб я тебя обрадовал.',to='cob6')]),
 N('cob5','Вот и я думаю, что нет.',ch=[A('cob_end','Уйти.',do=[SET('marta_told_cobbler')],close=True)]),
 N('cob6','Обрадовал. Да... Ступай.',ch=[A('cob_end2','Уйти.',do=[SET('marta_told_cobbler')],close=True)]),
 # 44 -> 47
 N('sol','Ну?! Где она? Взяли?',when=[ACT,T('marta_wed_soldier')],to='sol1'),
 N('sol1','Марта уехала с солдатом Арталона. Сама пошла, с радостью.',who='player',to='sol2'),
 N('sol2','С солдатом?! А коровы? А деньги?',to='sol3'), N('sol3','Обещал отдать. Потихоньку.',who='player',to='sol4'),
 N('sol4','Потихоньку! Я тебя зачем нанимал? Дочь увели, а в хлеву как было пусто, так и осталось! С кем мне теперь лаяться по вечерам, с печкой? Вон отсюда! Ни монеты не получишь!',ch=[A('sol_end','Уйти.',do=[SET('marta_father_alone')],close=True)]),
 N('sol_after','Я сказал: вон.',when=[T('marta_father_alone')],ch=[A('sol_end2','Уйти.',close=True)]),
 # 45 -> 48
 N('none','Обратно привёл? Опять?! Вся округа теперь ржать будет!',when=[ACT,T('marta_brought_home'),F('marta_left_home')],to='none1'),
 N('none1','Отец, я...',char=MA,to='none2'),
 N('none2','В дом! А ты чего встал? За что тебе платить? Нет выдачи, нет и денег!',do=[SET('marta_scolded')],ch=[A('marta_leave','Разбирайтесь сами.',do=[SET('marta_left_home')],close=True)]),
 N('none_walk','Где Марта? Почему ты один?!',when=[ACT,T('marta_nobody'),F('marta_brought_home')],ch=[A('nw','Идёт следом.',close=True)]),
 N('left','Не о чем нам говорить. Иди, куда шёл.',when=[T('marta_left_home')],ch=[A('left_end','Уйти.',close=True)]),
 N('cob_after','Весточку бы от неё... Сапожник-то грамотный, поди. Или нет?',when=[T('marta_told_cobbler')],ch=[A('ca','Уйти.',close=True)]),
])
walkon=[T('marta_on_road'),F('marta_contest'),F('marta_silent')]
dlg('dlg_marta','Марта',MA,'meet',[
 N('meet','Так это тебя отец нанял? Телка на рынок и то с меньшими хлопотами ведут.',when=[ACT,F('marta_on_road')],to='m2'),
 N('m2','Не хочешь идти, скажи сразу.',who='player',to='m3'),
 N('m3','Хочу не хочу... Дома мне жизни тоже нет. Пошли. Только не беги, у меня башмаки одни.',ch=[A('marta_go','Пошли.',do=[SET('marta_on_road')],close=True)]),
 # 13, 16, 20-22, 26, 27
 N('stop','Марта, погоди.',who='player',when=walkon,to='stop2'),
 N('stop2','Чего? Я на самом важном месте остановилась.',ch=[A('tale_on','Ничего. Рассказывай дальше.',close=True),A('tale_quiet','Давай просто пойдём в тишине.',to='quiet',do=[SET('marta_silent'),e('stop_scene','scene_marta_legend')]),A('tale_shut','Марта, заткнись уже.',to='hurt',do=[SET('marta_silent'),SET('marta_hurt'),e('stop_scene','scene_marta_legend'),e('follow_hero',MA,value='aside',secondaryId='marta_gone')])]),
 N('quiet','Можно и в тишине. Птиц послушаем. Конец у той легенды всё равно невесёлый.',ch=[A('q1','Идём.',close=True)]),
 N('hurt','Ясно. Ещё и женихов не видала, а уже как замужем.',ch=[A('h1','(Идти дальше.)',close=True)]),
 N('mute','Марта идёт молча и глядит под ноги.',who='narrator',when=[T('marta_on_road'),F('marta_contest'),T('marta_silent')],ch=[A('mu','(Идти дальше.)',close=True)]),
 N('contest','Не сейчас. Дай людям в глаза посмотреть.',when=[ACT,T('marta_contest'),F('marta_wed_cobbler'),F('marta_wed_soldier'),F('marta_nobody')],ch=[A('co','(Отойти.)',close=True)]),
 N('home','Марта качает головой и показывает на дорогу. Говорить она не хочет.',who='narrator',when=[T('marta_nobody'),F('marta_brought_home')],ch=[A('ho','(Идти дальше.)',close=True)]),
 N('home2','Уйди. Ты своё уже сказал. То есть не сказал.',when=[T('marta_brought_home'),F('marta_hates')],ch=[A('ho2','(Отойти.)',close=True)]),
 N('cob_first','Ступай, ступай. Отец ждёт. И ноги береги, обувь у меня теперь со скидкой.',when=[ACT,T('marta_wed_cobbler')],ch=[A('cf','Прощай, Марта.',close=True)]),
 N('sol_first','Мы до утра тут побудем, а там в путь. Не поминай лихом.',when=[ACT,T('marta_wed_soldier')],ch=[A('sf','Счастливо, Марта.',close=True)]),
 N('cob_life','Живу. Шью. Он не злой, просто разговаривает только с подмётками.',when=[T('marta_told_cobbler')],to='cob_life2'),
 N('cob_life2','А помнишь, я тебе про Фераласа рассказывала? Мужу начала, а он уснул. На самом пожаре.',ch=[A('cl','Держись, Марта.',close=True)]),
 # 61, 66
 N('hate','Ты?! У тебя хватило наглости сюда прийти?',when=[OLD('marta_hates',240),F('marta_never')],to='hate2'),
 N('hate2','Я тогда спас тебя.',who='player',to='hate3'),
 N('hate3','Спас? Я отца не любила, это правда. Боялась я его. Но тебя, убийцу, ненавижу ещё больше. У меня теперь муж и дитя, и я не хочу, чтоб дитя знало твоё лицо.',to='hate4'),
 N('hate4','Вон отсюда. Вон, пока мужа не позвала!',do=[SET('marta_never')],ch=[A('ha','(Уйти.)',close=True)]),
 N('never','Марта молча отворачивается.',who='narrator',when=[T('marta_hates')],ch=[A('ne','(Уйти.)',close=True)]),
])
silent=lambda i:A(i,'(Промолчать.)',close=True)
dlg('dlg_marta_bid1','Марта: первый тур',MA,'b',[N('b','Марта ищет глазами тебя. Вся таверна ждёт, что она скажет.',who='narrator',ch=[A('marta_low1','Марта, сбавь. С такой ценой ты отсюда уйдёшь одна.',do=[SET('marta_low_1')],close=True),A('marta_up1','Стой на своём. Ты этих денег стоишь.',do=[SET('marta_up_1')],close=True),silent('marta_none1')|{'effects':[SET('marta_none_1')]}])])
dlg('dlg_marta_bid2','Марта: второй тур',MA,'b',[N('b','Марта молчит и снова ищет глазами тебя.',who='narrator',ch=[A('marta_low2','Сбавь ещё, Марта. Второго такого вечера может и не быть.',do=[SET('marta_low_2')],close=True),A('marta_up2','Не смей сбавлять. Пусть они до тебя дорастут.',do=[SET('marta_up_2')],close=True),silent('marta_none2')|{'effects':[SET('marta_none_2')]}])])
CON=[T('marta_contest'),F('marta_contest_over')]
dlg('dlg_marta_innkeeper','Хозяин таверны',INNK,'usual',[
 N('usual','Заходи, грейся. Пиво тёплое, похлёбка холодная, зато честно предупреждаю.',when=[F('marta_contest')],to='usual2'),
 N('usual2','Летом у нас тут невест сватают. Со всего берега едут: кто жениться, кто поржать. Вторых больше.',ch=[A('u','Понятно.',close=True)]),
 N('busy','Не мешай, видишь, народ на взводе!',when=CON,ch=[A('b','(Отойти.)',close=True)]),
 N('aft_c','Сапожник-то? Мужик тихий, не пьёт. Скучно ей с ним будет, но сытно.',when=[T('marta_contest_over'),T('marta_wed_cobbler')],ch=[A('a','Бывай.',close=True)]),
 N('aft_s','Сидел в углу весь вечер, слова не сказал. А потом встал, и сразу вся таверна протрезвела. До сих пор недостачу по кружкам считаю.',when=[T('marta_contest_over'),T('marta_wed_soldier')],ch=[A('a','Бывай.',close=True)]),
 N('aft_n','Второй год девка ни с чем уходит. Нехорошо это. И смеяться-то никому уже не хотелось.',when=[T('marta_contest_over'),T('marta_nobody')],ch=[A('a','Бывай.',close=True)]),
])
dlg('dlg_marta_lizbet','Лизбет',LIZ,'l',[N('l','Сапоги у порога сними. А потом разговаривай.',ch=[A('a','(Отойти.)',close=True)])])
dlg('dlg_marta_men','Мужики в таверне',SUI,'m',[N('m','Не толкайся, тут все невест смотрят.',when=CON,ch=[A('a','(Отойти.)',close=True)]),N('m2','Садись, коли место найдёшь. Только не на мою шляпу.',when=[F('marta_contest')],ch=[A('a','(Отойти.)',close=True)]),N('m3','Орали мы тогда знатно. Наутро жена спрашивает, чего хрипишь. Сказал: молился.',when=[T('marta_contest_over')],ch=[A('a','(Отойти.)',close=True)])])
dlg('dlg_marta_guests','Гости таверны',M5,'g',[N('g','Похлёбка сегодня удалась. Вчера хуже была, но вчера я об этом молчал.',ch=[A('a','(Отойти.)',close=True)])])
dlg('dlg_marta_cobbler','Сапожник',COB,'c',[N('c','Подмётки у тебя худые. Это я не ругаюсь, это я цену прикидываю.',when=[F('marta_wed_cobbler')],ch=[A('a','В другой раз.',close=True)]),N('c2','Руки у неё и правда рабочие. Говорит только много. А я и не против: в мастерской раньше тихо было, как в гробу.',when=[T('marta_wed_cobbler')],ch=[A('a','Бывай.',close=True)])])
dlg('dlg_marta_soldier','Солдат Арталона',SOL,'s',[N('s','Солдат смотрит в кружку. Говорить он не настроен.',who='narrator',when=[F('marta_wed_soldier')],ch=[A('a','(Отойти.)',close=True)]),N('s2','Отцу её скажи: пришлю. С каждого жалованья. Солдат сказал, солдат сделал.',when=[T('marta_wed_soldier')],ch=[A('a','Передам.',close=True)])])
dlg('dlg_marta_tenant_woman','Новая хозяйка',TW,'w0',[
 N('w0','Дом нам староста отдал, пустой стоял. Прежнего хозяина, говорят, зарубили. Из-за дочери. Мы топор его в колодец... то есть старосте отнесли.',when=[T('marta_father_killed')],ch=[A('a','Живите с миром.',close=True)]),
 N('w1','Дом-то хороший, дёшево достался. Только прежний хозяин тут повесился. Дочь, говорят, с солдатом уехала, он и не снёс.',when=[T('marta_father_alone')],to='w2',do=[SET('marta_heard_end')]),
 N('w2','Не при детях, жена.',char=TM,ch=[A('a','Живите с миром.',close=True)]),
 N('w3','Тут до нас отец дочь порубил. Марту, кажись. Замуж её никто не взял, вот он и озверел.',char=TM,when=[T('marta_left_home')],to='w4',do=[SET('marta_heard_end')]),
 N('w4','А ведь кто-то её на тот конкурс водил. Стоял, говорят, и слова не сказал.',ch=[A('a','(Уйти.)',close=True)])])
dlg('dlg_marta_tenant_man','Новый хозяин',TM,'h',[N('h','Крышу вот перекрываю. С женой поговори, она про дом всё уже у соседей вызнала.',ch=[A('a','Бог в помощь.',close=True)])])
dlg('dlg_marta_burial','Стражник у дома',GRD,'g',[N('g','Проходи, не на что тут смотреть. Сняли мы хозяина с петли. Схороним по-людски, за оградой, под берёзой.',ch=[A('a','(Уйти.)',close=True)])])
# Whoever finds the father may tell any guard; the guards themselves come by only days later.
for k,who in enumerate(('guard_sword','guard_spear')):
    dlg(f'dlg_marta_report_{k+1}','Стражнику: отец Марты',who,'r1',[
     N('r1','Чего такой бледный? Случилось что?',ch=[A('tell','Отец Марты повесился. У себя в доме, у дороги.',to='r2'),A('hold','Нет, ничего.',close=True)]),
     N('r2','Тот, что дочь на выдачу отправлял? Вот беда... Ты его не трогал?',to='r3'),
     N('r3','Нет. Дверь была открыта.',who='player',to='r4'),
     N('r4','Ладно. Сейчас пошлю людей, снимем и схороним по-людски. Спасибо, что мимо не прошёл.',ch=[A('told','(Уйти.)',do=[SET('marta_father_reported')],close=True)])],when=[T('marta_father_found'),F('marta_father_reported'),YOUNG('marta_father_alone',GUARDS_COME)])
# ---------- Scenes ----------
def L(who,text,motion=None,loud=False,pause=None,within=None):
    r=dict(text=text)
    if who:r['speakerCharacterId']=who
    if motion:r['motion']=motion
    if loud:r['loud']=True
    if pause is not None:r['pause']=pause
    if within is not None:r['within']=within
    return r
STAGED={'scene_marta_'+n for n in 'tavern soft angry shout cobbler soldier nobody empty_house'.split()} # told as a talk: the camera goes to who speaks
def scene(i,name,lines,end,to=None):
    s=dict(id=i,name=name,lines=lines,endEffects=end)
    if i in STAGED:s['staged']=True
    if to:s['towardsX'],s['towardsZ']=to
    ops.append(dict(type='scene.upsert',scene=s))
door=(INN[0],INN[1]+9)
leg=[ # told without a break all the way; only the last words wait (metres to the tavern)
 (None,["Дорога длинная. Хочешь, расскажу про Фераласа и Люмеари? Мне её ещё бабка сказывала.","Давно, когда и земли-то толком не было, росло одно Древо. И висело на нём шесть плодов.","Из каждого вышло по богу. Из одного Фералас, огонь: волосы рыжим пламенем, глаза как угли.","Из другого Люмеари, вода: косы синие, а в глазах такая глубина, что глянешь и утонешь."]),
 (None,["Казалось бы, огонь да вода. Им бы шипеть друг на друга.","А они полюбили. Вот так, без сватов и без коров."]),
 (None,["А потом вернулся их отец. Искал жену, а она-то и стала тем Древом.","Увидел он вместо неё шестерых детей и захотел их сожрать. Да, вот такие бывают отцы. Мой ещё ничего.","Дети встали против него все вместе. Небо тряслось, горы из земли лезли. Может, и эти вот оттуда."]),
 (None,["Отца они одолели, сбросили в пропасть. Только Люмеари он успел ранить насмерть.","Умирала она на руках у Фераласа. Он огонь, он всё на свете согреть может, а её удержать не смог.","Когда она затихла, у корней Древа закрутился водоворот. Говорят, вода с тех пор и ластится к тем корням, его ищет."]),
 (None,["Братья и сёстры погоревали и стали жить дальше. Любили, новый мир строили.","А он смотрел на них, и горе в нём прело, как мокрое сено. Века прошли, и полыхнуло.","Сжёг он Древо. Мать свою, выходит. Кто говорит, от злобы. А кто говорит, хотел этим огнём Люмеари вернуть."]),
 (None,["Не вернул. Родные пошли на него войной, почти добили, а он ослепил их вспышкой и ушёл по тени.","И проклял всё, что они сделают. Нас с тобой, стало быть, тоже."]),
 (None,["Все его чудищем зовут. А я вот думаю: меня бы хоть кто вполовину так любил. Только без пожара..."]),(60,["Ну вот. И сказка кончилась, и дорога. Пришли."])]
scene('scene_marta_legend','Легенда Марты',[L(MA,t,within=d) for d,ts in leg for t in ts],[SET('marta_tale_told')],to=door)
scene('scene_marta_tavern','Таверна: невесты',[L(INNK,'Тихо, мужики! Кружки на стол, глаза на невест!',loud=True),L(INNK,'Первой у нас Лизбет, дочка мельника!',loud=True),L(LIZ,'Две коровы, свинья и восемьсот золотых. И чтоб сапоги у порога снимал.'),
 L(SUI,'Да за такую я и сам разуюсь, и тестя разую! Беру!',motion='dance',loud=True),L(INNK,'По рукам! Следующая, Марта! Выходи, не прячься.',loud=True),L(MA,'Три коровы, две свиньи и полторы тысячи золотых.'),L(None,'Тишина. Кто-то роняет кружку.',pause=2.5),
 L(M1,'Сколько?!',motion='face_surprised',loud=True),L(INNK,'Марта, девонька... ты, может, оговорилась?'),L(MA,'Я считать умею.')],[SET('marta_ask_1'),e('start_dialogue','dlg_marta_bid1',secondaryId=MA)])
round2=[L(INNK,'Горло промочили? Второй тур!',loud=True),L(INNK,'Марта, последнее твоё слово. Сколько?')]; ask2=[SET('marta_ask_2'),e('start_dialogue','dlg_marta_bid2',secondaryId=MA)]
rude=[L(M1,'Да хер пойми, разродишься ты ваще! Глянь, худая какая!',motion='indignation',loud=True,pause=3),L(M2,'Да тебя бы за золото гном бы не поимел!',motion='indignation',loud=True,pause=2.6),L(M3,'Да у меня груди и то больше твоих! Я, что ли, детей выкармливать буду?',motion='indignation',loud=True,pause=3.6),L(M4,"Тел'фарен таких тощих в пустыне ветрами сдувает да за дюнами хоронит!",motion='indignation',loud=True,pause=3.6)]
scene('scene_marta_soft','Таверна: мягче',[L(MA,'И ты туда же... Ладно. Две коровы, свинья и тысяча.'),L(M1,'О, другой разговор! Дороговато, но хоть не грабёж.'),L(M2,'Худая какая... Ну да ничего, откормить можно.'),L(M3,'Думай, Марта, думай. Ещё чуток скинь.')]+round2,ask2)
scene('scene_marta_angry','Таверна: злее',[L(MA,'Слыхали? Цена прежняя!',loud=True)]+rude+[L(M1,'Полторы тысячи за мешок костей! Да я за эти деньги кузню куплю, она хоть греет!',motion='indignation',loud=True),L(M2,'И защитничка своего забирай! Пусть сам на тебе и женится!',motion='indignation',loud=True)]+round2,ask2)
scene('scene_marta_shout','Таверна: орут',rude+round2,ask2)
scene('scene_marta_cobbler','Марту берёт сапожник',[L(MA,'Корова, свинья и пятьсот золотых. И хватит с меня.'),L(COB,'Ну... за столько возьму. Руки у неё вроде рабочие. Шить умеешь?'),L(MA,'Умею.'),L(COB,'Вот и ладно. По рукам.',motion='give'),L(MA,'Довёл, как обещал. Ступай к отцу, обрадуй.')],[SET('marta_contest_over'),SET('marta_wed_cobbler')])
scene('scene_marta_soldier','Солдат Арталона',[L(MA,'Три коровы, две свиньи, полторы тысячи. Не нравится, пейте дальше.',loud=True),L(M3,'У-у-у! Гони её!',motion='indignation',loud=True,pause=2),L(M2,'Домой иди, жердь!',motion='indignation',loud=True,pause=1.6),
 L(SOL,'Пасти позакрывали, псы! А то ваши причиндалы я вечером брошу змеям да птицам!',motion='command_signal',loud=True),L(None,'Тишина. Солдат поворачивается к Марте.',pause=2.5),L(SOL,'Поехали со мной, Марта. Коров не обещаю, но папке твоему что-нибудь да выбью из солдатского пайка, да и деньги отдам потихоньку.'),
 L(MA,'А если я храплю?'),L(SOL,'Я в казарме двенадцать лет. Напугала.'),L(MA,'Спасибо тебе. Отцу скажи... скажи, что я сама пошла.')],[SET('marta_contest_over'),SET('marta_wed_soldier')])
scene('scene_marta_nobody','Марту никто не взял',[L(INNK,'Ну, мужики? Никто? Последний раз спрашиваю...'),L(None,'Мужики глядят в кружки.',pause=2.5),L(INNK,'Никто. Прости, Марта.'),L(MA,'Пошли домой. И не смотри на меня так. Ты весь вечер молчал, вот и дальше молчи.')],[SET('marta_contest_over'),SET('marta_nobody')])
scene('scene_marta_revenge','Отец мстит',[L(FA,'Стой! Где моя дочь?!',loud=True),L(HERO,'Послушай...'),L(FA,'Я тебе её живую доверил! Живую! Пятьсот золотых сулил, дурак старый, чтоб ты её сберёг!',motion='indignation',loud=True),L(FA,'Нет у меня больше никого. И тебя сейчас не будет!',loud=True)],[])
scene('scene_marta_fury','Марта в ярости',[L(MA,'Что ты наделал?! Это же отец мой! Какой ни есть, а отец!',motion='indignation',loud=True),L(MA,'Стража! Стража! Убили!',motion='rally_shout',loud=True)],[e('call_guards',MA,amount=200),SET('marta_hates')])
scene('scene_marta_empty_house','Дом отца',[L(None,'Дверь не заперта, очаг холодный.'),L(None,'Отец Марты повесился в собственном доме.'),L(None,'На столе две миски. Вторая чистая.'),L(None,'Надо сказать стражникам. Кроме тебя, никто об этом ещё не знает.')],[SET('marta_father_found')])
# ---------- The quest ----------
def tr(i,pr,when,step=None,out=None,do=None,obj=False):
    t=dict(id=i,priority=pr,requireObjectives=obj,conditions=when,effects=do or [])
    if step:t['targetStepId']=step
    if out:t['outcomeId']=out
    return t
DEADF=c('npcDead',FA); DEADM=c('npcDead',MA)
fury=tr('father_struck',95,[DEADF,c('npcAlive',MA),c('heroNear',MA,25)],'fury',do=[SET('marta_father_killed'),e('stop_following',MA),e('play_scene','scene_marta_fury')])
fdead=tr('father_gone',90,[DEADF],out='father_dead',do=[SET('marta_father_killed'),e('stop_following',MA)])
lost=[tr('marta_dies',100,[DEADM],'mourn',do=[SET('marta_dead')]),tr('marta_left',99,[T('marta_gone')],'mourn')]
WAITS={'bids':'Побыть рядом с Мартой','bids2':'Побыть рядом с Мартой','verdict':'Побыть рядом с Мартой','fury':'Марта зовёт стражу','mourn':'Отец ещё ничего не знает','revenge':'Отец ещё ничего не знает'}
def wait(i,text='Ждать'): return [dict(id='wait_'+i,type='choice',targetId='marta_never_'+i,count=1,text=text,navigationHint='hidden')]
def step(i,title,text,trs,objs=None,enter=None): return dict(id=i,title=title,journalText=text,objectives=objs or wait(i,WAITS[i]),transitions=trs,onEnterEffects=enter or [],onCompleteEffects=[])
def ob(i,t,target,text,**k): return dict(id=i,type=t,targetId=target,count=1,text=text,**k)
steps=[
 step('gate','Марта','Отец позвал Марту. Поговорить с ней у калитки.',[tr('go',50,[T('marta_on_road')],'road',do=[e('follow_hero',MA,secondaryId='marta_gone'),e('play_scene','scene_marta_legend')]),fury,fdead,*lost],[ob('meet','talk',MA,'Поговорить с Мартой')]),
 step('road','Проводить Марту','Довести Марту до деревни на берегу. Дорога идёт от дома на запад, краем леса. Марта идёт рядом: не убегать далеко и беречь её от зверей.',[tr('there',50,[],'tavern',obj=True),fury,fdead,*lost],[ob('lead','escort',MA,'Довести Марту до таверны',targetX=door[0],targetZ=door[1],searchRadius=12)]),
 step('tavern','Конкурс невест','Марта на месте. Войти с ней в таверну. Если легенда не кончилась, Марта доскажет её у двери.',[tr('inside',50,[c('heroInRoom',TAV['id']),c('heroNear',MA,12)],'bids',do=[e('stop_scene','scene_marta_legend'),SET('marta_contest'),e('stop_following',MA),e('play_scene','scene_marta_tavern')]),fury,fdead,*lost],[ob('enter','reachMarker','marta_tavern_door','Войти в таверну',targetX=door[0],targetZ=door[1])]),
 step('bids','Первый тур','Марта назвала цену. Побыть рядом, пока не сговорятся.',[tr('low',50,[T('marta_low_1')],'bids2',do=[e('play_scene','scene_marta_soft')]),tr('up',49,[T('marta_up_1')],'bids2',do=[e('play_scene','scene_marta_angry')]),tr('said_nothing',48,[T('marta_none_1')],'bids2',do=[e('play_scene','scene_marta_shout')]),tr('stood',40,[OLD('marta_ask_1',.7),c('heroNotTalking')],'bids2',do=[SET('marta_none_1'),e('play_scene','scene_marta_shout')]),fdead,*lost]),
 step('bids2','Второй тур','Хозяин таверны спросит Марту ещё раз. Побыть рядом, пока не сговорятся.',[],None),
 step('verdict','Решение','Последнее слово сказано. Побыть рядом, пока не сговорятся.',[tr('cob',50,[T('marta_wed_cobbler')],'tell_cobbler'),tr('sol',49,[T('marta_wed_soldier')],'tell_soldier'),tr('nob',48,[T('marta_nobody')],'back_home',do=[e('follow_hero',MA,secondaryId='marta_gone')]),fdead,*lost]),
 step('tell_cobbler','Вернуться к отцу','Рассказать отцу, что Марту взял в жёны сапожник.',[tr('done',50,[T('marta_told_cobbler')],out='cobbler'),fdead],[ob('tell','talk',FA,'Поговорить с отцом Марты')]),
 step('tell_soldier','Вернуться к отцу','Рассказать отцу, что Марта уехала с солдатом Арталона.',[tr('done',50,[T('marta_father_alone')],out='soldier'),fdead],[ob('tell','talk',FA,'Поговорить с отцом Марты')]),
 step('back_home','Отвести Марту домой','Марту никто не взял. Отвести её домой, к отцу.',[tr('home',50,[],'scolding',obj=True,do=[SET('marta_brought_home'),e('stop_following',MA)]),fury,fdead,*lost],[ob('lead_back','escort',MA,'Отвести Марту домой',targetX=YARD[0],targetZ=YARD[1],searchRadius=9)]),
 step('scolding','Поговорить с отцом','Марта дома. Поговорить с её отцом.',[tr('left',50,[T('marta_left_home')],out='nobody'),fury,fdead],[ob('face','talk',FA,'Поговорить с отцом Марты')]),
 step('fury','Марта','Отец Марты мёртв. Марта зовёт стражу.',[tr('hates',50,[T('marta_hates')],out='hates'),tr('she_dies',40,[DEADM],out='hates')]),
 step('mourn','Марты больше нет','Марта не дошла. Отец ждёт вестей.',[tr('found_out',60,[OLD('marta_dead',5)],'revenge',do=[e('hunt_hero',FA,secondaryId='scene_marta_revenge')]),tr('found_out2',59,[OLD('marta_gone',5)],'revenge',do=[e('hunt_hero',FA,secondaryId='scene_marta_revenge')]),tr('comes_first',58,[c('heroNear',FA,7)],'revenge',do=[e('hunt_hero',FA,secondaryId='scene_marta_revenge')]),fdead]),
 step('revenge','Марты больше нет','Марта не дошла. Отец ждёт вестей.',[tr('father_falls',60,[DEADF],out='avenged',do=[SET('marta_father_killed'),e('log_message',value='Отец: Марта... прости... не уберёг...')]),tr('runs',50,[T(FA+'_lost_hero')],out='hunted')]),
]
S0=lambda i,pr,when,sc:tr(i,pr,when,'verdict',do=[e('play_scene',sc)])
quiet2=[OLD('marta_ask_2',.7),c('heroNotTalking')]
steps[4]['transitions']=[S0('low',60,[T('marta_low_2')],'scene_marta_cobbler'),S0('up',59,[T('marta_up_2')],'scene_marta_soldier')]+[S0(f'{n}_{w}',p-k,when+[T(f)],sc) for k,(w,when) in enumerate((('said',[T('marta_none_2')]),('stood',quiet2))) for n,p,f,sc in(('kept_low',50,'marta_low_1','scene_marta_cobbler'),('kept_up',48,'marta_up_1','scene_marta_soldier'),('kept_none',46,'marta_none_1','scene_marta_nobody'))]+[fdead,*lost]
def outc(i,title,text,status,gold=0,xp=0): return dict(id=i,title=title,completeText=text,status=status,rewardGold=gold,rewardXp=xp)
OUTS=[outc('cobbler','Выдача есть выдача','Марту взял в жёны сапожник. Отец заплатил половину.','completed',250,120),outc('soldier','Сама пошла','Марта уехала с солдатом Арталона. Отец выгнал тебя без гроша.','completed',0,120),outc('nobody','Нет выдачи, нет и денег','Марту никто не взял. Она осталась у отца.','failed'),
 outc('hates','Марта в ярости','Отец Марты мёртв. Марта сказала страже, кто это сделал.','failed'),outc('avenged','Отец погиб, мстя за дочь','Марты нет, и её отца тоже.','failed'),outc('hunted','Отец не простил','Отец Марты будет искать тебя.','failed'),outc('father_dead','Некому платить','Отец Марты мёртв.','failed')]
ops.append(dict(type='quest.upsert',quest=dict(id=Q,name='Баба на выдачу',giverCharacterId=FA,summary='Отвести Марту в соседнюю деревню на конкурс невест.',offerText='Доведи мою Марту до деревни на берегу.',hailText='Эй! Добрый человек! Постой, дело есть!',progressText='Береги её.',completeText='Выдача есть выдача.',rewardGold=0,rewardXp=0,rewardItemIds=[],category='side',startMode='offer_and_accept',steps=steps,outcomes=OUTS,
 conditions=[],navigationHint='exact_marker')))
ops.append(dict(type='quest.upsert',quest=dict(id='quest_marta_after',name='Дом отца Марты',giverCharacterId=FA,summary='Что было потом. В журнале не видно.',offerText='',progressText='',completeText='',rewardGold=0,rewardXp=0,category='hidden',startMode='hidden_start',steps=[
 dict(id='begun',title='Тишина',journalText='',objectives=wait('begun'),onCompleteEffects=[],onEnterEffects=[],transitions=[tr('began',50,[ACT],'later',do=[SET('marta_begun')])]),
 dict(id='later',title='Тишина',journalText='',objectives=wait('later'),onCompleteEffects=[],onEnterEffects=[],transitions=[tr('house',50,[OLD('marta_father_alone',HANGS),YOUNG('marta_father_alone',GUARDS_COME),c('heroInRoom',DAD['id']),F('marta_father_reported')],'over',do=[e('play_scene','scene_marta_empty_house')])]),
 dict(id='over',title='Тишина',journalText='',objectives=wait('over'),onCompleteEffects=[],onEnterEffects=[],transitions=[tr('never',1,[T('marta_no_such_flag')],out='end')])],outcomes=[outc('end','Конец','','completed')],navigationHint='hidden')))
# ---------- Where they live ----------
MARK='@marker'
def npc(i,who,name,places):
    x,z=places[0][:2]; ops.append(dict(type='object.place',placement=dict(id=i,assetId=MARK,spaceId='world-main',x=x,z=z,width=1.5,height=1.5,rotation=0,kind='npc',name=name,layer=0,visible=True,locked=False,overrides=dict(links=dict(definitionId=who),presence=dict(places=[dict(x=round(a[0],2),z=round(a[1],2),conditions=a[2],**(a[3] if len(a)>3 else {})) for a in places])))))
tx,tz=TAV['x'],TAV['z']; dx,dz=DAD['x'],DAD['z']; NIGHT=HOURS(21,6)
P=lambda pose=None,facing=None:{k:v for k,v in(('pose',pose),('facing',facing)) if v}
fl=[YOUNG('marta_father_alone',HANGS),YOUNG('marta_left_home',48)]
npc('npc-marta-father',FA,'Отец Марты',[(dx+3.4,dz+3.0,fl+[NIGHT]),(*YARD,fl)])
rope=(dx+6.4,dz+3.4,P('hanged','left'))
npc('npc-marta-father-hanged',FAH,'Отец Марты',[(*rope[:2],[OLD('marta_father_alone',HANGS),YOUNG('marta_father_alone',GUARDS_COME),F('marta_father_reported')],rope[2]),(*rope[:2],[T('marta_father_reported'),YOUNG('marta_father_reported',1),YOUNG('marta_father_alone',GUARDS_COME)],rope[2])])
stage=(tx+12.2,tz+5.4); cobhome=(C[0]+27,C[1]-2)
npc('npc-marta',MA,'Марта',[(*stage,[T('marta_contest'),F('marta_contest_over')],P(facing='left')),(*stage,[T('marta_contest_over'),ACT,F('marta_brought_home')]),(*cobhome,[T('marta_wed_cobbler')]),(YARD[0]-2.6,YARD[1]+.6,[ACT,F('marta_contest'),F('marta_dead'),F('marta_gone'),F('marta_on_road')]),(YARD[0]-2.6,YARD[1]+.6,[T('marta_brought_home'),F('marta_hates'),YOUNG('marta_left_home',48)]),(YARD[0]-2.6,YARD[1]+.6,[T('marta_hates'),YOUNG('marta_hates',12)]),(C[0]-25,C[1]+20,[OLD('marta_hates',240)])])
eve=[HOURS(17,1)]; con=[T('marta_on_road'),YOUNG('marta_contest_over',3)]
def crowd(i,who,name,x,z,pose,facing,day=None):
    npc(i,who,name,[(x,z,con,P(pose,facing)),(x,z,eve,P(pose,facing))]+(day or []))
npc('npc-marta-innkeeper',INNK,'Хозяин таверны',[(tx+11,tz+1.9,[])])
npc('npc-marta-lizbet',LIZ,'Лизбет',[(tx+9.8,tz+5.4,con,P(facing='right'))])
# Six tables, two at each: they sit a hand's breadth before the table so that what they hold is seen.
COLS,ROWS=(3.4,18.6),(5.6,8.6,11.6); DR,EAT='tavern_drink','tavern_eat'
def seat(col,row,side): return tx+COLS[col]+1.7*side,tz+ROWS[row]+.05
def guest(i,who,name,col,row,side,pose,day=None): crowd(i,who,name,*seat(col,row,side),pose,'left' if side>0 else 'right',day)
guest('npc-marta-man-1',M1,'Мужик',0,0,-1,DR); guest('npc-marta-man-2',M2,'Мужик',0,0,1,EAT); guest('npc-marta-man-3',M3,'Мужик',0,1,-1,EAT); guest('npc-marta-suitor',SUI,'Пастух',0,1,1,DR)
guest('npc-marta-man-5',M5,'Лодочник',0,2,-1,DR); guest('npc-marta-man-6',M6,'Рыбачка',0,2,1,EAT); guest('npc-marta-man-4',M4,'Мужик',1,0,-1,DR); guest('npc-marta-cobbler',COB,'Сапожник',1,0,1,EAT,[(C[0]+24,C[1]-2,[HOURS(7,17)])])
guest('npc-marta-man-7',M7,'Жена рыбака',1,1,-1,EAT); guest('npc-marta-man-8',M8,'Погонщик',1,1,1,DR)
npc('npc-marta-soldier',SOL,'Солдат Арталона',[(tx+13.6,tz+5.5,[T('marta_wed_soldier'),ACT],P(facing='left')),(*seat(1,2,1),con+[F('marta_wed_soldier')],P(DR,'left'))])
def ten(x,z,ix): return [(px,pz,[OLD(f,h)]+n) for px,pz,n in((dx+ix,dz+3.0,[NIGHT]),(x,z,[])) for f,h in(('marta_father_alone',120),('marta_left_home',96),('marta_father_killed',72))]
npc('npc-marta-tenant-man',TM,'Новый хозяин',ten(YARD[0]+2.5,YARD[1]-.5,3.4)); npc('npc-marta-tenant-woman',TW,'Новая хозяйка',ten(YARD[0],YARD[1],6.4))
npc('npc-marta-burial',GRD,'Стражник у дома',[(YARD[0],YARD[1],[OLD('marta_father_reported',1),YOUNG('marta_father_reported',12)]),(YARD[0],YARD[1],[OLD('marta_father_alone',GUARDS_COME),YOUNG('marta_father_alone',GUARDS_COME+12),F('marta_father_reported')])])
# ---------- Rooms and what stands in them ----------
def thing(i,lib,x,z,name=None,flip=False,door=None,layer=0,bottom=False,w=None,holds=None): ops.append(dict(type='@lib',id=i,lib=lib,x=x,z=z,name=name,flip=flip,door=door,layer=layer,bottom=bottom,w=w,holds=[dict(itemId=a,quantity=b) for a,b in holds or []]))
ops.append(dict(type='room.upsert',room=TAV)); ops.append(dict(type='room.upsert',room=DAD)); n=0
def inside(lib,x,z,**k):
    global n; n+=1; thing(f'object-marta-in-{n}',lib,x,z,bottom=True,**k)
I='interiors_v1_'
inside(I+'tavern_counter',tx+11,tz+2.9)
Mk='market_v1_'; PLATE,BOWL,CLAY,PEWTER,WOOD=I+'plate_earthenware',I+'bowl_wooden',I+'mug_clay',I+'mug_pewter','wooden_mug'
def ware(x,z,*what):
    """Upon a table: every thing by how far aside of the middle and how far down the board it stands; a later one lies over an earlier one."""
    for k,(lib,dx_,dz_) in enumerate(what): inside(lib,x+dx_,z-.84+dz_,layer=1+k)
ware(tx+11,tz+2.94,(PEWTER,-1.6,.02),(CLAY,-1.3,.08),(WOOD,-1.02,.02),(PLATE,-.2,.1),('loaf',-.2,.05),(BOWL,.62,.1),(PEWTER,1.35,.06),(CLAY,1.62,.02))
for k,x in enumerate((8.1,9.6,12.4,13.9)): inside(I+'shelf',tx+x,tz+.25)
for x in(4.4,17.6): inside(I+'hearth',tx+x,tz+.35)
for x in(1.6,6.4,15.6,20.4): inside(I+'window_in',tx+x,tz-.9)
for x,h in((.9,None),(2.0,[('m_cave_salt',1)]),(20,None),(21.1,[('m_fat',2)])): inside('matter_v1_barrel',tx+x,tz+1.2,holds=h)
inside('matter_v1_crate',tx+15.6,tz+1.3,holds=[('m_coal',3)]); inside('matter_v1_sack',tx+6.5,tz+1.2,holds=[('m_flax',2)]); inside('matter_v1_basket',tx+7.2,tz+1.5,holds=[('m_wool',1)])
for x in COLS:
    for z in ROWS:
        inside(I+'table',tx+x,tz+z)
        for side in(-1,1): inside(I+'chair',tx+x+1.7*side,tz+z-.4,flip=side>0)
# No two tables are laid alike; the guests hold their own mug or bread over the edge.
LAID=[[(PLATE,-.35,.1),('pie_apple',-.35,.06),(CLAY,.2,.02),(PEWTER,.62,.12)],[(BOWL,-.5,.1),(WOOD,0,.02),(PLATE,.5,.12),('loaf',.5,.07)],[(CLAY,-.62,.04),(PLATE,0,.1),('vatrushka',0,.07),(WOOD,.55,.03)],
 [(PEWTER,-.6,.1),(BOWL,-.1,.05),(PLATE,.5,.1),('pie_mushroom',.5,.06)],[(PLATE,-.45,.1),('flatbread',-.45,.07),(WOOD,.1,.03),(BOWL,.6,.12)],[(WOOD,-.6,.05),(CLAY,-.25,.12),(PLATE,.4,.08),('pie_berry',.4,.04)]]
for i,(x,z) in enumerate((x,z) for x in COLS for z in ROWS): ware(tx+x,tz+z,*LAID[i])
inside(I+'rug',tx+11,tz+6.3,layer=-1)
# A poor man's house, but a house: his bed and hers, a table for two, a hearth, what is left of the stores.
inside(I+'bed',dx+1.1,dz+2.1); inside(I+'bed',dx+8.9,dz+2.1); inside(I+'hearth',dx+3.6,dz+.35); inside(I+'window_in',dx+6.4,dz-.9); inside(I+'shelf',dx+2.2+3.0,dz+.25)
inside(I+'table',dx+2.7,dz+5.0); inside(I+'chair',dx+1.0,dz+4.6); inside(I+'chair',dx+4.4,dz+4.6,flip=True); ware(dx+2.7,dz+5.0,(BOWL,-.45,.1),(BOWL,.45,.1),(CLAY,0,.02)); inside('matter_v1_sack',dx+9.2,dz+5.9,holds=[('m_flax',2)]); inside('matter_v1_basket',dx+8.2,dz+6.2,holds=[('m_wool',1)]); inside('matter_v1_barrel',dx+9.3,dz+4.6,holds=[('m_cave_salt',1),('m_fat',1)])
inside(I+'chair',dx+7.4,dz+3.9,flip=True)
# ---------- The passage, the road and the village ----------
def stroke(i,m,r,pts): ops.append(dict(type='@stroke',id=i,material=m,radius=r,points=pts))
stroke('marta-pass','cover_erase',14,[(20414,11200),(20426,11212),(20440,11218)])
SHORE=[(20557,10861),(20545,10861),(20528,10861.5),(20512,10862),(20496,10865),(20480,10873),(20464,10884),(20450,10895),(C[0]+10,C[1])]
stroke('marta-road-clear','cover_erase',4.5,SHORE[1:]); stroke('marta-road-shore','road',2.2,SHORE)
stroke('marta-square','dirt',8,[(C[0]-4,C[1]),(C[0]+4,C[1])])
stroke('marta-road-yard','road',1.1,[(20560,10849),(20566,10849.5),(20570,10847.5),(20570.6,10845)])
for i,pts in enumerate([[(-6,0),(-18,-3),(-24.5,-5)],[(6,-1),(15,-3),(22,-5)],[(-6,3),(-16,11),(-24,18)],[(6,3),(15,11),(22.5,19)],[(1,0),(3.3,-13)],[(0,4),(-2,30)]]): stroke(f'marta-path-{i+1}','road',1.4,[(C[0]+x,C[1]+z) for x,z in pts])
V='village_v1_'
thing('object-marta-father-house','settlement_seed_store',*HOUSE,name='Дом отца Марты',door=DAD['id'],w=12)
thing('object-marta-inn',V+'small_inn',*INN,name='Таверна «Тихий берег»',door=TAV['id'])
thing('object-marta-cobbler-house',V+'tailor_shop',C[0]+26,C[1]-13,name='Мастерская сапожника'); thing('object-marta-home-1',V+'timber_home',C[0]-27,C[1]-14,name='Деревянный дом')
thing('object-marta-home-2',V+'stone_home',C[0]-24,C[1]+11,name='Каменный дом'); thing('object-marta-home-3',V+'fisher_home',C[0]+28,C[1]+14,name='Дом рыбака'); thing('object-marta-home-4',V+'guest_cottage',C[0]+1,C[1]+25,name='Домик')
thing('object-marta-well',V+'well_pavilion',C[0]+3,C[1]+4); thing('object-marta-board',V+'notice_board',C[0]-7,C[1]-6)
for i,(x,z) in enumerate(((-9,3),(9,-4),(-3,-11))): thing(f'object-marta-lantern-{i+1}',V+'lantern_post',C[0]+x,C[1]+z)
thing('object-marta-bench-1',V+'carved_bench',C[0]-5,C[1]+7); thing('object-marta-cart',V+'market_cart',C[0]+10,C[1]+6)
for i,(l,x,z) in enumerate((('barrel',10.6,-14.2),('barrel',11.8,-13.6),('crate',-11,-14),('sack',17.6,-6),('basket',35,18.6),('basket',36.2,19.2))): thing(f'object-marta-goods-{i+1}','matter_v1_'+l,C[0]+x,C[1]+z)
thing('object-marta-yard-1','village_v1_rain_barrel',YARD[0]+6.9,YARD[1]-4.2)
for i,x in enumerate((-.6,1,4.6)): thing(f'object-marta-fence-{i+1}','matter_v1_fence',YARD[0]+x,YARD[1]+4)
def plain(i,who,name,x,z): ops.append(dict(type='object.place',placement=dict(id=i,assetId=MARK,spaceId='world-main',x=x,z=z,width=1.5,height=1.5,rotation=0,kind='npc',name=name,layer=0,visible=True,locked=False,overrides=dict(links=dict(definitionId=who)))))
plain('npc-marta-guard-1','guard_sword','Стражник',C[0]-14,C[1]+1); plain('npc-marta-guard-2','guard_spear','Стражник с копьём',C[0]+14,C[1]-2)
cx,cz=int(C[0]/2),int(C[1]/2)
ops.append(dict(type='habitat.upsert',habitat=dict(id='habitat_shore_people',name='Жители «Тихого берега»',color='#e0b050',range=[{'z':z,'from':cx-20,'to':cx+20} for z in range(cz-14,cz+17)],den=[],members=[dict(characterId='char_2',count=2),dict(characterId='char_3',count=2),dict(characterId='char_4',count=3)],breeds=False)))
ops.append(dict(type='zone.upsert',zone=dict(id='marta_shore_village',name='Тихий берег',type='settlement',shape='circle',x=C[0],z=C[1],radius=48,description='Деревня на западном берегу, недалеко от города.')))
ops.append(dict(type='@habitat',id='habitat_boars',z=5450,x=10255)) # the boars' corner, by its first row: away from the village and its road
if len(sys.argv)>2 and sys.argv[2]=='move': ops=[o for o in ops if o['id' if 'id' in o else 'type']!='marta-pass'] # another place: everything anew; the way through the mountains stays
if len(sys.argv)>2 and sys.argv[2]=='update': # the quest is in the map already: only what has changed since
    ops=[o for o in ops if o['type'] in('character.upsert','dialogue.upsert','scene.upsert','quest.upsert','room.upsert') or o['type']=='object.place' and 'presence' in o['placement']['overrides'] or o['type']=='@lib' and (o['id'].startswith('object-marta-in-') or o['id'] in('object-marta-father-house','object-marta-yard-1'))]
json.dump(ops,open(OUT,'w',encoding='utf-8'),ensure_ascii=False,indent=1); print(len(ops),'operations')
