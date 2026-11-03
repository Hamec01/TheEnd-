import { defineConfig } from 'vitest/config';
export default defineConfig({ resolve: { alias: { '@': 'E:/vectoreditor/artifacts/asset-composer/src' } }, test: { include: ['engine/tools/export-village-chibi.authoring.ts'], environment: 'node', testTimeout: 120000 } });
