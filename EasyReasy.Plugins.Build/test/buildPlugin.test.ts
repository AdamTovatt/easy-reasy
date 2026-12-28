import { chmodSync } from 'node:fs';
import { delimiter, join, resolve } from 'node:path';
import { beforeEach, describe, expect, it } from 'vitest';
import { useTestFolder } from './testFolder.ts';

describe('buildPlugin', () => {
  const folder = useTestFolder('probe');

  /**
   * In a process of its own, since what it starts writes to the process's own output. In color, as in a terminal, where
   * Vite colors the messages of its errors.
   */
  function run(path = process.env.PATH) {
    return folder.run('../build.ts', [], { PATH: path, FORCE_COLOR: '1', NO_COLOR: undefined });
  }

  function expectRefused({ status, stdout, stderr }: ReturnType<typeof run>) {
    expect(status).toBe(1);
    expect(stdout).toContain('built: false');
    expect(stderr).not.toMatch(/^ +at /m);
  }

  beforeEach(() => {
    folder.write({
      '../build.ts': `
        import { buildPlugin, PluginRefusedError } from '${resolve('src/index.ts')}';
        import { sampleHost } from '${resolve('test/sampleHost.ts')}';
        const checks = ({ id, check }) => {
          if (check === 'refuses') throw new PluginRefusedError('Not ' + id + '.');
          return [{
            name: 'check',
            configResolved() {
              if (check === 'throws') throw new PluginRefusedError('Not as this app likes it.');
            },
            generateBundle() {
              if (check === 'fails') this.error('Not as this app likes it.');
              if (check === 'breaks') throw new TypeError('A bug.');
            },
          }];
        };
        console.log('built: ' + await buildPlugin({ ...sampleHost(), appStylesheets: [], checks }, process.cwd()));`,
      'plugin.json': '{ "id": "probe", "name": "Probe", "api": 1 }',
      'tsconfig.json': '{ "compilerOptions": { "strict": true, "noEmit": true, "jsx": "react-jsx", "module": "esnext", "moduleResolution": "bundler", "skipLibCheck": true }, "include": ["src"] }',
      'src/plugin.tsx': 'import { useState } from \'react\'; export default { draw: () => <b>{useState(1)[0]}</b> };',
    });
  });

  it('makes the plugin\'s folder', () => {
    const { status, stdout, stderr } = run();

    expect(status, stdout + stderr).toBe(0);
    expect(stdout).toContain('built: true');
    expect(folder.read('dist/ui/plugin.js')).toContain('from"react"');
    expect(JSON.parse(folder.read('dist/plugin.json'))).toEqual({ id: 'probe', name: 'Probe', api: 1, version: '2.3.4' });
  });

  it.each([
    ['its id', '{ "id": "other" }', 'plugin.json has the id other; it must be its folder\'s name, probe.\n'],
    ['the host, by its manifest', '{ "id": "probe", "check": "refuses" }', 'Not probe.\n'],
  ])('writes the reason alone for a plugin refused for %s', (_, manifest, reason) => {
    folder.write({ 'plugin.json': manifest });

    // Which would be told of first, were the types checked first.
    folder.write({ 'src/other.ts': 'export const wrong: number = \'text\';' });

    const result = run();

    expectRefused(result);
    expect(result.stderr).toBe(reason);
  });

  it.each(['throws', 'fails'])('writes the reason without a stack for a plugin that a check in its build refuses: %s', (check) => {
    folder.write({ 'plugin.json': JSON.stringify({ id: 'probe', check }) });

    const result = run();

    expectRefused(result);
    expect(result.stderr).toContain('Not as this app likes it.');
  });

  it.each([
    ['a stylesheet with an error', 'import \'./plugin.css\';', { 'src/plugin.css': '.probe-a { color: red' }, 'Unclosed block'],
    ['a class that @apply does not find', 'import \'./plugin.css\';', { 'src/plugin.css': '.probe-a { @apply nope; }' }, 'The `nope` class does not exist'],
    ['a malformed SVG', '// @ts-nocheck\nimport \'./icon.svg?react\';', { 'src/icon.svg': '<svg><path' }, 'icon.svg'],
    ['a file that is not there', 'import \'./missing.css\';', {}, './missing.css'],
    ['a package that is not installed', 'import \'nowhere/style.css\';', {}, 'nowhere/style.css'],
  ])('refuses %s without a stack', (_, code, files, reason) => {
    folder.write({ 'src/plugin.tsx': `${code}\nexport default 1;`, ...files });

    const result = run();

    expectRefused(result);
    expect(result.stderr).toContain(reason);
  });

  it('keeps the stack of an error nobody meant', () => {
    folder.write({ 'plugin.json': '{ "id": "probe", "check": "breaks" }' });

    const { status, stdout, stderr } = run();

    expect(status).toBe(1);
    expect(stdout).not.toContain('built:');
    expect(stderr).toMatch(/A bug\.[^]*^ +at .*build\.ts/m);
  });

  it('fails on a wrong type, saying where, and builds nothing', () => {
    folder.write({ 'src/other.ts': 'export const wrong: number = \'text\';' });

    const result = run();

    expectRefused(result);
    expect(result.stdout).toContain('src/other.ts');
    expect(result.stderr).toContain('Checking its types failed.');
    expect(() => folder.read('dist/plugin.json')).toThrow('ENOENT');
  });

  describe.skipIf(process.platform === 'win32')('with a server assembly', () => {
    /** Has `dotnet` be a script, which is found before the real one. */
    function runWithDotnet(script: string) {
      folder.write({ '../bin/dotnet': `#!/bin/sh\n${script}\n` });
      const bin = join(folder.path, '../bin');
      chmodSync(join(bin, 'dotnet'), 0o755);
      return run(`${bin}${delimiter}${process.env.PATH}`);
    }

    beforeEach(() => folder.write({ 'plugin.json': '{ "id": "probe", "name": "Probe", "api": 1, "serverAssembly": "Probe.dll" }' }));

    it('publishes the server folder into the built plugin', () => {
      const { status, stdout } = runWithDotnet('echo "$@" > dist/published');

      expect(status, stdout).toBe(0);
      expect(folder.read('dist/published').trim()).toBe('publish server --configuration Release --output dist');
      expect(folder.read('dist/ui/plugin.js')).toContain('from"react"');
    });

    it('fails when publishing does', () => {
      const result = runWithDotnet('exit 3');

      expectRefused(result);
      expect(result.stderr).toContain('Publishing its server part failed.');
    });
  });
});
