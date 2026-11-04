"""Copies content that exists only on this computer into a new dated folder and verifies every file by SHA-256.
Usage: python backup-content.py <backup root> [--dry-run]
Never deletes or overwrites: an existing target folder is refused. Sources are only read."""
import hashlib, json, os, shutil, subprocess, sys, time
from pathlib import Path

sys.stdout.reconfigure(encoding='utf-8')
THEEND = Path(r'C:\theend')
COMPOSER = Path(r'E:\vectoreditor')
USER_DATA = Path(os.environ['LOCALAPPDATA']) / 'TheEnd'


def tree(root):
    return [p for p in root.rglob('*') if p.is_file()] if root.exists() else []


def uncommitted(repo):
    out = subprocess.run(['git', '-C', str(repo), '-c', 'core.quotepath=off', 'ls-files', '-z', '-m', '-o', '--exclude-standard'],
                         capture_output=True, check=True).stdout.decode('utf-8')
    return sorted({repo / name for name in out.split('\0') if name})


def sha256(path):
    digest = hashlib.sha256()
    with open(path, 'rb') as stream:
        while chunk := stream.read(1 << 20): digest.update(chunk)
    return digest.hexdigest()


def long_path(path):
    return Path('\\\\?\\' + str(path.resolve()))


def groups():
    return [
        ('worlds', USER_DATA / 'projects', tree(USER_DATA / 'projects')),
        ('editor-settings', USER_DATA, [p for p in (USER_DATA / 'editor-settings.json', USER_DATA / 'editor-layout-v1.xml') if p.exists()]),
        ('old-content', THEEND / 'apps/backend/data', tree(THEEND / 'apps/backend/data')),
        ('theend-uncommitted', THEEND, uncommitted(THEEND)),
        ('composer-uncommitted', COMPOSER, uncommitted(COMPOSER)),
    ]


def main():
    args = [a for a in sys.argv[1:] if a != '--dry-run']
    if len(args) != 1: raise SystemExit(__doc__)
    root = Path(args[0]); dry = '--dry-run' in sys.argv
    plan = []; total = 0; missing = []
    for name, base, files in groups():
        size = 0
        for path in files:
            if not path.is_file(): missing.append(str(path)); continue
            length = path.stat().st_size; size += length
            plan.append((name, base, path, length))
        total += size
        print(f'{name}: {sum(1 for p in plan if p[0] == name)} files, {size / 1024 ** 3:.2f} GB')
    print(f'total: {len(plan)} files, {total / 1024 ** 3:.2f} GB; listed but absent (deleted in git): {len(missing)}')
    anchor = root if root.exists() else Path(root.anchor)
    free = shutil.disk_usage(anchor).free
    print(f'free on target: {free / 1024 ** 3:.2f} GB')
    if free < total * 1.05: raise SystemExit('Not enough free space.')
    if dry: return 0

    target = root / time.strftime('%Y-%m-%d_%H%M%S')
    target.mkdir(parents=True, exist_ok=False)
    records = []; errors = []; done = 0; next_report = 0
    for name, base, path, length in plan:
        relative = path.relative_to(base)
        copy = target / name / relative
        try:
            long_path(copy).parent.mkdir(parents=True, exist_ok=True)
            source_hash = sha256(long_path(path))
            shutil.copy2(long_path(path), long_path(copy))
            if sha256(long_path(copy)) != source_hash: errors.append(f'hash mismatch: {path}')
            records.append({'group': name, 'source': str(path), 'copy': str(Path(name) / relative), 'bytes': length, 'sha256': source_hash})
        except OSError as error:
            errors.append(f'{path}: {error}')
        done += length
        if done >= next_report:
            print(f'{done / 1024 ** 3:.2f} / {total / 1024 ** 3:.2f} GB', flush=True); next_report = done + 256 * 1024 ** 2
    manifest = {'created': time.strftime('%Y-%m-%dT%H:%M:%S'), 'files': len(records), 'bytes': sum(r['bytes'] for r in records),
                'absent': missing, 'errors': errors, 'records': records}
    (target / 'manifest.json').write_text(json.dumps(manifest, ensure_ascii=False, indent=1), encoding='utf-8')
    print(f'{target}: {len(records)} files, {manifest["bytes"] / 1024 ** 3:.2f} GB, {len(errors)} errors')
    for error in errors[:20]: print('ERROR', error)
    return 1 if errors else 0


if __name__ == '__main__':
    sys.exit(main())
