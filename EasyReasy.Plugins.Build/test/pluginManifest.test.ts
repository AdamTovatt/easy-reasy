import { join } from 'node:path';
import { describe, expect, it } from 'vitest';
import { readManifest } from '../src/pluginManifest.ts';
import { sampleHost } from './sampleHost.ts';
import { useTestFolder } from './testFolder.ts';

describe('the id in a plugin.json', () => {
  const folder = useTestFolder('plugins');

  function read(folderName: string, id = folderName) {
    folder.write({ [`${folderName}/plugin.json`]: JSON.stringify({ id }) });
    return () => readManifest(sampleHost(), join(folder.path, folderName));
  }

  it('must be its folder\'s name', () => {
    expect(read('probe', 'other')).toThrow('plugin.json has the id other; it must be its folder\'s name, probe.');
  });

  it.each(['Markdown', 'my_plugin', 'my.plugin'])('must be one the server takes, unlike %s', (id) => {
    expect(read(id)).toThrow(`The id ${id} must be lowercase letters, digits and hyphens.`);
  });

  it.each(['markdown-2', 'win-tools'])('may be %s', (id) => {
    expect(read(id)().id).toBe(id);
  });
});

describe('the version of a built plugin', () => {
  const folder = useTestFolder('probe');

  function versionOf(own: unknown, ofTheHost?: string) {
    folder.write({ 'plugin.json': JSON.stringify({ id: 'probe', version: own }) });
    return () => readManifest(sampleHost({ version: ofTheHost }), folder.path).version;
  }

  it.each([
    ['0.4.0', undefined, '0.4.0'],
    ['0.4.0', '2.3.4', '2.3.4'],
    [undefined, '2.3.4', '2.3.4'],
  ])('is its own, unless the host gives one: %j and %j make %s', (own, ofTheHost, version) => {
    expect(versionOf(own, ofTheHost)()).toBe(version);
  });

  it.each([undefined, ' ', 4])('must be there, as the server skips a plugin without one, %j', (own) => {
    expect(versionOf(own)).toThrow('The plugin probe has no version');
  });
});
