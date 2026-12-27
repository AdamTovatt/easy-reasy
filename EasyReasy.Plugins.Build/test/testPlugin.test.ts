import { resolve } from 'node:path';
import { beforeEach, describe, expect, it } from 'vitest';
import { useTestFolder } from './testFolder.ts';

describe('testPlugin', () => {
  // The app is this folder's parent, whose packages are, but for one, installed further up: here.
  const folder = useTestFolder('probe');

  /** In a process of its own, since it runs a test runner. */
  function run(...filters: string[]) {
    const { status, stdout, stderr } = folder.run('../test.ts', filters, { NODE_ENV: 'test', NO_COLOR: '1' });
    return { status, output: stdout + stderr };
  }

  beforeEach(() => {
    folder.write({
      '../package.json': '{}',
      '../app.ts': 'export { default as Icon } from "./icon.svg?react"; export const fromTheApp = 1;',
      '../icon.svg': '<svg xmlns="http://www.w3.org/2000/svg" />',
      '../helpers.ts': 'export const helper = 2;',
      '../node_modules/only-exports/package.json': '{ "name": "only-exports", "type": "module", "exports": { ".": "./index.js", "./extra": "./lib/extra.js" } }',
      '../node_modules/only-exports/index.js': 'export const main = 3;',
      '../node_modules/only-exports/lib/extra.js': 'export const extra = 4;',
      '../test.ts': `
        import { testPlugin } from '${resolve('src/index.ts')}';
        import { sampleHost } from '${resolve('test/sampleHost.ts')}';
        const host = sampleHost({
          root: import.meta.dirname,
          shared: [
            { name: 'react', isCommonJs: true },
            { name: 'react-dom', isCommonJs: true },
            { name: 'only-exports' },
            { name: 'dual' },
            { name: '@sample/plugin', source: 'app.ts' },
          ],
        });
        await testPlugin(host, process.cwd(), { filters: process.argv.slice(2), modules: { '@sample/plugin/testing': 'helpers.ts' } });`,
      'package.json': '{ "name": "probe", "type": "module" }',
      'src/plain.test.ts': 'import { it } from \'vitest\'; it(\'runs\', () => {});',
    });
  });

  it('gives tests what the app shares, also in the plugin\'s own packages, and the app\'s helpers', () => {
    folder.write({
      // Its own React, which nothing may load.
      'node_modules/react/package.json': '{ "name": "react", "main": "index.js" }',
      'node_modules/react/index.js': 'throw new Error("A second React.");',
      'node_modules/widget/package.json': '{ "name": "widget", "type": "module", "main": "index.js" }',
      'node_modules/widget/index.js': 'import "./widget.css"; export { useState } from "react";',
      'node_modules/widget/widget.css': '.widget { color: red }',
      'src/plugin.test.tsx': `
        import { useState } from 'react';
        import { createRoot } from 'react-dom/client';
        import { useState as widgetState } from 'widget';
        import { main } from 'only-exports';
        import { extra } from 'only-exports/extra';
        import { fromTheApp, Icon } from '@sample/plugin';
        import { helper } from '@sample/plugin/testing';
        import { expect, it } from 'vitest';
        it('has them', () => {
          expect(widgetState).toBe(useState);
          expect([fromTheApp, helper, main, extra, typeof createRoot, typeof Icon]).toEqual([1, 2, 3, 4, 'function', 'function']);
          expect(document.createElement('p').tagName).toBe('P');
        });`,
    });

    const { status, output } = run();

    expect(status, output).toBe(0);
    expect(output).toContain('2 passed (2)');
  });

  it('gives what the app shares to the CommonJS packages a plugin brings too', () => {
    folder.write({
      '../node_modules/dual/package.json': '{ "name": "dual", "exports": { "import": "./index.mjs", "require": "./index.cjs" } }',
      '../node_modules/dual/index.mjs': 'export const context = {};',
      '../node_modules/dual/index.cjs': 'exports.context = {};',
      'node_modules/react/package.json': '{ "name": "react", "main": "index.js" }',
      'node_modules/react/index.js': 'throw new Error("A second React.");',
      'node_modules/widget/package.json': '{ "name": "widget", "main": "index.js" }',
      'node_modules/widget/index.js': 'exports.useState = require("react").useState; exports.context = require("dual").context; exports.inner = require("inner");',
      'node_modules/inner/package.json': '{ "name": "inner", "main": "index.js" }',
      'node_modules/inner/index.js': 'exports.useState = require("react").useState;',
      'src/plugin.test.ts': `
        import { useState } from 'react';
        import { context } from 'dual';
        import * as widget from 'widget';
        import { expect, it } from 'vitest';
        it('has them', () => {
          expect(widget.useState).toBe(useState);
          expect(widget.inner.useState).toBe(useState);
          expect(widget.context).toBe(context);
        });`,
    });

    const { status, output } = run('plugin');

    expect(status, output).toBe(0);
  });

  it('runs the test files in src alone', () => {
    folder.write({ 'other/not.test.ts': 'throw new Error();', 'src/not.ts': 'throw new Error();' });

    const { status, output } = run();

    expect(status, output).toBe(0);
    expect(output).toContain('Test Files  1 passed (1)');
  });

  it('runs those a filter names, and fails when one does', () => {
    folder.write({ 'src/failing.test.ts': 'import { it } from \'vitest\'; it(\'fails\', () => { throw new Error(); });' });

    expect(run('plain').status).toBe(0);
    expect(run().status).toBe(1);
  });
});
