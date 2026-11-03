"""MIG-001: read-only inventory; writes only to a new audit directory.

Does not start services, call content initialization, or export credentials.
"""
import hashlib
import json
import os
from pathlib import Path
import subprocess
from datetime import datetime, timezone
from urllib.request import urlopen
from urllib.error import URLError

ROOT = Path(__file__).resolve().parents[2]
def git(*args):
    return subprocess.check_output(['git', '-C', str(ROOT), *args])

def digest(path):
    h = hashlib.sha256()
    with path.open('rb') as f:
        for chunk in iter(lambda: f.read(1024 * 1024), b''):
            h.update(chunk)
    return h.hexdigest()

def env_file(path):
    result = {}
    if path.exists():
        for line in path.read_text(encoding='utf-8-sig').splitlines():
            if '=' in line and not line.lstrip().startswith('#'):
                k, v = line.split('=', 1)
                result[k.strip()] = v.strip().strip('\"\'')
    return result

def main():
    stamp = datetime.now(timezone.utc).strftime('%Y%m%dT%H%M%SZ')
    out = ROOT / 'engine/migration/audit' / ('MIG-001-' + stamp)
    status = git('status', '--porcelain=v1', '-z', '--untracked-files=all')
    changed = git('diff', '--name-only', '-z', 'HEAD').decode('utf-8').split('\0')
    untracked = git('ls-files', '--others', '--exclude-standard', '-z').decode('utf-8').split('\0')
    records = []
    for name in sorted(set(changed + untracked) - {''}):
        if name.startswith('engine/migration/audit/'):
            continue
        p = ROOT / name
        # Never hash or copy environment files or private keys into the inventory.
        if p.name.startswith('.env') or p.suffix.lower() in {'.pem', '.key'}:
            records.append({'path': name, 'status': 'sensitive-excluded'})
            continue
        row = {'path': name, 'exists': p.is_file()}
        if p.is_file():
            row.update(bytes=p.stat().st_size, sha256=digest(p))
        records.append(row)
    env = dict(os.environ)
    for name in ['.env', '.env.local']:
        for k, v in env_file(ROOT / 'apps/backend' / name).items():
            env.setdefault(k, v)
    mode = (env.get('CONTENT_STORAGE_MODE') or env.get('CONTENT_STORAGE', '')).lower()
    inferred = ('file' if mode in {'file', 'json'} else 'postgres' if mode in {'postgres', 'database'}
                or env.get('APP_ENV') == 'production' or env.get('NODE_ENV') == 'production'
                or env.get('DATABASE_URL') else 'file')
    probes = []
    for url in ['http://localhost:3000/api/health', 'http://localhost:3001/api/health',
                'http://localhost:5173/', 'http://127.0.0.1:5387/health']:
        try:
            with urlopen(url, timeout=3) as response:
                probes.append({'url': url, 'httpStatus': response.status})
        except (URLError, TimeoutError, OSError):
            probes.append({'url': url, 'status': 'unavailable'})
    backend = ROOT / 'apps/backend'
    data_dir = Path(env.get('CONTENT_DATA_DIR') or 'data')
    if not data_dir.is_absolute():
        data_dir = backend / data_dir
    content_path = Path(env['CONTENT_DB_PATH']) if env.get('CONTENT_DB_PATH') else data_dir / (env.get('CONTENT_DATA_FILE') or 'theend_content.local.json')
    if not content_path.is_absolute():
        content_path = backend / content_path
    content = json.loads(content_path.read_text(encoding='utf-8-sig'))
    content = content.get('content', content)
    counts = {k: len(v) for k, v in content.items() if isinstance(v, list)}
    counts.update({'worldMap.' + k: len(v) for k, v in content.get('worldMap', {}).items() if isinstance(v, list)})
    manifest = {
        'ticket': 'MIG-001', 'capturedAtUtc': stamp, 'root': str(ROOT),
        'head': git('rev-parse', 'HEAD').decode().strip(),
        'branch': git('branch', '--show-current').decode().strip(),
        'files': records, 'contentCounts': counts,
        'contentFile': {'path': str(content_path), 'sha256': digest(content_path)},
        'storage': {'configuredMode': mode or '(implicit)', 'inferredModeForNewLaunch': inferred,
                    'databaseUrlPresent': bool(env.get('DATABASE_URL')),
                    'runningProcessEnvironment': 'not-inspected',
                    'customContentPathConfigured': any(env.get(k) for k in ['CONTENT_DB_PATH', 'CONTENT_DATA_DIR', 'CONTENT_DATA_FILE'])},
        'probes': probes,
        'unreadSources': ['browser localStorage: mining, branches, character/runtime, editor preferences',
                          'postgres ContentStore and runtime tables; no direct DB query',
                          'API content snapshot: intentionally not called because initialization can persist data'],
        'scope': 'Inventory only. Not a backup, restore rehearsal, gameplay acceptance, or completed R00.'
    }
    out.mkdir(parents=True, exist_ok=False)
    (out / 'manifest.json').write_text(json.dumps(manifest, ensure_ascii=False, indent=2), encoding='utf-8')
    (out / 'git-status.z').write_bytes(status)
    print(json.dumps({'audit': str(out), 'files': len(records), 'storage': manifest['storage'], 'probes': probes, 'counts': counts}, ensure_ascii=False))

if __name__ == '__main__':
    main()
