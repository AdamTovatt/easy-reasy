import { existsSync, readdirSync } from 'node:fs';
import { join } from 'node:path';
import { build, type Plugin } from 'vite';
import { beforeEach, describe, expect, it } from 'vitest';
import { pluginConfig } from '../src/pluginConfig.ts';
import type { PluginBuildHost } from '../src/pluginHost.ts';
import type { PluginManifest } from '../src/pluginManifest.ts';
import { sampleHost } from './sampleHost.ts';
import { useTestFolder } from './testFolder.ts';

describe('building a plugin', () => {
  const folder = useTestFolder('probe');

  async function buildProbe(changes: Partial<PluginBuildHost> = {}): Promise<void> {
    await build({ logLevel: 'silent', ...pluginConfig(sampleHost(changes), folder.path, JSON.parse(folder.read('plugin.json'))) });
  }

  /** The files in the built ui folder, a star in place of the hash in their names. */
  function uiFiles(): string[] {
    return readdirSync(join(folder.path, 'dist/ui')).map((file) => file.replace(/-[\w-]{8}\./, '-*.')).sort();
  }

  function readChunk(name: string): string {
    const file = readdirSync(join(folder.path, 'dist/ui')).find((each) => each.startsWith(`${name}-`));
    return folder.read(`dist/ui/${file}`);
  }

  beforeEach(() => {
    folder.write({
      'plugin.json': '{ "id": "probe", "name": "Probe", "api": 1, "version": "0.4.0" }',
      'src/plugin.css': '@tailwind components; @tailwind utilities;',
      'src/plugin.tsx': `
        import { lazy, useState } from 'react';
        import { createPortal } from 'react-dom';
        import { useQuery } from '@tanstack/react-query';
        import { useNavigate } from 'react-router-dom';
        import { Card } from '@sample/plugin';
        import './plugin.css';
        const Heavy = lazy(() => import('./Heavy'));
        export default {
          used: [useState, createPortal, useQuery, useNavigate],
          draw: () => <Card className="probe-flex 2xl:probe-grid-cols-[1fr,2fr]"><Heavy /></Card>,
        };`,
      'src/Heavy.tsx': `
        import './heavy.css';
        export const start = () => new Worker(new URL('./count.ts', import.meta.url), { type: 'module' });
        export default function Heavy() { return <b className="probe-heavy">{new URL('./data.bin', import.meta.url).href}</b>; }`,
      'src/count.ts': 'postMessage(1);',
      'src/heavy.css': '.probe-heavy { color: red }',
      'src/data.bin': 'x'.repeat(8192),
    });
  });

  it('writes its plugin.json', async () => {
    await buildProbe();

    expect(JSON.parse(folder.read('dist/plugin.json'))).toEqual({ id: 'probe', name: 'Probe', api: 1, version: '0.4.0' });
  });

  it('leaves what the app shares to be imported', async () => {
    await buildProbe();

    const module = folder.read('dist/ui/plugin.js');
    for (const { name } of sampleHost().shared) expect(module).toContain(`from"${name}"`);
  });

  it('gives what the app shares to the CommonJS packages it brings, whichever kind of module it is', async () => {
    const compiled = 'Object.defineProperty(exports, "__esModule", { value: true }); ';
    folder.write({
      '../app/package.json': '{ "type": "module" }',
      '../node_modules/es/package.json': '{ "name": "es", "type": "module", "main": "index.js" }',
      '../node_modules/es/index.js': 'export const named = "es";',
      '../node_modules/whole/package.json': '{ "name": "whole", "main": "index.js" }',
      '../node_modules/whole/index.js': 'module.exports = () => "whole";',
      '../node_modules/compiled/package.json': '{ "name": "compiled", "main": "index.js" }',
      '../node_modules/compiled/index.js': `${compiled}exports.named = "compiled";`,
      'node_modules/widget/package.json': '{ "name": "widget", "main": "index.js" }',
      'node_modules/widget/index.js': 'module.exports = [require("es").named, require("whole")(), require("compiled").named];',
      'src/Heavy.tsx': 'export { default } from \'widget\';',
      'src/plugin.tsx': 'import widget from \'widget\'; export default widget;',
    });
    const shared = [{ name: 'es' }, { name: 'whole', isCommonJs: true }, { name: 'compiled', isCommonJs: true }];

    await buildProbe({ root: join(folder.path, '../app'), shared });

    const module = await import(join(folder.path, 'dist/ui/plugin.js')) as { default: unknown };
    expect(module.default).toEqual(['es', 'whole', 'compiled']);
  });

  it('writes styles as browsers without the standard name take them', async () => {
    folder.write({ 'src/heavy.css': '.probe-heavy { user-select: none }' });

    await buildProbe();

    expect(folder.read('dist/ui/plugin.css')).toContain('-webkit-user-select:none');
  });

  it('adds no preload links for its lazy parts to the app\'s page', async () => {
    folder.write({
      'src/both.ts': 'export const both = () => document.title;',
      'src/Heavy.tsx': 'import { both } from \'./both\'; export default () => <b>{both()}</b>;',
      'src/Other.tsx': 'import { both } from \'./both\'; export default () => <i>{both()}</i>;',
      'src/plugin.tsx': 'export default [() => import(\'./Heavy\'), () => import(\'./Other\')];',
    });

    await buildProbe();

    // Where Vite lists what to preload with each part, here the chunk they share.
    expect(uiFiles()).toContain('both-*.js');
    expect(folder.read('dist/ui/plugin.js')).not.toMatch(/both-/);
  });

  it('makes one stylesheet of its own and its lazy parts\' styles', async () => {
    await buildProbe();

    const styles = folder.read('dist/ui/plugin.css');
    expect(styles).toContain('.probe-flex{');
    expect(styles).toContain('.probe-heavy{');
    expect(styles).toContain('probe-grid-cols-');
    expect(uiFiles().filter((file) => file.endsWith('.css'))).toEqual(['plugin.css']);
  });

  it('keeps the name of its stylesheet from one imported by its address', async () => {
    folder.write({
      'src/style.css': `.probe-print { color: black } ${'/*! long enough to be a file of its own */'.repeat(200)}`,
      'src/Heavy.tsx': 'import address from \'./style.css?url\'; export default function Heavy() { return <b className="probe-flex">{address}</b>; }',
    });

    await buildProbe();

    expect(folder.read('dist/ui/plugin.css')).toContain('.probe-flex{');
    expect(uiFiles().filter((file) => file.endsWith('.css'))).toEqual(['plugin.css', 'style-*.css']);
  });

  it('puts all but the manifest flat in ui', async () => {
    await buildProbe();

    expect(readdirSync(join(folder.path, 'dist')).sort()).toEqual(['plugin.json', 'ui']);
    expect(uiFiles()).toEqual(['Heavy-*.js', 'count-*.js', 'data-*.bin', 'plugin.css', 'plugin.js']);
  });

  it('addresses its files from the module that uses them', async () => {
    await buildProbe();

    expect(folder.read('dist/ui/plugin.js')).toMatch(/import\("\.\/Heavy-[\w-]+\.js"\)/);
    const addressed = [...readChunk('Heavy').matchAll(/new URL\(\s*["'`]([^"'`]+)["'`]/g)].map(([, address]) => address);
    expect(addressed).toHaveLength(2);
    for (const address of addressed) expect(existsSync(join(folder.path, 'dist/ui', address)), address).toBe(true);
  });

  it('takes a worker that loads a part of its own later', async () => {
    folder.write({ 'src/count.ts': 'import(\'./later\').then(({ later }) => postMessage(later));', 'src/later.ts': 'export const later = 1;' });

    await buildProbe();

    expect(uiFiles()).toContain('later-*.js');
  });

  it('bundles a copy of a shared package into a worker, which no import map reaches', async () => {
    folder.write({ 'src/count.ts': 'import { useState } from \'react\'; postMessage(typeof useState);' });

    await buildProbe();

    expect(readChunk('count')).toContain('useState');
    expect(readChunk('count')).not.toMatch(/(from|import)\s*["']react["']/);
  });

  it('fails on a worker that imports one of the app\'s own modules', async () => {
    folder.write({ 'src/count.ts': 'import { Card } from \'@sample/plugin\'; postMessage(typeof Card);' });

    await expect(buildProbe()).rejects.toThrow('failed to resolve import "@sample/plugin"');
  });

  it('makes a component of an SVG imported with ?react', async () => {
    folder.write({
      'src/icon.svg': '<svg xmlns="http://www.w3.org/2000/svg"><path d="M1 2" /></svg>',
      'src/Heavy.tsx': 'import Icon from \'./icon.svg?react\'; export default function Heavy() { return <Icon />; }',
    });

    await buildProbe();

    expect(readChunk('Heavy')).toContain('d:"M1 2"');
  });

  it('leaves out what an earlier build made and what a public folder holds', async () => {
    folder.write({ 'dist/ui/old.js': 'old', 'public/extra.txt': 'extra' });

    await buildProbe();

    expect(uiFiles()).not.toContain('old.js');
    expect(existsSync(join(folder.path, 'dist/extra.txt'))).toBe(false);
  });

  it('fails on a utility without the plugin\'s prefix, in its source', async () => {
    folder.write({ 'src/Heavy.tsx': 'export default function Heavy() { return <b className="probe-flex 2xl:hidden" />; }' });

    await expect(buildProbe()).rejects.toThrow(/Utilities without the plugin's class prefix: 2xl:hidden \(.*Heavy\.tsx\)/);
  });

  it('fails on a utility without the plugin\'s prefix, in a call to cn', async () => {
    folder.write({ 'src/Heavy.tsx': 'export default function Heavy() { return <b title={cn(\'hidden\')} />; } const cn = String;' });

    await expect(buildProbe()).rejects.toThrow('class prefix: hidden (');
  });

  it('fails on a utility without the plugin\'s prefix, in a stylesheet', async () => {
    folder.write({ 'src/heavy.css': '.probe-heavy .flex { color: red }' });

    await expect(buildProbe()).rejects.toThrow('Utilities without the plugin\'s class prefix: flex (its stylesheet)');
  });

  it('fails on an arbitrary property used as a class, and not on what looks like one in a comment', async () => {
    folder.write({ 'src/Heavy.tsx': '// By [key:value].\nexport default function Heavy() { return <b />; }' });
    await buildProbe();

    folder.write({ 'src/Heavy.tsx': 'export default function Heavy() { return <b className="[mask-type:luminance]" />; }' });
    await expect(buildProbe()).rejects.toThrow('class prefix: [mask-type:luminance] (');
  });

  it('does not look for classes in the packages it brings', async () => {
    folder.write({
      'node_modules/widget/package.json': '{ "name": "widget", "type": "module", "main": "index.tsx" }',
      'node_modules/widget/index.tsx': 'export const Widget = () => <b className="hidden" />;',
      'src/Heavy.tsx': 'export { Widget as default } from \'widget\';',
    });

    await buildProbe();

    expect(readChunk('Heavy')).toContain('hidden');
  });

  it.each([
    'react-dom/client',
    'react/jsx-dev-runtime',
    '@tanstack/react-query/build/modern/index.js',
    'react-router',
  ])('fails on %s, which would bring a second copy of what is shared', async (name) => {
    folder.write({ 'src/Heavy.tsx': `import * as all from '${name}'; export default () => <b>{Object.keys(all)}</b>;` });

    await expect(buildProbe()).rejects.toThrow(`${name}, which`);
  });

  it('gives the host\'s checks the plugin\'s whole manifest', async () => {
    const given: PluginManifest[] = [];

    await buildProbe({ checks: (manifest) => { given.push(manifest); return []; } });

    expect(given).toEqual([{ id: 'probe', name: 'Probe', api: 1, version: '0.4.0' }]);
  });

  it('runs the host\'s own checks', async () => {
    const check: Plugin = { name: 'check', generateBundle() { this.error('Not as this app likes it.'); } };

    await expect(buildProbe({ checks: () => [check] })).rejects.toThrow('Not as this app likes it.');
  });
});
