const fs = require('node:fs');
const path = require('node:path');
const crypto = require('node:crypto');
const from = path.resolve(process.argv[2] || 'E:/vectoreditor/artifacts/asset-composer/public/asset-packs');
const to = path.resolve(__dirname, '../assets');
const source = path.join(from, 'terrain-pack-v1');
const manifest = JSON.parse(fs.readFileSync(path.join(source, 'manifest.json'), 'utf8'));
if (manifest.schemaVersion !== 1) throw new Error('Unsupported terrain pack version');
const records = manifest.assets.map(a => {
  const atlas = manifest.atlases[a.atlas];
  return { id: a.id, name: a.name, role: a.group === 'relief' ? 'prop' : 'surface', file: 'terrain-pack-v1/' + atlas.file,
    imageWidth: atlas.width, imageHeight: atlas.height, sourceRect: a.sourceRect, pivot: a.pivot, worldWidth: 3,
    propKind: 'mountain', collisionRadius: .65, materialTileSpan: a.group === 'ground' ? 4 : 1 };
});
fs.mkdirSync(path.join(to, 'terrain-pack-v1'), { recursive: true });
const hashes = {};
function copy(file, relative) {
  const input = fs.readFileSync(file), destination = path.join(to, relative);
  fs.mkdirSync(path.dirname(destination), { recursive: true });
  // Existing changed bytes indicate a new art revision; never silently overwrite it.
  if (fs.existsSync(destination) && !fs.readFileSync(destination).equals(input)) throw new Error('Asset changed; create a versioned pack: ' + relative);
  fs.writeFileSync(destination, input);
  hashes[relative] = crypto.createHash('sha256').update(input).digest('hex');
}
for (const a of Object.values(manifest.atlases)) copy(path.join(source, a.file), 'terrain-pack-v1/' + a.file);
copy(path.join(source, 'manifest.json'), 'terrain-pack-v1/manifest.json');
const treeRoot = path.join(from, 'composer-trees-v1');
const trees = JSON.parse(fs.readFileSync(path.join(treeRoot, 'manifest.json'), 'utf8'));
for (const [key, tree] of Object.entries(trees)) {
  copy(path.join(treeRoot, tree.file), 'composer-trees-v1/' + tree.file);
  const crop = tree.frames.standing;
  records.push({ id: 'composer_tree_' + key, name: ({ oak: 'Дуб', pine: 'Сосна', birch: 'Берёза' })[key] || key, role: 'prop', file: 'composer-trees-v1/' + tree.file,
    imageWidth: tree.width, imageHeight: tree.height, sourceRect: crop, pivot: [crop[2] / 2, crop[3]], worldWidth: 2.6, propKind: 'tree', collisionRadius: .28 });
}
// The user's visual reference is the actual Planetki terrain, not a reimagining.
const planetkiRoot = path.resolve(process.argv[3] || 'E:/Planetki');
const baseRoot = path.join(planetkiRoot, 'Assets/terrain_atlas/base');
for (const file of fs.readdirSync(baseRoot).filter(name => name.endsWith('.png')).sort()) {
  const relative = 'planetki/terrain/base/' + file;
  copy(path.join(baseRoot, file), relative);
  const png = fs.readFileSync(path.join(baseRoot, file));
  const width = png.readUInt32BE(16), height = png.readUInt32BE(20);
  records.push({ id: 'planetki_terrain_' + file.slice(0, -4), name: 'Planetki · ' + file.slice(0, -4), role: 'surface', file: relative,
    imageWidth: width, imageHeight: height, sourceRect: [0, 0, width, height], pivot: [width / 2, height / 2], worldWidth: 1, materialTileSpan: 1,
    propKind: 'rock', collisionRadius: 0 });
}
// Keep the shipped brush pack in the catalog even if Composer has no local mirror.
for (const [pack, count] of [['nature-expansion-v1', 60], ['nature-brush-v2', 72]]) {
  const composerRoot = path.join(from, pack);
  const natureRoot = pack === 'nature-brush-v2' && !fs.existsSync(path.join(composerRoot, 'manifest.json'))
    ? path.join(to, pack) : composerRoot;
  const natureManifest = path.join(natureRoot, 'manifest.json');
  if (!fs.existsSync(natureManifest)) continue;
  const nature = JSON.parse(fs.readFileSync(natureManifest, 'utf8'));
  if (nature.schemaVersion !== 1 || nature.assets.length !== count) throw new Error('Incomplete nature pack: ' + pack);
  for (const a of nature.assets) {
    const bytes = fs.readFileSync(path.join(natureRoot, a.file));
    if (crypto.createHash('sha256').update(bytes).digest('hex') !== a.sha256) throw new Error('Nature checksum mismatch: ' + a.id);
    copy(path.join(natureRoot, a.file), pack + '/' + a.file);
    records.push({ id: a.id, name: a.name, role: 'prop', file: pack + '/' + a.file,
      imageWidth: a.imageWidth, imageHeight: a.imageHeight, sourceRect: a.sourceRect, pivot: a.pivot,
      worldWidth: a.worldWidth, propKind: a.propKind, collisionRadius: a.collisionRadius, materialTileSpan: 1 });
  }
  copy(natureManifest, pack + '/manifest.json');
}
const mountainPack = 'mountain-kit-v1';
const composerMountainRoot = path.join(from, mountainPack);
const mountainRoot = fs.existsSync(path.join(composerMountainRoot, 'manifest.json')) ? composerMountainRoot : path.join(to, mountainPack);
const mountainManifest = path.join(mountainRoot, 'manifest.json');
if (fs.existsSync(mountainManifest)) {
  const mountains = JSON.parse(fs.readFileSync(mountainManifest, 'utf8'));
  if (mountains.schemaVersion !== 1 || mountains.pixelsPerMetre !== 48) throw new Error('Unsupported mountain kit');
  for (const asset of mountains.assets) {
    const file = path.join(mountainRoot, asset.file);
    if (crypto.createHash('sha256').update(fs.readFileSync(file)).digest('hex') !== asset.sha256) throw new Error('Mountain checksum mismatch: ' + asset.id);
    const relative = mountainPack + '/' + asset.file;
    copy(file, relative);
    records.push({ id: asset.id, name: asset.name, role: asset.role === 'ground' ? 'surface' : 'prop', file: relative,
      imageWidth: asset.imageWidth, imageHeight: asset.imageHeight, sourceRect: asset.sourceRect, pivot: asset.pivot,
      worldWidth: asset.worldWidth, propKind: asset.propKind, collisionRadius: asset.collisionRadius, materialTileSpan: 1 });
  }
  copy(mountainManifest, mountainPack + '/manifest.json');
}
const ledgePack = 'ledge-kit-v1';
const composerLedgeRoot = path.join(from, ledgePack);
const ledgeRoot = fs.existsSync(path.join(composerLedgeRoot, 'manifest.json')) ? composerLedgeRoot : path.join(to, ledgePack);
const ledgeManifest = path.join(ledgeRoot, 'manifest.json');
if (fs.existsSync(ledgeManifest)) {
  const ledges = JSON.parse(fs.readFileSync(ledgeManifest, 'utf8'));
  if (ledges.schemaVersion !== 1 || ledges.pixelsPerMetre !== 48) throw new Error('Unsupported ledge kit');
  for (const asset of ledges.assets) {
    const file = path.join(ledgeRoot, asset.file);
    if (crypto.createHash('sha256').update(fs.readFileSync(file)).digest('hex') !== asset.sha256) throw new Error('Ledge checksum mismatch: ' + asset.id);
    const relative = ledgePack + '/' + asset.file;
    copy(file, relative);
    records.push({ id: asset.id, name: asset.name, role: 'prop', file: relative,
      imageWidth: asset.imageWidth, imageHeight: asset.imageHeight, sourceRect: asset.sourceRect, pivot: asset.pivot,
      worldWidth: asset.worldWidth, propKind: asset.propKind, collisionRadius: asset.collisionRadius, materialTileSpan: 1 });
  }
  copy(ledgeManifest, ledgePack + '/manifest.json');
}
const villageRoot = path.join(from, 'fantasy-village-v1');
if (fs.existsSync(path.join(villageRoot, 'manifest.json'))) {
  const village = JSON.parse(fs.readFileSync(path.join(villageRoot, 'manifest.json'), 'utf8'));
  if (village.schemaVersion !== 1 || village.assets.length !== 58) throw new Error('Incomplete fantasy village');
  for (const [file, hash] of Object.entries(village.files)) {
    const bytes = fs.readFileSync(path.join(villageRoot, file));
    if (crypto.createHash('sha256').update(bytes).digest('hex') !== hash) throw new Error('Village checksum mismatch: ' + file);
    copy(path.join(villageRoot, file), 'fantasy-village-v1/' + file);
  }
  copy(path.join(villageRoot, 'manifest.json'), 'fantasy-village-v1/manifest.json');
  for (const a of village.assets) records.push({ id:a.id,name:a.name,role:a.group==='roads'?'surface':'prop',
    file:'fantasy-village-v1/'+(a.catalogFile||a.file),imageWidth:a.catalogWidth||a.imageWidth,
    imageHeight:a.catalogHeight||a.imageHeight,sourceRect:a.catalogRect||a.sourceRect,pivot:a.catalogPivot||a.pivot,
    worldWidth:a.worldWidth,propKind:'rock',collisionRadius:a.collisionRadius,materialTileSpan:1 });
}
fs.writeFileSync(path.join(to, 'catalog.json'), JSON.stringify({ schemaVersion: 1, assets: records }, null, 2) + '\n');
fs.writeFileSync(path.join(to, 'sources.json'), JSON.stringify({ description: 'Unmodified Composer source PNGs with SHA256', hashes }, null, 2) + '\n');
console.log(`Synced ${records.length} visuals from Composer and Planetki without changing the originals.`);
