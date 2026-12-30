import {sharp,dest,read} from './atlas.mjs'
import fs from 'node:fs'
for(let name of process.argv.slice(2)){
let dir=name==='sources'?'sources/':dest+name+'/'
let files=name==='sources'?fs.readdirSync(dir).filter(f=>f.endsWith('.png')):read(dir+'manifest.json').assets.map(a=>a.file).filter(f=>name.startsWith('ledge-')?f.startsWith('redrock_'):name.startsWith('mountain-')?f.startsWith('sand_'):true)
let layers=[],w=148,h=104,n=7
for(let [i,f] of files.entries()){
 let left=i%n*w,top=Math.floor(i/n)*h
 let input=await sharp(dir+f).resize(w-6,h-20,{fit:'contain',background:'#00000000'}).png().toBuffer()
 layers.push({input,top,left},{top:top+h-17,left,input:Buffer.from('<svg xmlns="http://www.w3.org/2000/svg" width="146" height="17"><text x="3" y="12" font-family="Arial" font-size="11" fill="#ddd">'+f.slice(0,-4)+'</text></svg>')})
}
await sharp({create:{width:w*n,height:h*Math.ceil(files.length/n),channels:3,background:'#373335'}}).composite(layers).jpeg({quality:90}).toFile(name+'.jpg')
console.log(name,files.length)
}
