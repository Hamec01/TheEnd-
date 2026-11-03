// Executes original TS modules without modifying the browser game or its build.
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const crypto = require('node:crypto');
const { createRequire } = require('node:module');
const root = path.resolve(__dirname, '../..');
const ts = createRequire(path.join(root, 'apps/frontend/package.json'))('typescript');
const inputs = {};
function original(relative) {
  const text = fs.readFileSync(path.join(root, relative), 'utf8');
  inputs[relative] = crypto.createHash('sha256').update(text).digest('hex');
  const source = ts.transpileModule(text, { compilerOptions: { target: ts.ScriptTarget.ES2022, module: ts.ModuleKind.CommonJS } }).outputText;
  const module = { exports: {} };
  vm.runInNewContext(source, { module, exports: module.exports, require() { throw new Error('Parity source unexpectedly imported a runtime dependency'); } }, { filename: relative });
  return module.exports;
}
const player = original('apps/frontend/src/worldmap/regionPaintSystem.ts');
const { WorldRegionPathAdapter } = original('apps/backend/src/worldsim/world-region-path.adapter.ts');
const types = ['walkable', 'blocked', 'water', 'swamp', 'sand', 'road', 'danger', 'trigger'];
const policies = types.map(type => {
  const npc = new WorldRegionPathAdapter({ regions: [{ id: type, name: type, type, cells: [{ x: 0, y: 0 }] }], zones: [] });
  return { type, playerPassable: !player.isBlockedRegionType(type), speed: player.getRegionMoveSpeedMultiplier(type), stamina: player.getRegionStaminaCostMultiplier(type), npcPassable: npc.isPassable({ x: 0, y: 0 }), pathCost: npc.getMoveMultiplier({ x: 0, y: 0 }) };
});
const regions = [
  { id: 'legacy-road', name: '256 default', type: 'road', cells: [{ x: 12, y: 18 }, { x: 0, y: 0 }, { x: 255, y: 255 }] },
  { id: 'modern-water', name: '1024 water', type: 'water', gridSize: 1024, cells: [{ x: 49, y: 73 }, { x: 1023, y: 1023 }] },
  { id: 'overlap', name: 'last wins', type: 'swamp', gridSize: 1024, cells: [{ x: 49, y: 73 }] },
  { id: 'downsample', name: '2048', type: 'sand', gridSize: 2048, cells: [{ x: 700, y: 600 }] },
];
const cellMap = player.getPaintedRegionCellMap(regions);
const points = [[0, 0], [1, 1], [-.1, 1.1], [49.5 / 1024, 73.5 / 1024], [48.5 / 1024, 72.5 / 1024], [350.5 / 1024, 300.5 / 1024]];
for (let y = 69; y < 79; y++) for (let x = 45; x < 56; x++) points.push([(x + .5) / 1024, (y + .5) / 1024]);
const samples = points.map(point => {
  const cell = player.mapPointToRegionCell(point);
  return { x: point[0], z: point[1], type: cellMap.get(player.regionCellKey(cell))?.regionType ?? 'automatic' };
});
const target = path.join(root, 'engine/tests/fixtures/navigation.json');
fs.mkdirSync(path.dirname(target), { recursive: true });
fs.writeFileSync(target, JSON.stringify({ sourceHashes: inputs, policies, regions, samples }, null, 2) + '\n');
console.log(`Original TS fixtures: ${policies.length} profiles, ${samples.length} spatial samples.`);
