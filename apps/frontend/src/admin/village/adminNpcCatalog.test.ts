import { describe, expect, it } from 'vitest';
import { npcVisualSnapshot, bindAdminNpc, refreshNpcSnapshot } from './adminNpcCatalog';
import type { NpcDefinition } from '../../types/npc';
import type { VillageProject } from './villageApi';

const npc = { id: 'admin-npc', name: 'Кузнец', status: 'active', description: 'Описание из админки', updatedAt: '2026-10-21', worldSpriteRightUrl: '/assets/right.png', worldSpriteLeftUrl: '/assets/left.png' } as NpcDefinition;
const scene = (): VillageProject => ({ version: 3, name: 'Карта', width: 24, depth: 24, spawn: { x: 12, z: 12 }, terrain: Array(576).fill('grass'), objects: [{ id: 'instance', kind: 'blacksmith', name: 'Локальный NPC', position: { x: 3.17, z: 5.2 }, rotation: 12 }] });
describe('admin NPC to game visual binding', () => {
  it('binds catalogue identity and art without changing authored transform or service role', () => {
    const project = scene(); bindAdminNpc(project, project.objects[0], npc);
    expect(project.objects[0]).toMatchObject({ id: 'instance', npcId: 'admin-npc', name: 'Кузнец', kind: 'blacksmith', position: { x: 3.17, z: 5.2 }, rotation: 12 });
    expect(project.npcDefinitions?.[0]).toEqual(npcVisualSnapshot(npc));
  });
  it('refreshes changed admin data on a copy and retains both placements sharing one definition', () => {
    const project = scene(); project.objects.push({ ...project.objects[0], id: 'second' });
    project.objects.forEach(object => bindAdminNpc(project, object, npc));
    const next = refreshNpcSnapshot(project, [{ ...npc, name: 'Новое имя', worldSpriteRightUrl: '/assets/new.png' }]);
    expect(next.npcDefinitions).toHaveLength(1); expect(next.objects.map(o => o.name)).toEqual(['Новое имя', 'Новое имя']);
    expect(next.npcDefinitions?.[0].spriteRightUrl).toBe('/assets/new.png'); expect(project.objects[0].name).toBe('Кузнец');
  });
  it('refuses missing or disabled source instead of silently replacing it', () => {
    const project = scene(); bindAdminNpc(project, project.objects[0], npc);
    expect(() => refreshNpcSnapshot(project, [])).toThrow('не найдена');
    expect(() => refreshNpcSnapshot(project, [{ ...npc, status: 'disabled' }])).toThrow('active');
  });
  it('requires local game sprites for both views', () => {
    expect(() => npcVisualSnapshot({ ...npc, worldSpriteLeftUrl: '' })).toThrow('RIGHT/LEFT');
    expect(() => npcVisualSnapshot({ ...npc, worldSpriteRightUrl: '/assets/../private.png' })).toThrow('RIGHT/LEFT');
  });
});
