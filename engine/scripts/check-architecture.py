"""Module boundary check (ADR-002, ADR-003). Usage: python check-architecture.py [engine root]"""
import re, sys
from pathlib import Path

ROOT = Path(sys.argv[1]).resolve() if len(sys.argv) > 1 else Path(__file__).resolve().parents[1]
ALLOWED = {
    'TheEnd.Contracts': set(),
    'TheEnd.Runtime': {'TheEnd.Contracts'},
    'TheEnd.EditorBridge': {'TheEnd.Runtime'},
    'TheEnd.EditorHost': {'TheEnd.EditorBridge'},
    'TheEnd.WorldLab': {'TheEnd.Runtime'},
    'TheEnd.Tools': {'TheEnd.Runtime'},
    'TheEnd.Checks': {'TheEnd.Runtime'},
}
CORE = ('TheEnd.Contracts', 'TheEnd.Runtime')
UI_CODE = re.compile(r'\b(System\.Windows|Microsoft\.Xna|MonoGame|AvalonDock|WebView2|PresentationFramework)\b')
UI_PROJECT = re.compile(r'UseWPF|UseWindowsForms|MonoGame|AvalonDock|WebView2|net\d+\.\d+-windows')
BENCH_EXECUTORS = re.compile(r'\b(VillageSession|WorldRuntime|WorldRules|VillageEndpoints)\b')
errors = []


def sources(directory):
    return [p for p in directory.rglob('*.cs') if not {'bin', 'obj'} & set(p.parts)]


def read(path):
    return path.read_text(encoding='utf-8-sig')


projects = {p.stem: p for p in [*(ROOT / 'src').glob('*/*.csproj'), *(ROOT / 'tests').glob('*/*.csproj')]}
for name in sorted(projects.keys() - ALLOWED.keys()): errors.append(f'{name}: project is not listed in ALLOWED')
for name in sorted(ALLOWED.keys() - projects.keys()): errors.append(f'{name}: project is missing')

graph = {}
for name, path in projects.items():
    text = read(path)
    graph[name] = {Path(r.replace('\\', '/')).stem for r in re.findall(r'<ProjectReference\s+Include="([^"]+)"', text)}
    if name in ALLOWED and graph[name] != ALLOWED[name]:
        errors.append(f'{name}: references {sorted(graph[name])}, allowed {sorted(ALLOWED[name])}')
    if name in CORE and UI_PROJECT.search(text): errors.append(f'{name}: UI or Windows dependency in {path.name}')


def cycle(node, trail):
    if node in trail: return trail[trail.index(node):] + [node]
    for child in graph.get(node, ()):
        found = cycle(child, trail + [node])
        if found: return found
    return None


for name in graph:
    found = cycle(name, [])
    if found:
        errors.append('cycle: ' + ' -> '.join(found)); break

for name in CORE:
    for path in sources(ROOT / 'src' / name):
        match = UI_CODE.search(read(path))
        if match: errors.append(f'{path.relative_to(ROOT)}: UI reference {match.group(0)} in core')

for directory in (ROOT / 'src/TheEnd.EditorHost', ROOT / 'src/TheEnd.Runtime/Gameplay'):
    for path in sources(directory):
        match = BENCH_EXECUTORS.search(read(path))
        if match: errors.append(f'{path.relative_to(ROOT)}: uses bench executor {match.group(0)} (ADR-002)')

for error in errors: print('FAIL', error)
if errors: sys.exit(1)
print(f'Architecture OK: {len(projects)} projects, no cycles, core free of UI, editor uses GameWorld only.')
