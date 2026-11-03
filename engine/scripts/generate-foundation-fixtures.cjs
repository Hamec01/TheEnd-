// JS serialization of the actual generated TypeScript contract is exercised in vitest.
// This wire fixture is consumed and reserialized by C#, then checked by TS.
const fs = require('node:fs');
const path = require('node:path');
const command = { protocolVersion: 1, commandId: 'cmd-fixture', projectId: 'project-fixture', expectedRevision: 0,
  type: 'editor.batch', operations: [{ type: 'project.rename', name: 'Деревня у реки', width: null, depth: null, assetId: null }] };
const dir = path.join(__dirname, '../tests/fixtures');
fs.mkdirSync(dir, { recursive: true });
fs.writeFileSync(path.join(dir, 'foundation-command.json'), JSON.stringify(command));
console.log('Foundation wire fixture written.');
