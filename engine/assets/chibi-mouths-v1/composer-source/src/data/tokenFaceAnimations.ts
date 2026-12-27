import type { AnimationClip } from '@/domain/types';
const make=(name:string,label:string,durationMs:number,loops:boolean,rot:number[],dy:number[]):AnimationClip=>({
 id:'token__'+name,name,label,skeletonFamily:'chibi_token_v1',durationMs,fps:24,loops,
 layers:[{mask:'full_body',tracks:[{boneId:'head',keyframes:rot.map((rotation,i)=>({timeMs:i*durationMs/(rot.length-1),easing:'ease_in_out',transform:{tx:0,ty:dy[i],rotation,scaleX:1,scaleY:1}}))}]}],
 reviewMarkers:name==='face_talk'?[0,105,210,315,420,525,735,945].map(timeMs=>({timeMs,label:`Речь ${timeMs} мс`})):[0,.2,.4,.6,.8,1].map((f,i)=>({timeMs:f*durationMs,label:['Покой','Начало','Выражение','Акцент','Затухание','Возврат'][i]})),
});
export const TOKEN_FACE_ANIMATIONS=[
 make('face_talk','Рот · разговор',2100,true,[0,1.8,-1.2,.8,0],[0,-.8,0,-.5,0]),
 make('face_angry','Рот · злость',1400,true,[0,-2.2,1.5,-1,0],[0,-1.2,-.4,0,0]),
 make('face_surprised','Рот · удивление',1600,false,[0,-5,-3,-1,0],[0,-4,-2,-1,0]),
 make('face_pain','Рот · боль',1000,false,[0,-6,-3,-1.5,0],[0,2.4,1.5,.5,0]),
 make('face_disgust','Рот · неприязнь',1800,true,[0,4,6,2,0],[0,.7,1.2,.3,0]),
];
