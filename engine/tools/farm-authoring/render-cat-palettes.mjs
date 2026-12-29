import fs from 'node:fs';
import { createRequire } from 'node:module';
import { resolve, dirname } from 'node:path';
import { fileURLToPath } from 'node:url';
const composer=process.env.THEEND_ASSET_COMPOSER_ROOT || 'D:/asset-composer/artifacts/asset-composer';
const require=createRequire(resolve(composer,'package.json'));
const { Resvg }=require('@resvg/resvg-js');
const root=process.argv[2] ? resolve(process.argv[2]) : resolve(dirname(fileURLToPath(import.meta.url)),'../../art-reviews/cat-palette-variants');
const jobs=JSON.parse(fs.readFileSync(resolve(root,'jobs.json'),'utf8'));
for(const j of jobs){
  const png=new Resvg(fs.readFileSync(j.svg)).render().asPng();
  fs.writeFileSync(j.png,png);
}
console.log(`Rendered ${jobs.length} RIGHT colour-variant frames; packaging mirrors decoded RGBA pixels once`);
