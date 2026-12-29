"""Geometry guides only, never final game art."""
from pathlib import Path
out=Path(__file__).resolve().parents[2]/'art-reviews/codex-walls/drafts'
segments=['M 100 1040']
for i in range(13):
    x=100+65*i;y=1040-60*(i+1)
    segments.append(f'L {x} {y} L {x+(65 if i<12 else 260)} {y}')
segments+=['L 1140 1040 Z']
side='<svg xmlns="http://www.w3.org/2000/svg" width="1254" height="1254" viewBox="0 0 1254 1254"><rect width="1254" height="1254" fill="#ff00ff"/><path d="'+' '.join(segments)+'" fill="#88847a" stroke="#24221f" stroke-width="3"/>'
for i in range(13):
    x=100+65*i;y=1040-60*(i+1);w=65 if i<12 else 260
    side+=f'<rect x="{x}" y="{y}" width="{w}" height="9" fill="#cfc8ad"/><text x="{x-15}" y="{y-10}" font-size="20" text-anchor="end">{i+1}</text>'
side+='</svg>'
(out/'castle_stairs_side-13-guide.svg').write_text(side,'utf-8')
front='<svg xmlns="http://www.w3.org/2000/svg" width="887" height="1774" viewBox="0 0 887 1774"><rect width="887" height="1774" fill="#ff00ff"/>'
x=253.5;y=210;width=380;height=1330;landing=285;step=(height-landing)/13
front+=f'<rect x="{x+30}" y="{y}" width="320" height="{landing}" fill="#aaa391" stroke="#24221f" stroke-width="3"/>'
for i in range(13):
    sy=y+landing+i*step
    front+=f'<rect x="{x+30}" y="{sy}" width="320" height="{step}" fill="#999383" stroke="#24221f" stroke-width="2"/><rect x="{x+30}" y="{sy+step-18}" width="320" height="18" fill="#605d54"/><text x="{x-15}" y="{sy+step/2}" font-size="22" text-anchor="end">{13-i}</text>'
front+=f'<rect x="{x}" y="{y+landing}" width="30" height="{height-landing}" fill="#746f63"/><rect x="{x+350}" y="{y+landing}" width="30" height="{height-landing}" fill="#746f63"/></svg>'
(out/'castle_stairs_front-13-guide.svg').write_text(front,'utf-8')
print('Two geometry guides, each with exactly 13 rises; not accepted art')
leaf='<svg xmlns="http://www.w3.org/2000/svg" width="887" height="1774"><rect width="887" height="1774" fill="#ff00ff"/><rect x="90" y="170" width="720" height="1440" fill="#96734c"/>'
for y in [460,890,1360]:
    leaf+=f'<rect x="75" y="{y}" width="735" height="65" fill="#454443"/>'
leaf+='<circle cx="715" cy="760" r="60" stroke="#454443" stroke-width="18" fill="none"/></svg>'
(out/'wall_gate_leaf-2to1-guide.svg').write_text(leaf,'utf-8')
gate='''<svg xmlns="http://www.w3.org/2000/svg" width="1254" height="1254"><rect width="1254" height="1254" fill="#ff00ff"/><path d="M 120 1080 V 620 A 507 507 0 0 1 1134 620 V 1080 H 934 V 620 A 307 307 0 0 0 320 620 V 1080 Z" fill="#929080"/><rect x="100" y="600" width="240" height="50" fill="#bcb39c"/><rect x="914" y="600" width="240" height="50" fill="#bcb39c"/></svg>'''
# Inner crown y313 and base1080 would give767; lower floor baseline to927:
gate=gate.replace('1080','927')
gate='''<svg xmlns="http://www.w3.org/2000/svg" width="1254" height="1254"><rect width="1254" height="1254" fill="#ff00ff"/><path d="M 100 1130 V 722 A 527 527 0 0 1 1154 722 V 1130 H 1036 V 722 A 409 409 0 0 0 218 722 V 1130 Z" fill="#929080"/><rect x="85" y="700" width="148" height="45" fill="#bcb39c"/><rect x="1021" y="700" width="148" height="45" fill="#bcb39c"/></svg>'''
(out/'wall_gate_frame-square-guide.svg').write_text(gate,'utf-8')
