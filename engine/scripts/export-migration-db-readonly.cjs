// No Nest initialization, migrations, seed or DDL. A read-only transaction only.
const fs = require('node:fs');
const path = require('node:path');
const { PrismaClient } = require('@prisma/client');
const root = path.resolve(__dirname, '../..');
async function main() {
  const env = { ...process.env };
  for (const name of ['.env', '.env.local']) {
    const file = path.join(root, 'apps/backend', name);
    if (!fs.existsSync(file)) continue;
    for (const line of fs.readFileSync(file, 'utf8').split(/\r?\n/)) {
      if (!line.trim() || line.trim().startsWith('#')) continue;
      const i = line.indexOf('='); if (i < 1) continue;
      const key = line.slice(0, i).trim();
      if (env[key] === undefined) env[key] = line.slice(i + 1).trim().replace(/^(["'])(.*)\1$/, '$2');
    }
  }
  const output = path.join(root, 'engine/output/migration-db-readonly');
  fs.mkdirSync(output, { recursive: true });
  if (!env.DATABASE_URL) { fs.writeFileSync(path.join(output, 'status.json'), JSON.stringify({ status: 'not-configured' })); return; }
  const url = new URL(env.DATABASE_URL);
  url.searchParams.set('connect_timeout', '3'); url.searchParams.set('pool_timeout', '3');
  const db = new PrismaClient({ datasources: { db: { url: url.href } }, log: [] });
  try {
    const data = await db.$transaction(async tx => {
      await tx.$executeRawUnsafe('SET TRANSACTION READ ONLY');
      const tables = await tx.$queryRawUnsafe("SELECT tablename FROM pg_tables WHERE schemaname = 'public'");
      const result = {};
      for (const table of ['ContentStore', 'Character', 'CharacterInventoryItem', 'CharacterEquipment', 'CharacterItemInstance', 'CharacterSkill', 'CharacterSkillLoadout']) {
        if (tables.some(t => t.tablename === table)) result[table] = await tx.$queryRawUnsafe('SELECT * FROM "' + table + '"');
        else result[table] = { status: 'table-absent' };
      }
      return result;
    }, { maxWait: 5000, timeout: 15000 });
    fs.writeFileSync(path.join(output, 'export.json'), JSON.stringify(data, (_, v) => typeof v === 'bigint' ? v.toString() : v, 2));
    fs.writeFileSync(path.join(output, 'status.json'), JSON.stringify({ status: 'exported', method: 'SET TRANSACTION READ ONLY; SELECT only', counts: Object.fromEntries(Object.entries(data).map(([k,v]) => [k, Array.isArray(v) ? v.length : v.status])) }, null, 2));
  } catch (e) {
    // Record a classification, never the driver message or connection string.
    const message = String(e.message || '');
    const reason = /can't reach database server|could not connect|connection refused|connect.*timed out/i.test(message) ? 'connection-unreachable'
      : /authentication failed|password authentication|credentials/i.test(message) ? 'authentication-failed'
      : /does not exist/i.test(message) ? 'database-or-resource-missing'
      : /query engine|engine.*not found|could not locate/i.test(message) ? 'prisma-engine-initialization'
      : /environment variable not found/i.test(message) ? 'missing-environment-variable'
      : /certificate|TLS|SSL/i.test(message) ? 'tls-error' : 'unclassified-initialization-error';
    fs.writeFileSync(path.join(output, 'status.json'), JSON.stringify({ status: 'not-read', errorCode: e.errorCode || e.code || e.name, reason, data: 'not-read; not-empty' }, null, 2));
  } finally { await db.$disconnect(); }
  console.log(fs.readFileSync(path.join(output, 'status.json'), 'utf8'));
}
main().catch(() => { console.error('Read-only DB export failed; no credentials logged.'); process.exitCode = 1; });
