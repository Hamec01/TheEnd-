import type {Entity,Item,Matrix2D} from '@/domain/types';
import {tokenTemplate,tokenClips} from '@/data/chibiTokenPack';
import type {MouthPose} from '@/data/chibiMouths';
import {evaluateExportScene} from './exportFrames';
import {inverse,multiply,worldBoneToMatrix,transformAABB} from './matrixUtils';
import {createSvgAssetRegistry,visualSvg} from './visualRenderer';
import type {VisualResources} from './visualContent';
import type {tokenExpressionAt} from './chibiFace';

const states:Record<string,MouthPose[]>={neutral:['rest','m','a','e','o','f'],happy:['rest','e'],angry:['clench','shout'],sad:['rest'],surprised:['surprise','gasp'],pain:['clench','pain'],disgust:['m','disgust']};
export const RIG_MOUTH_STATES=Object.entries(states).flatMap(([emotion,poses])=>poses.map(pose=>({key:emotion+':'+pose,emotion,pose})));
export const rigFaceFrameKey=(expression:ReturnType<typeof tokenExpressionAt>)=>expression.dead||expression.blink<.5?'blink':expression.emotion+':'+expression.mouthPose;
export interface RigMouthCell {rect:number[];local:number[];size:number[]}

/** Small mouth cels in head-bone space. Higher native head layers become alpha masks, preserving beard/hair/helmet occlusion. */
export function buildRigMouthSheet(original:Entity,hats:string[],items:Item[],resources:VisualResources){
 const skin=Number(original.templateId.split('_').at(-1)),template=tokenTemplate(skin),clips=tokenClips(template.id),idle=clips.find(c=>c.name==='idle')!;
 const registry=createSvgAssetRegistry('rig-mouths-'+original.id),cellW=128,cellH=96,columns=RIG_MOUTH_STATES.length;
 const frames:Record<string,RigMouthCell>={},art:string[]=[];
 const headSlots=new Set(template.slots.filter(s=>s.boneId==='head').map(s=>s.id));
 for(const [row,hat] of hats.entries())for(const [col,state] of RIG_MOUTH_STATES.entries()){
  const entity=structuredClone(original);
  entity.appearance={...entity.appearance!,view:'right',tokenFace:{...entity.appearance?.tokenFace,emotion:state.emotion as never,blink:false,mouthMotion:true,mouthPose:state.pose}};
  entity.slots=entity.slots.map(s=>s.slotId==='token_headgear'?{...s,itemId:hat?'token_item_'+hat:null}:s);
  const scene=evaluateExportScene(entity,template,clips,items,[],{key:'mouth-bake',clip:idle,frame:0,timeMs:0},undefined,resources);
  const mouth=scene.visuals.find(v=>v.slotId==='token_mouth');if(!mouth)continue;
  const head=inverse(worldBoneToMatrix(scene.skeleton.bones.get('head')!));
  const local=(v:typeof mouth)=>({...v,worldMatrix:multiply(head,v.worldMatrix) as Matrix2D,occlusionMasks:v.occlusionMasks?.map(mask=>({...mask,worldMatrix:multiply(head,mask.worldMatrix) as Matrix2D}))});
  const placed=local(mouth);
  const occluders=scene.visuals.filter(v=>v!==mouth&&v.zIndex>mouth.zIndex&&(v.boneId==='head'||v.slotId&&headSlots.has(v.slotId))).map(local);
  placed.occlusionMasks=[...(placed.occlusionMasks??[]),...occluders];
  const bounds=transformAABB(placed.worldMatrix,placed.localBounds),x=bounds.minX-2,y=bounds.minY-2,w=bounds.maxX-bounds.minX+4,h=bounds.maxY-bounds.minY+4;
  const cx=col*cellW,cy=row*cellH;
  art.push(`<svg x="${cx}" y="${cy}" width="${cellW}" height="${cellH}" viewBox="${x} ${y} ${w} ${h}" preserveAspectRatio="none">${visualSvg(placed,3,registry)}</svg>`);
  frames[hat+'/'+state.key]={rect:[cx,cy,cellW,cellH],local:[1,0,0,1,x,y],size:[w,h]};
 }
 const legacy:Record<string,string>={neutral:'neutral:rest',happy:'happy:rest',angry:'angry:clench',sad:'sad:rest',surprised:'surprised:surprise',pain:'pain:pain',disgust:'disgust:disgust',blink:'neutral:rest'};
 for(const hat of hats)for(const [key,state] of Object.entries(legacy))if(frames[hat+'/'+state])frames[hat+'/'+key]=frames[hat+'/'+state];
 const width=columns*cellW,height=Math.max(1,hats.length)*cellH;
 return {frames,width,height,svg:`<svg xmlns="http://www.w3.org/2000/svg" width="${width}" height="${height}">${registry.definitions()}${art.join('')}</svg>`};
}
