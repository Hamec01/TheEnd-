import models from '../../public/asset-packs/chibi-tokens-v1/mouths-v1.json';
import type { VisualContent } from '@/domain/types';

export const PAINTED_MOUTHS=models;
export const MOUTH_POSES=['rest','m','a','e','o','f','clench','shout','surprise','gasp','pain','disgust'] as const;
export type MouthPose=typeof MOUTH_POSES[number];
export const MOUTH_POSE_LABELS:Record<MouthPose,string>={rest:'Покой',m:'М / Б / П',a:'А',e:'Э / И',o:'О / У',f:'Ф / В',clench:'Стиснутые зубы',shout:'Крик',surprise:'Удивление',gasp:'Изумление',pain:'Боль',disgust:'Неприязнь'};
export function defaultMouthId(sex?:string){return sex==='female'&&PAINTED_MOUTHS.some(m=>m.id==='mouth_female_thin')?'mouth_female_thin':'mouth_male_thin';}
export function paintedMouthContent(id:string,pose:MouthPose):VisualContent|undefined{
 const model=PAINTED_MOUTHS.find(m=>m.id===id);if(!model)return;
 const i=MOUTH_POSES.indexOf(pose),x=i%4*192,y=Math.floor(i/4)*128,w=model.width,h=model.height;
 return {kind:'composite',width:w,height:h,children:[{content:{kind:'raster',assetId:'token_atlas_'+model.atlas},matrix:[4,0,0,3,-x*w/192,-y*h/128],opacity:1}]};
}
export function animatedMouthPose(emotion:string,speaking:boolean,motion:boolean,timeMs:number,dead=false):MouthPose{
 if(dead)return 'rest';
 const pulse=Math.sin(Math.PI*timeMs/420)**2;
 if(emotion==='angry')return motion&&pulse>.55?'shout':'clench';
 if(emotion==='surprised')return motion&&pulse>.45?'gasp':'surprise';
 if(emotion==='pain')return motion&&pulse<.25?'clench':'pain';
 if(emotion==='disgust')return motion&&pulse<.18?'m':'disgust';
 if(speaking&&motion){const word:MouthPose[]=['m','a','e','o','m','f','e','a','o','m','rest','rest'];return word[Math.floor(Math.max(0,timeMs)/105)%word.length];}
 if(emotion==='happy')return motion&&pulse>.5?'e':'rest';
 return 'rest';
}
