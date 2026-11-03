"""MIG-002 local source archive and independent restore/hash rehearsal.

No source deletion; excludes credentials and reproducible build/dependency directories.
"""
import hashlib
import json
import os
from pathlib import Path
from datetime import datetime, timezone
import zipfile
import sys

ROOT = Path(__file__).resolve().parents[2]
SKIP = {'.git', '.git_old', '.local', '.codex-logs', '.claude', '.agents', '.canvas', 'node_modules', 'bin', 'obj', '.tools', '__pycache__', '.cache', 'dist', '.vite', 'output'}
def native(path):
    return '\\\\?\\' + str(path.resolve()) if os.name == 'nt' else str(path)

def sha(path):
    h = hashlib.sha256()
    with open(native(path), 'rb') as f:
        for data in iter(lambda: f.read(1024 * 1024), b''): h.update(data)
    return h.hexdigest()

def main():
    stamp = datetime.now(timezone.utc).strftime('%Y%m%dT%H%M%SZ')
    output = ROOT / 'engine/output/migration-archives' / stamp
    output.mkdir(parents=True, exist_ok=False)
    supplement = '--supplement' in sys.argv
    directories = ['THE END Editor', 'sprite+engine', 'Sprite-engine', 'apps/frontend/src', 'engine/src', 'engine/scripts', 'engine/tests', 'engine/schemas', 'engine/migration', 'engine/output/migration-db-readonly'] if supplement else ['apps', 'packages', 'mini-games', 'Lore', 'Resurse', 'docs', 'engine/src', 'engine/tests', 'engine/examples', 'engine/assets', 'engine/scripts', 'engine/schemas', 'engine/migration', 'THE END Editor', 'sprite+engine', 'Sprite-engine']
    roots = [(ROOT / p, 'workspace/' + p) for p in directories]
    if not supplement: roots += [(Path('E:/vectoreditor') / p, 'composer-workspace/' + p) for p in ['artifacts/asset-composer', 'lib', 'docs', 'attached_assets', 'scripts']]
    records, excluded, missing = [], [], []
    archive = output / 'protected-source.zip'
    with zipfile.ZipFile(archive, 'x', compression=zipfile.ZIP_DEFLATED, compresslevel=1, allowZip64=True) as z:
        def add(p, name):
            if p.name.startswith('.env') or p.suffix.lower() in {'.pem', '.key', '.pfx'} or p.is_symlink():
                excluded.append(name); return
            before = sha(p)
            z.write(native(p), name)
            after = sha(p)
            if before != after: raise RuntimeError('Source changed while archiving: ' + name)
            records.append({'archivePath': name, 'source': str(p), 'bytes': os.stat(native(p)).st_size, 'sha256': before})
            if len(records) % 500 == 0: print('Archived ' + str(len(records)) + ' files', flush=True)
        for base, prefix in roots:
            if not base.exists(): missing.append(str(base)); continue
            for current, dirs, files in os.walk(base):
                dirs[:] = sorted(d for d in dirs if d not in SKIP and not Path(current, d).is_symlink())
                for name in sorted(files):
                    p = Path(current, name)
                    add(p, prefix + '/' + p.relative_to(base).as_posix())
        for p in sorted(ROOT.iterdir()):
            if p.is_file() and p.suffix.lower() in {'.md', '.json', '.docx', '.txt', '.bat', '.yaml'}:
                add(p, 'workspace/' + p.name)
        for base, prefix in [(ROOT / 'engine', 'workspace/engine'), (Path('E:/vectoreditor'), 'composer-workspace')]:
            if base.exists():
                for p in sorted(base.iterdir()):
                    if p.is_file() and (p.suffix.lower() in {'.md', '.json', '.slnx', '.props', '.yaml', '.ps1', '.cmd', '.bat'} or p.name in {'.gitignore', '.gitattributes'}):
                        add(p, prefix + '/' + p.name)
    print('Archive created; restoring and checking every entry.', flush=True)
    restore = output / 'restore-rehearsal'
    restore.mkdir()
    with zipfile.ZipFile(archive) as z:
        for entry in z.infolist():
            target = (restore / entry.filename).resolve()
            if not target.is_relative_to(restore.resolve()): raise RuntimeError('Unsafe zip path')
            z.extract(entry, native(restore))
    mismatches = [r['archivePath'] for r in records if sha(restore / r['archivePath']) != r['sha256']]
    report = {'ticket': 'MIG-002', 'createdAtUtc': stamp, 'archive': str(archive), 'archiveSha256': sha(archive),
              'entries': records, 'missingRoots': missing, 'excludedSensitivePaths': excluded,
              'excludedDirectoryNames': sorted(SKIP), 'restore': {'path': str(restore), 'checked': len(records), 'mismatches': mismatches},
              'unavailable': ['Other browser profiles/origins not covered by browser-*.json exports', 'Postgres content/runtime: see read-only export status',
                              'Gemstone-Miner missing gameplay sources: not reconstructed'],
              'gate': 'local source restore verified; full R00 gate incomplete until unavailable sources accounted for'}
    (output / 'manifest.json').write_text(json.dumps(report, ensure_ascii=False, indent=2), encoding='utf-8')
    print(json.dumps({'output': str(output), 'files': len(records), 'bytes': sum(r['bytes'] for r in records), 'mismatches': mismatches}))
    if mismatches: raise RuntimeError('Restore mismatch')

if __name__ == '__main__': main()
