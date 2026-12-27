import type { Item, ItemPart } from '@/domain/types';
import { bowStringInset, type RangedKind, type RangedMotion } from '@/lib/rangedAttachment';

export const RANGED_MODELS:Record<string,RangedKind>={materials_crossbow:'crossbow',materials_long_bow:'longbow',weapons_0:'shortbow'};
export const RANGED_CLIPS:Record<RangedKind,string>={crossbow:'crossbow_shoot_reload',longbow:'longbow_shoot',shortbow:'bow_attack'};
const rope=(d:string)=>`<path id="ranged-string-outline" d="${d}" fill="none" stroke="#2c2118" stroke-width="1" stroke-linejoin="round"/><path id="ranged-string-rope" d="${d}" fill="none" stroke="#bcaa85" stroke-width=".55" stroke-linejoin="round"/><path id="ranged-string-highlight" d="${d}" fill="none" stroke="#e7dbc2" stroke-width=".18"/>`;
const bolt=(length:number)=>`<g id="ranged-projectile" transform="translate(0 0)" opacity="0"><image href="asset:token_atlas_ranged_bolt" x="-1" y="-${length*56/256/2}" width="${length}" height="${length*56/256}"/></g>`;
const arrow='<g id="ranged-projectile" transform="translate(0 0)" opacity="0"><g transform="rotate(90)"><image href="asset:token_atlas_ranged_arrow" x="-8.85" y="-78.4" width="17.7" height="80"/></g></g>';
export function rangedParts(item:Item,m:{id:string;width:number;height:number;x:number;y:number}):ItemPart[]|undefined{
 const kind=RANGED_MODELS[m.id];if(!kind)return;
 const clips=kind==='shortbow'?['bow_attack','bow_aim_shoot','full_draw_shot']: [RANGED_CLIPS[kind]];
 const width=kind==='crossbow'?132:m.width,height=kind==='crossbow'?65:m.height;
 const motion={kind,width,height,clips};
 const make=(role:RangedMotion['role'],body:string,z:number):ItemPart=>({id:'ranged-'+role,boneId:'token_weapon',svgData:`<svg xmlns="http://www.w3.org/2000/svg" width="420" height="280" viewBox="0 0 420 280">${body}</svg>`,metrics:{viewBoxX:0,viewBoxY:0,viewBoxWidth:420,viewBoxHeight:280,visualMinX:0,visualMinY:0,visualWidth:420,visualHeight:280},pivot:{x:0,y:0,preset:'custom'},localTransform:{x:m.x-width/2,y:m.y-height/2,rotation:0,scaleX:1,scaleY:1},coordinateMode:'bone_local',zOffset:z,rangedMotion:{...motion,role}});
 let body:string,string:string;
 if(kind==='crossbow'){
  const image='<image href="asset:token_atlas_ranged_crossbow_source" width="2304" height="1728"/>';
  const stock='M148 863 Q157 774 237 763 L545 759 Q594 769 645 799 L720 782 L840 726 Q883 710 994 717 L1058 708 L1107 733 L1229 733 Q1255 691 1277 735 L1974 719 Q2005 726 2005 758 L2070 755 Q2117 771 2146 881 Q2167 961 2098 969 L2001 943 L1969 989 L1902 1001 L1800 977 L1673 1005 L1424 999 L1260 1002 Q1232 1115 1085 1108 L1017 1258 Q977 1329 911 1294 L842 1280 Q781 1262 800 1194 L862 1021 L770 1012 L691 1064 Q623 1094 553 1073 L270 1160 Q216 1164 204 1109 Z';
  const upper='M1579 454 L1580 401 Q1583 368 1625 384 L1660 432 Q1692 451 1703 468 Q1870 537 1943 704 L1973 732 L1874 735 Q1865 693 1814 649 Q1710 591 1657 537 L1600 478 Z';
  const lower='M1900 841 Q1975 821 1982 880 Q1963 1070 1780 1210 L1697 1272 L1668 1342 L1620 1351 L1606 1292 L1661 1254 Q1835 1112 1877 965 L1862 914 Z';
  body=`<defs><clipPath id="xb-stock"><path fill-rule="evenodd" d="${stock} M1106 977 L1224 977 L1200 1048 L1148 1069 L1099 1050 Z M2010 789 L2083 821 L2107 909 L2010 888 Z"/></clipPath><clipPath id="xb-upper"><path d="${upper}"/></clipPath><clipPath id="xb-lower"><path d="${lower}"/></clipPath><clipPath id="xb-string-patch"><path d="M1097 768 L1305 959 L1289 976 L1080 784 Z"/></clipPath></defs><g transform="scale(.065) translate(-145 -380)"><g clip-path="url(#xb-stock)">${image}<g clip-path="url(#xb-string-patch)"><g transform="translate(0 -22)">${image}</g></g></g></g><g id="ranged-wing-upper" transform="translate(0 0)"><g transform="scale(.065) translate(-145 -380)" clip-path="url(#xb-upper)">${image}</g></g><g id="ranged-wing-lower" transform="translate(0 0)"><g transform="scale(.065) translate(-145 -380)" clip-path="url(#xb-lower)">${image}</g></g>`;
  string=rope('M95.7 3.7 L62.1 24.4 L97.2 57.8');
 }else{
  const uri=kind==='longbow'?'asset:token_atlas_materials_long_bow':'asset:token_atlas_ranged_shortbow_source';
  // Keep the painted limbs and end bindings. The original baked straight string is outside the clip.
  const wood=kind==='longbow'?`<svg width="${width}" height="${height}" viewBox="4 4 40 248" preserveAspectRatio="none"><image href="${uri}" width="48" height="256"/></svg>`:`<image href="${uri}" width="${width}" height="${height}"/>`;
  body=`<defs><clipPath id="bow-wood"><rect x="${width*.16}" y="0" width="${width}" height="${height}"/><rect x="0" y="0" width="${width}" height="${height*.035}"/><rect x="0" y="${height*.965}" width="${width}" height="${height*.035}"/></clipPath></defs><g id="ranged-bow-wood" transform="translate(0 0)"><g clip-path="url(#bow-wood)">${wood}</g></g>`;
  const inset=bowStringInset(kind);
  string=rope(`M${.12*width} ${inset} L${.025*width} ${height/2} L${.1*width} ${height-inset}`);
 }
 item.tags.push('ranged-motion');
 body=body.replaceAll('fill-rule="evenodd"','fill-rule="evenodd" clip-rule="evenodd"');
 // The painted wrist points up; turning the hand lays the forearm back towards the body and the fingers round the grip.
 const [gripX,gripY]=kind==='crossbow'?[m.x-12,m.y+16]:[m.x+.43*width,m.y];
 const hand=(angle:number)=>`<g id="ranged-hand" transform="translate(0 0)"><g transform="rotate(${angle}) translate(-14.26 -18.4)"><image href="asset:token_atlas_ranged_hand_grip" width="29.44" height="29.44"/></g></g>`;
 const grip=make('body','',6),angle=kind==='crossbow'?-115:-95,turn=angle*Math.PI/180;
 delete grip.rangedMotion;
 Object.assign(grip,{id:'ranged-grip-hand',content:{kind:'raster',assetId:'token_atlas_ranged_hand_grip'},svgData:undefined,metrics:{viewBoxX:0,viewBoxY:0,viewBoxWidth:128,viewBoxHeight:128,visualMinX:0,visualMinY:0,visualWidth:128,visualHeight:128},pivot:{x:0,y:0,preset:'custom'},localTransform:{x:gripX-14.26*Math.cos(turn)+18.4*Math.sin(turn),y:gripY-14.26*Math.sin(turn)-18.4*Math.cos(turn),rotation:angle,scaleX:.23,scaleY:.23}});
 const support=make('support',hand(kind==='crossbow'?-110:-80),7);
 support.boneId='token_draw';support.localTransform={x:0,y:0,rotation:0,scaleX:1,scaleY:1};
 return [make('body',body,0),make('string',string,3),make('projectile',kind==='crossbow'?bolt(44):arrow,5),grip,support];
}
