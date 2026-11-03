// Opt-in authoring export; excluded from ordinary *.test.ts discovery.
import { test, expect } from 'vitest';
import { readFileSync, writeFileSync, mkdirSync } from 'node:fs';
import { Resvg } from 'E:/vectoreditor/artifacts/asset-composer/node_modules/@resvg/resvg-js';
import { TOKEN_MODULES, tokenEntity, tokenTemplate, tokenClips, tokenItems, tokenPreviewAssets } from 'E:/vectoreditor/artifacts/asset-composer/src/data/chibiTokenPack';
import { evaluateExportScene, composeFrameSvg, exportCamera } from 'E:/vectoreditor/artifacts/asset-composer/src/lib/exportFrames';
import { setVisualResources } from 'E:/vectoreditor/artifacts/asset-composer/src/lib/visualContent';

// Explicit authoring/export command; not part of the ordinary regression suite.
test('export dressed NPCs through the real Composer evaluator', () => {
  const source = 'E:/vectoreditor/artifacts/asset-composer';
  const target = 'C:/theend/apps/frontend/public/assets/village-characters-v1';
  const assets = tokenPreviewAssets();
  for (const [id, asset] of Object.entries(assets)) asset.dataUri = 'data:image/png;base64,' + readFileSync(`${source}/public/asset-packs/chibi-tokens-v1/${id.replace('token_atlas_', '')}.png`).toString('base64');
  const resources = { assets, documents: [] }; setVisualResources(resources);
  const selected = { token_eyes: 'face_0', token_nose: 'face_8', token_brows: 'brows_extra_0', token_mouth: 'face_plus_16', token_hair: 'hair_0' };
  const roles = [
    { id: 'blacksmith', name: 'Кузнец', age: 'adult', parts: { token_torso: 'work_clothes_10', token_beard: 'beards_extra_0' } },
    { id: 'elder', name: 'Старик', age: 'elder', parts: { token_torso: 'work_clothes_15', token_beard: 'extras_2' } },
    { id: 'guard', name: 'Страж арены', age: 'adult', parts: { token_torso: 'armor_fantasy_0', token_headgear: 'helmets_0', token_beard: 'beards_extra_6' } },
    { id: 'enemy', name: 'Разбойник', age: 'adult', parts: { token_torso: 'armor_fantasy_3', token_beard: 'extras_7' } },
    { id: 'hero', name: 'Путник', age: 'adult', parts: { token_torso: 'clothes_0' } },
  ] as const;
  mkdirSync(target, { recursive: true });
  const sources = []; const rendered: string[] = [];
  // Same nested-SVG baking as Composer's planetki-export.ts: resvg cannot load
  // an SVG-as-image whose own image references still point at other images.
  const embedded = new Map<string, string>();
  function raster(svg: string): Uint8Array {
    const expanded = svg.replace(/href="(data:image\/svg\+xml[^\"]+)"/g, (_match, uri: string) => {
      if (!embedded.has(uri)) {
        const comma = uri.indexOf(',');
        const source = uri.slice(0, comma).includes(';base64') ? Buffer.from(uri.slice(comma + 1), 'base64').toString('utf8') : decodeURIComponent(uri.slice(comma + 1));
        embedded.set(uri, 'data:image/png;base64,' + Buffer.from(raster(source)).toString('base64'));
      }
      return `href="${embedded.get(uri)}"`;
    });
    return new Resvg(expanded).render().asPng();
  }
  for (const role of roles) {
    const modules = { ...selected, ...role.parts };
    for (const id of Object.values(modules)) expect(TOKEN_MODULES.some(m => m.id === id)).toBe(true);
    const entity = tokenEntity(role.name, 0, modules, 'idle', {}, 'male', role.age); entity.id = `theend-village-${role.id}`;
    const template = tokenTemplate(0), clips = tokenClips(template.id), clip = clips.find(c => c.name === 'idle')!;
    const scene = evaluateExportScene(entity, template, clips, tokenItems(), [], { key: 'right', clip, frame: 0, timeMs: 0 }, undefined, resources);
    const camera = exportCamera([scene], .04);
    const rightSvg = composeFrameSvg(scene, camera, 256);
    const rightPng = raster(rightSvg);
    for (const direction of ['right', 'left']) {
      // Static LEFT is a complete mirrored RIGHT rendering. Per-part authored LEFT
      // currently loses masked headgear/hair in this external export path; do not ship it.
      const svg = `<svg xmlns="http://www.w3.org/2000/svg" width="256" height="256"><image width="256" height="256" transform="translate(256 0) scale(-1 1)" href="data:image/png;base64,${Buffer.from(rightPng).toString('base64')}" /></svg>`;
      const name = `${role.id}-${direction}`;
      writeFileSync(`${target}/${name}.png`, direction === 'right' ? rightPng : raster(svg)); rendered.push(name);
    }
    sources.push({ id: role.id, name: role.name, selected: modules, entity, camera });
  }
  writeFileSync(`${target}/source-appearances.json`, JSON.stringify({ version: 1, source, evaluator: 'evaluateExportScene + composeFrameSvg + Resvg', animation: 'idle frame 0; static preview, not a full animation export', leftMode: 'whole rendered RIGHT mirrored; authored per-module LEFT not accepted', looks: sources }, null, 2));
  console.log('Exported', rendered.join(', '));
});
