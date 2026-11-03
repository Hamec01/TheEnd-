import { objectBounds } from './sceneGeometry';

const art = '/assets/village-prototype/';
export function VillageObjectArt({ kind, spriteUrl, facingLeft = false }: { kind: string; spriteUrl?: string; facingLeft?: boolean }) {
  const { width: w, height: h } = objectBounds(kind);
  if (['npc', 'hero', 'elder', 'blacksmith', 'guard', 'enemy', 'player'].includes(kind)) return <>
    <ellipse cy={.12} rx={.55} ry={.23} fill="#132a24" opacity={.4} />
    <image x={-.95} y={-1.7} width={1.9} height={1.9} href={spriteUrl ?? `/assets/village-characters-v1/${['elder', 'blacksmith', 'guard', 'enemy'].includes(kind) ? kind : 'hero'}-${facingLeft ? 'left' : 'right'}.png`} />
    {kind === 'enemy' && <circle cy={-1.4} r={.16} fill="#ed604c" />}
  </>;
  if (kind === 'tree') return <svg x={-w / 2} y={-h + .3} width={w} height={h} viewBox="0 0 635 750"><image href={`${art}tree.png`} width={1254} height={1254} /></svg>;
  if (kind === 'house') return <svg x={-w / 2} y={-h + .4} width={w} height={h} viewBox="1050 0 486 512"><image href={`${art}house.png`} width={1536} height={1024} /></svg>;
  if (kind === 'forge') return <image href={`${art}forge.png`} x={-w / 2} y={-h + .4} width={w} height={h} preserveAspectRatio="xMidYMax meet" />;
  if (kind === 'well') return <g transform="scale(1.3)"><ellipse cy={.1} rx={.85} ry={.5} fill="#203a36" /><ellipse cy={-.2} rx={.8} ry={.45} fill="#b3a38a" stroke="#645d52" strokeWidth={.14} /><ellipse cy={-.25} rx={.5} ry={.25} fill="#163a4e" /><path d="M-.75,-.1 V-1.6 H.75 V-.1 M-1,-1.6 L0,-2.1 1,-1.6Z" fill="none" stroke="#967048" strokeWidth={.15} /></g>;
  if (kind === 'mine') return <g transform="scale(1.45)"><path d="M-1.6,.3 L-1.3,-1.8 -.5,-2.5 .7,-2.4 1.5,-1.1 1.7,.3Z" fill="#68746d" stroke="#384b47" strokeWidth={.12} /><path d="M-.6,.3 V-1.25 Q0,-2 .6,-1.25 V.3Z" fill="#162821" /><path d="M-.8,.3 V-1.5 H.8 V.3" fill="none" stroke="#b28c54" strokeWidth={.15} /></g>;
  if (kind === 'arena') return <rect x={-6} y={-6} width={12} height={12} rx={1} fill="#b19871" fillOpacity={.78} stroke="#66563c" strokeWidth={.15} />;
  return null;
}
export function VillageThumbnail({ kind }: { kind: string }) {
  const b = objectBounds(kind);
  return <svg viewBox={`${-b.width / 2 - .3} ${kind === 'arena' ? -6.3 : -b.height} ${b.width + .6} ${b.height + .7}`} aria-hidden="true"><VillageObjectArt kind={kind} /></svg>;
}
