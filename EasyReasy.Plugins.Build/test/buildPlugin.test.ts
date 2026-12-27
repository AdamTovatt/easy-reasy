import { chmodSync } from 'node:fs';
import { delimiter, join, resolve } from 'node:path';
import { beforeEach, describe, expect, it } from 'vitest';
import { useTestFolder } from './testFolder.ts';

describe('buildPlugin', () => {
  const folder = useTestFolder('probe');

  /** In a process of its own, since what it starts writes to the process's own output. */
  function run(path = process.env.PATH) {
    return folder.run('../build.ts', [], { PATH: path });
  }

  beforeEach(() => {
    folder.write({
      '../build.ts': `
        import { buildPlugin } from '${resolve('src/index.ts')}';
        import { sampleHost } from '${resolve('test/sampleHost.ts')}';
        await buildPlugin({ ...sampleHost(), appStylesheets: [] }, process.cwd());`,
      'plugin.json': '{ "id": "probe", "name": "Probe", "api": 1 }',
      'tsconfig.json': '{ "compilerOptions": { "strict": true, "noEmit": true, "jsx": "react-jsx", "module": "esnext", "moduleResolution": "bundler", "skipLibCheck": true }, "include": ["src"] }',
      'src/plugin.tsx': 'import { useState } from \'react\'; export default { draw: () => <b>{useState(1)[0]}</b> };',
    });
  });

  it('makes the plugin\'s folder', () => {
    const { status, stdout, stderr } = run();

    expect(status, stdout + stderr).toBe(0);
    expect(folder.read('dist/ui/plugin.js')).toContain('from"react"');
    expect(JSON.parse(folder.read('dist/plugin.json'))).toEqual({ id: 'probe', name: 'Probe', api: 1, version: '2.3.4' });
  });

  it('fails on a wrong type, saying where, and builds nothing', () => {
    folder.write({ 'src/other.ts': 'export const wrong: number = \'text\';' });

    const { status, stdout, stderr } = run();

    expect(status).toBe(1);
    expect(stdout).toContain('src/other.ts');
    expect(stderr).toContain('Checking its types failed.');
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
      const { status, stderr } = runWithDotnet('exit 3');

      expect(status).toBe(1);
      expect(stderr).toContain('Publishing its server part failed.');
    });
  });
});
