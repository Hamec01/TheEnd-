const fs=require('fs'),{spawnSync}=require('child_process');
const task=JSON.parse(fs.readFileSync(process.argv[2],'utf8').replace(/^\uFEFF/,''));
function ff(...a){const r=spawnSync('ffmpeg',['-hide_banner','-threads','2',...a],{windowsHide:true,encoding:'utf8'});if(r.status!==0)throw Error(r.stderr);return r.stderr}
function box(f,t){return ff('-i',f,'-vf','alphaextract,bbox=min_val='+t,'-f','null','-').match(/crop=(\d+):(\d+):(\d+):(\d+)/).slice(1).map(Number)}
const [sw,sh,sx,sy]=box(task.ref,40),[w,h,x,y]=box(task.file,40);
const base='D:/asset-composer/artifacts/asset-composer/public/asset-packs/chibi-hands-v1/';
const out=base+task.pose+'_cloth_right.png';
ff('-n','-i',task.file,'-vf',`crop=${w}:${h}:${x}:${y},format=rgba,lut=a=if(lt(val\\,40)\\,0\\,val),scale=${sw}:${sh}:flags=lanczos,pad=128:128:${sx}:${sy}:color=black@0`,'-frames:v','1','-update','1',out);
ff('-n','-i',out,'-vf','hflip','-frames:v','1','-update','1',base+task.pose+'_cloth_left.png');
for(const side of ['right','left'])fs.copyFileSync(base+task.pose+'_cloth_'+side+'.png','D:/TheEnd/engine/assets/chibi-hands-v1/'+task.pose+'_cloth_'+side+'.png');
console.log(task.pose,'registered at original bbox',sw,sh,sx,sy);
