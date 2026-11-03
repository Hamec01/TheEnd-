// Isolated browser acceptance fixture. All writes stay in memory; no production API.
import http from 'node:http';
import fs from 'node:fs';
let content = JSON.parse(fs.readFileSync(new URL('../../apps/backend/data/theend_content.local.json', import.meta.url), 'utf8').replace(/^\uFEFF/, ''));
while (content.content && typeof content.content === 'object') content = content.content;
let mode = 'offline';
let worldMap = structuredClone(content.worldMap);
let putAttempts = 0;
let successfulWrites = 0;
const server = http.createServer(async (request, response) => {
  const url = new URL(request.url, 'http://127.0.0.1:3009');
  const send = (status, value) => { response.writeHead(status, { 'Content-Type': 'application/json; charset=utf-8' }); response.end(JSON.stringify(value)); };
  if (url.pathname === '/__test/state') return send(200, { mode, putAttempts, successfulWrites, zones: worldMap.zones.length, regions: worldMap.regions.length });
  if (url.pathname === '/__test/mode' && request.method === 'POST') { mode = url.searchParams.get('value') === 'ready' ? 'ready' : 'offline'; return send(200, { mode }); }
  if (url.pathname === '/api/content/world-map') {
    if (request.method === 'PUT') {
      ++putAttempts;
      if (mode !== 'ready') return send(503, { message: 'Fixture source offline' });
      let body = ''; for await (const chunk of request) body += chunk;
      worldMap = JSON.parse(body); ++successfulWrites;
      return send(200, worldMap);
    }
    return mode === 'ready' ? send(200, worldMap) : send(503, { message: 'Fixture source offline' });
  }
  if (url.pathname === '/api/content/snapshot') return send(200, { ...content, worldMap });
  if (url.pathname === '/api/content/autosave-status') return send(200, { enabled: false, intervalMs: 0, slotCount: 0, currentSlot: 0, files: [] });
  if (url.pathname.startsWith('/api/content/') && request.method === 'GET') return send(200, content[url.pathname.split('/').at(-1)] ?? []);
  if (url.pathname.startsWith('/api/world-simulation') && request.method === 'GET') return send(200, { sourceTick: 1, generatedAt: new Date().toISOString(), activeEntities: [] });
  send(404, { message: 'Fixture route not implemented' });
});
server.listen(3009, '127.0.0.1', () => console.log('In-memory editor source fixture: http://127.0.0.1:3009'));
