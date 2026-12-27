import type { AnimationClip, BoneTransform } from '@/domain/types';
import { BOW_PULL, RANGED_HAND_REST } from '@/lib/rangedAttachment';
const normal={tx:0,ty:0,rotation:0,scaleX:1,scaleY:1};
function make(name:string,label:string,durationMs:number,phases:number[],weapon:Partial<BoneTransform>[],hand:Partial<BoneTransform>[],loops=false):AnimationClip{
 return {id:'token__'+name,name,label,skeletonFamily:'chibi_token_v1',durationMs,fps:24,loops,
 layers:[{mask:'full_body',tracks:[{boneId:'token_weapon',keyframes:phases.map((f,i)=>({timeMs:f*durationMs,easing:'linear',transform:{...normal,...weapon[i]}}))},{boneId:'token_draw',keyframes:phases.map((f,i)=>({timeMs:f*durationMs,easing:'linear',transform:{...normal,...hand[i]}}))}]}],
 equipmentDepth:[{slotId:'token_main',keyframes:[{timeMs:0,slot:'EQUIPMENT_FRONT'}]},{slotId:'token_off',keyframes:[{timeMs:0,slot:'EQUIPMENT_FRONT'}]}],
 reviewMarkers:phases.map((f,i)=>({timeMs:f*durationMs,label:name==='crossbow_shoot_reload'?['Заряжен','Прицел','Выстрел','Отдача','Перезарядка','Натяжение','Болт на ложе','Готов'][i]:name==='longbow_shoot'?['Покой','Стрела','Полный натяг','Прицел','Спуск','Полёт','Возврат'][i]:name==='drum_play'?['Покой','Удар','Отскок','Удар','Отскок'][i]:['Покой','Подготовка','Накопление','Посыл','Затухание','Возврат'][i]}))};
}
const at=([x,y]:readonly [number,number])=>({tx:x,ty:y});
/** The free hand: waits by the body, takes the string, pulls it to the cheek, lets go and comes back. */
export function bowHand(nockX:number,nockY:number,rest:readonly [number,number]):[number,Partial<BoneTransform>][]{
 const nock={tx:nockX,ty:nockY},full={tx:nockX-BOW_PULL,ty:nockY};
 return [[0,at(rest)],[.18,nock],[.58,full],[.62,full],[.70,{tx:nockX-BOW_PULL-5,ty:nockY+2}],[.83,{tx:nockX-BOW_PULL-5,ty:nockY+6}],[1,at(rest)]];
}
const longHand=bowHand(-9.653225806451613,-36,RANGED_HAND_REST.longbow);
const stock=at(RANGED_HAND_REST.crossbow),string={tx:44,ty:-13.6},cocked={tx:10.1,ty:-13.6};
export const TOKEN_RANGED_ANIMATIONS:AnimationClip[]=[
 make('longbow_shoot','Длинный лук · натяжение и выстрел',1900,longHand.map(([f])=>f),
  [{},{tx:14},{tx:14},{tx:14},{tx:12},{tx:14},{}],longHand.map(([,p])=>p)),
 make('crossbow_shoot_reload','Арбалет · выстрел и перезарядка',2600,[0,.24,.30,.34,.44,.78,.90,1],
  [{},{},{tx:-3},{tx:-8,rotation:-3},{ty:8,rotation:12},{ty:8,rotation:12},{},{}],
  [stock,stock,stock,stock,string,cocked,cocked,stock]),
 make('drum_play','Бубен · ритм',1000,[0,.25,.5,.75,1],
  [{},{rotation:-4},{},{rotation:-4},{}],
  [{tx:-112,ty:5},{tx:-139,ty:5},{tx:-112,ty:5},{tx:-139,ty:5},{tx:-112,ty:5}],true),
 make('wand_cast','Жезл · посыл заклинания',1200,[0,.2,.4,.5,.7,1],
  [{},{tx:6,ty:-8,rotation:8},{tx:12,ty:-15,rotation:15},{tx:32,ty:-5,rotation:30},{tx:25,ty:-5,rotation:20},{}],
  Array.from({length:6},()=>({scaleX:0,scaleY:0}))),
 make('sickle_harvest','Серп · срезает траву',1500,[0,.2,.4,.55,.75,1],
  [{},{tx:25,rotation:20},{tx:60,rotation:90},{tx:65,ty:10,rotation:155},{tx:30,ty:15,rotation:80},{}],
  Array.from({length:6},()=>({scaleX:0,scaleY:0})),true),
];
