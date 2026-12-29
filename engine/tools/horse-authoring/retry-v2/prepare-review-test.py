from pathlib import Path
composer=Path('E:/vectoreditor/artifacts/asset-composer')
p=(composer/'tests/horsePrototype.test.ts').read_text('utf-8')
p=p.replace('chibiHorsePrototype','chibiHorseRetry').replace('horsePrototype','horseRetry').replace('D:/TheEnd','C:/theend').replace('horse-prototype','horse-retry-v2').replace('HORSE_REVIEW','HORSE_RETRY_REVIEW')
p=p.replace("'public/asset-packs/horse-rig-v1/parts'","'public/asset-packs/horse-rig-v1/prototypes/bay-v2/parts'")
p=p.replace('toBeCloseTo(47,6)',"toBeCloseTo(kind==='front'?47:37,6)").replace("kind==='front'?40:43","kind==='front'?40:36")
p=p.replace('const camera={x:-220,y:-370,size:440}','const camera={x:-210,y:-330,size:420}')
(composer/'tests/horseRetry.test.ts').write_text(p,'utf-8')
