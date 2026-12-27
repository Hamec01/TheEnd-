import type { ItemPart, VisualAsset } from '@/domain/types';
import type { AnimationContext } from './animationContext';

export type RangedKind = 'crossbow' | 'longbow' | 'shortbow';
export interface RangedMotion {
 kind: RangedKind;
 role: 'body' | 'string' | 'projectile' | 'support';
 width: number; height: number;
 clips: string[];
}
/** How far the string is pulled, in rig units. */
export const BOW_PULL=34;
/** Where the free hand waits, from the weapon bone: by the belly for a bow, under the fore-stock for a crossbow. */
export const RANGED_HAND_REST:Record<RangedKind,readonly [number,number]>={crossbow:[43,3],longbow:[-62,24],shortbow:[-62,24]};
/** The painted short bow is a little shorter than its box, so its string is tied lower. */
export const bowStringInset=(kind:RangedKind)=>kind==='shortbow'?7:3;
const clamp=(x:number)=>Math.max(0,Math.min(1,x));
const mix=(a:number,b:number,t:number)=>a+(b-a)*t;
const bowStringX=(m:RangedMotion)=>m.width*(m.kind==='shortbow'?.06:.025);
export function rangedPhase(m:RangedMotion,context?:AnimationContext){
 const active=!!context&&m.clips.includes(context.clip.name);
 const t=active?clamp(context!.timeMs/context!.clip.durationMs):0;
 if(m.kind==='crossbow'){
  const fire=.30,flightEnd=.43;
  const draw=!active||t<fire?1:t<.44?0:clamp((t-.44)/.34);
  const flying=active&&t>=fire&&t<flightEnd;
  return {active,t,draw,flying,loaded:!active||t<fire||t>=.9,flight:flying?(t-fire)/(flightEnd-fire):0,recoil:active&&t>=fire&&t<.39?Math.sin((t-fire)/.09*Math.PI):0};
 }
 const fire=.62,flightEnd=.83;
 const draw=active&&t>=.18&&t<fire?clamp((t-.18)/.40):0;
 const flying=active&&t>=fire&&t<flightEnd;
 return {active,t,draw,flying,loaded:active&&t>=.18&&t<fire,flight:flying?(t-fire)/(flightEnd-fire):0,recoil:active&&t>=fire&&t<.72?Math.sin((t-fire)/.10*Math.PI*4)*(1-(t-fire)/.10):0};
}
export function rangedAttachmentBounds(part:ItemPart,context?:AnimationContext){
 const m=part.rangedMotion!;
 const p=rangedPhase(m,context);
 if(m.role==='support'){const [x,y]=p.active?[0,0]:RANGED_HAND_REST[m.kind];return {minX:x-21,minY:y-21,maxX:x+21,maxY:y+21};}
 if(m.role==='body')return {minX:0,minY:0,maxX:m.width,maxY:m.height};
 if(m.role==='string')return {minX:-BOW_PULL-2,minY:0,maxX:m.width,maxY:m.height};
 if(!p.loaded&&!p.flying)return null;
 const x=m.kind==='crossbow'?(p.flying?(1100-145)*.065+p.flight*300:(1626.5-145)*.065+((1100-1626.5)*.065)*p.draw):bowStringX(m)-BOW_PULL*p.draw+p.recoil*1.6;
 const flightX=m.kind!=='crossbow'&&p.flying?bowStringX(m)+p.flight*300:x;
 const y=m.kind==='crossbow'?(755-380)*.065:m.height/2;
 return {minX:flightX-2,minY:y-7,maxX:flightX+(m.kind==='crossbow'?44:78),maxY:y+7};
}
/** Serializable attachment motion, shared by the canvas and every export path. */
export function rangedAttachmentSvg(svg:string,part:ItemPart,context:AnimationContext|undefined,assets:Record<string,VisualAsset>){
 const m=part.rangedMotion;if(!m)return svg;
 const p=rangedPhase(m,context);
 svg=svg.replace(/asset:([A-Za-z0-9_]+)/g,(_,id)=>assets[id]?.dataUri??'');
 const group=(id:string,transform:string,opacity=1)=>{
  svg=svg.replace(new RegExp('<g id="'+id+'"[^>]*>'),`<g id="${id}" transform="${transform}" opacity="${opacity}">`);
 };
 const path=(id:string,d:string)=>{svg=svg.replace(new RegExp('<path id="'+id+'"[^>]*>'),tag=>tag.replace(/ d="[^"]*"/,` d="${d}"`));};
 if(m.role==='support'){const [x,y]=p.active?[0,0]:RANGED_HAND_REST[m.kind];group('ranged-hand',`translate(${x} ${y})`);return svg;}
 if(m.kind==='crossbow'){
  const s=.065,tx=(x:number)=>(x-145)*s,ty=(y:number)=>(y-380)*s;
  const x=mix(tx(1626.5),tx(1100),p.draw),y=ty(755);
  const end=(px:number,py:number,cx:number,cy:number,angle:number)=>{const a=angle*p.draw*Math.PI/180;return [cx+(px-cx)*Math.cos(a)-(py-cy)*Math.sin(a),cy+(px-cx)*Math.sin(a)+(py-cy)*Math.cos(a)].join(' ');};
  const d=`M${end(tx(1618),ty(437),tx(1900),ty(735),-2.5)} L${x} ${y} L${end(tx(1640),ty(1270),tx(1900),ty(885),2.5)}`;
  for(const id of ['ranged-string-outline','ranged-string-rope','ranged-string-highlight'])path(id,d);
  group('ranged-wing-upper',`rotate(${-2.5*p.draw} ${tx(1900)} ${ty(735)})`);
  group('ranged-wing-lower',`rotate(${2.5*p.draw} ${tx(1900)} ${ty(885)})`);
  group('ranged-projectile',`translate(${p.flying?tx(1100)+p.flight*300:x} ${y})`,p.loaded||p.flying?1:0);
 }else{
  const x=bowStringX(m)-BOW_PULL*p.draw+p.recoil*1.6,y=m.height/2;
  const end=(u:number)=>.93*m.width+(u-.93)*m.width*(1-.12*p.draw);
  const inset=bowStringInset(m.kind),d=`M${end(.12)} ${inset} L${x} ${y} L${end(.10)} ${m.height-inset}`;
  for(const id of ['ranged-string-outline','ranged-string-rope','ranged-string-highlight'])path(id,d);
  group('ranged-bow-wood',`translate(${.93*m.width} 0) scale(${1-.12*p.draw} 1) translate(${- .93*m.width} 0)`);
  group('ranged-projectile',`translate(${p.flying?bowStringX(m)+p.flight*300:x} ${y})`,p.loaded||p.flying?1:0);
 }
 return svg;
}
