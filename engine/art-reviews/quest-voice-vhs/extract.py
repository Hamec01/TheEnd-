"""Read current playable dialogue only; never modify quests or the game."""
from pathlib import Path
import json,re,hashlib,math
HERE=Path(__file__).resolve().parent
ROOT=HERE.parents[2]
SOURCE=ROOT/'engine/worlds/materik/projects/project-51f4b15386064edea74ba5ce84a329f1/project.json'
document=json.loads(SOURCE.read_text('utf-8-sig'))['project']
characters={c['id']:c for c in document['characters']}
quest_givers={q.get('giverCharacterId') for q in document['quests']}
records={};excluded=[]
def add(text,binding,category,speaker):
    text=text.strip()
    if not re.search('[А-Яа-яЁё]',text):return
    key=hashlib.sha256(text.encode()).hexdigest()
    if key in records:
        records[key]['bindings'].append(binding);return
    stem=re.sub('[^a-zA-Z0-9_-]+','_',binding['id'])+'--'+key[:10]
    words=len(re.findall(r'\S+',text))
    records[key]=dict(id=stem,text=text,textSha256=key,category=category,speaker=speaker,
        bindings=[binding],file='lines/'+stem+'.wav',mp3='lines/'+stem+'.mp3',
        estimatedSpeechSeconds=round(max(2.4,words/2.65+1.1),1),status='queued')
for dialogue in document['dialogues']:
    npc=characters.get(dialogue.get('npcCharacterId'),{})
    quest=dialogue['id'].startswith(('dlg_marta','dlg_lorik')) or dialogue.get('npcCharacterId') in quest_givers
    merchant=bool(npc.get('shopItemIds'))
    for node in dialogue['nodes']:
        binding=dict(kind='dialogue_node',id=dialogue['id']+'__'+node['id'],dialogueId=dialogue['id'],nodeId=node['id'])
        if node['speaker']=='player':
            excluded.append(dict(binding=binding,reason='player_voice_disabled_by_author',text=node['text']));continue
        if not (quest or merchant) or node['speaker']=='narrator':
            excluded.append(dict(binding=binding,reason='not_quest_or_merchant' if not (quest or merchant) else 'narrator_stage_direction',text=node['text']));continue
        speaker='player' if node['speaker']=='player' else node.get('speakerCharacterId') or dialogue.get('npcCharacterId') or 'npc'
        add(node['text'],binding,'quest' if quest else 'merchant',speaker)
    # Choice labels are menu controls, not spoken before the player selects them.
for q in document['quests']:
    for field in ('offerText','progressText','completeText'):
        if q.get(field):add(q[field],dict(kind='quest_talk_fallback',id=q['id']+'__'+field,questId=q['id'],field=field),'quest',q.get('giverCharacterId') or 'npc')
trading=[
 ('shop_show','Посмотри мои товары.','engine/src/TheEnd.Runtime/Gameplay/GameWorld.cs','OpenShop'),
 ('stall_baker','Ещё тёплое! Выбирай.','engine/src/TheEnd.Runtime/Gameplay/GameWorld.Market.cs','OpenStall/baker'),
 ('stall_trader','Подходи, смотри, что есть.','engine/src/TheEnd.Runtime/Gameplay/GameWorld.Market.cs','OpenStall/trader'),
 ('stall_gatherer','Своё, сегодня собрано.','engine/src/TheEnd.Runtime/Gameplay/GameWorld.Market.cs','OpenStall/gatherer'),
 ('trade_no_need','такое мне не нужно.','engine/src/TheEnd.Runtime/Gameplay/GameWorld.Market.cs','SellAt/rejected'),
 ('trade_no_money','денег больше нет.','engine/src/TheEnd.Runtime/Gameplay/GameWorld.Market.cs','SellAt/no-money'),
 ('stable_greeting','Здравствуй, путник. Лошади у меня крепкие, сам растил. Хочешь купить?','engine/src/TheEnd.Runtime/Gameplay/GameWorld.Horse.cs','AskGroom/no-horse'),
 ('stable_choose','Какую тебе? Смотри, вон они сено жуют.','engine/src/TheEnd.Runtime/Gameplay/GameWorld.Horse.cs','AnswerGroom/horse'),
 ('stable_bought','Береги её, и она тебя вынесет.','engine/src/TheEnd.Runtime/Gameplay/GameWorld.Horse.cs','BuyHorse/success'),
]
for key,text,source,event in trading:
    assert text in (ROOT/source).read_text('utf-8-sig'),(key,'source text changed')
    add(text,dict(kind='merchant_event_text',id=key,source=source,event=event),'merchant','merchant')
stables=ROOT/'engine/src/TheEnd.Runtime/Library/Stables.cs'
for line in stables.read_text('utf-8-sig').splitlines():
    if not line.strip().startswith('new("horse_') or '"horse_' not in line or line.count('"')<8:continue
    strings=re.findall(r'"([^"\n]*)"',line)
    if len(strings)<4 or not strings[-1].endswith('.'):continue
    if strings[0] not in {i['id'] for i in document['items']}:continue
    horse_name=strings[-2]
    if not re.fullmatch('[А-Яа-яЁё]+',horse_name):continue
    add(f'А, {horse_name}! Помнит меня, гляди-ка. Ну, с чем пришёл?',dict(kind='merchant_template',id='stable_return_'+strings[0],source='engine/src/TheEnd.Runtime/Gameplay/GameWorld.Horse.cs',dialogueId='stable',nodeId='ask',horseName=horse_name),'merchant','groom')
hours={8}
def schedules(value):
    if isinstance(value,dict):
        if (value.get('shopOpen') is True or value.get('activity') in ['shop','work']) and isinstance(value.get('startHour'),int):hours.add(value['startHour'])
        for v in value.values():schedules(v)
    elif isinstance(value,list):
        for v in value:schedules(v)
schedules(document['characters'])
for hour in sorted(hours):
    add(f'Сегодня лавка закрыта. Приходи в {hour:02d}:00.',dict(kind='merchant_template',id='shop_closed_'+str(hour),source='engine/src/TheEnd.Runtime/Gameplay/GameWorld.Social.cs',event='shop_closed',opensAt=hour),'merchant','merchant')
clips=list(records.values());batches=[];current=[];at=.4
for clip in clips:
    if clip['bindings'][0]['id']=='dlg_marta_father__offer':continue # narrator pilot already recorded separately
    speech=clip['estimatedSpeechSeconds']
    if at+speech+1.4>145 and current:
        batches.append(dict(id=f'batch-{len(batches)+1:02}',seconds=round(at+.4,1),lines=current));current=[];at=.4
    current.append(dict(clipId=clip['id'],start=round(at,1),end=round(at+speech,1),text=clip['text']))
    at=round(at+speech+1.2,1)
if current:batches.append(dict(id=f'batch-{len(batches)+1:02}',seconds=round(at+.4,1),lines=current))
queue=dict(schemaVersion=1,status='narrator_recording',source=str(SOURCE.relative_to(ROOT)).replace('\\','/'),sourceProjectId=document['id'],sourceRevision=document['revision'],sourceSha256=hashlib.sha256(json.dumps(document,ensure_ascii=False,sort_keys=True).encode()).hexdigest(),scope='quest dialogue + player-facing merchant speech; exclude NPC-to-NPC ambient talk, UI choice labels, narrator/stage directions, quest journals and item/scene descriptions',voice='one catalog narrator selected by agent; user abandoned VHS direction',clips=clips,batches=batches,excluded=excluded,dynamicLimitations=['Custom player-given horse names require runtime TTS or text-only fallback; default breed names are queued.','New or edited quest text requires fresh clips with a new text hash.'])
(HERE/'queue.json').write_text(json.dumps(queue,ensure_ascii=False,indent=2),encoding='utf-8')
(HERE/'source-dialogues.json').write_text(json.dumps({'projectId':document['id'],'revision':document['revision'],'dialogues':document['dialogues'],'quests':[dict(id=q['id'],name=q['name'],**{f:q.get(f,'') for f in ['offerText','progressText','completeText']}) for q in document['quests']]},ensure_ascii=False,indent=2),encoding='utf-8')
print(json.dumps({'uniqueLines':len(clips),'sourceBindings':sum(len(c['bindings']) for c in clips),'excludedNodes':len(excluded),'batches':len(batches),'estimatedBatchSeconds':round(sum(b['seconds'] for b in batches),1),'sourceRevision':document['revision']},ensure_ascii=False))
