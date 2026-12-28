import { join } from 'node:path';
import { describe, expect, it } from 'vitest';
import { readManifest } from '../src/pluginManifest.ts';
import { PluginRefusedError } from '../src/pluginRefusedError.ts';
import { sampleHost } from './sampleHost.ts';
import { useTestFolder } from './testFolder.ts';

describe('the id in a plugin.json', () => {
  const folder = useTestFolder('plugins');

  function read(folderName: string, id = folderName) {
    folder.write({ [`${folderName}/plugin.json`]: JSON.stringify({ id }) });
    return () => readManifest(sampleHost(), join(folder.path, folderName));
  }

  it('must be its folder\'s name', () => {
    expect(read('probe', 'other')).toThrow(new PluginRefusedError('plugin.json has the id other; it must be its folder\'s name, probe.'));
  });

  it.each(['Markdown', 'my_plugin', 'my.plugin'])('must be one the server takes, unlike %s', (id) => {
    expect(read(id)).toThrow(new PluginRefusedError(`The id ${id} must be lowercase letters, digits and hyphens.`));
  });

  it.each(['markdown-2', 'win-tools'])('may be %s', (id) => {
    expect(read(id)().id).toBe(id);
  });
});

describe('a plugin.json', () => {
  const folder = useTestFolder('probe');

  it('may start with a byte order mark', () => {
    folder.write({ 'plugin.json': `${String.fromCharCode(0xfeff)}{ "id": "probe" }` });

    expect(readManifest(sampleHost(), folder.path).id).toBe('probe');
  });

  it.each([['missing', undefined], ['malformed', '{ nope']])('is refused when %s', (_, contents) => {
    if (contents) folder.write({ 'plugin.json': contents });

    expect(() => readManifest(sampleHost(), folder.path)).toThrow(PluginRefusedError);
    expect(() => readManifest(sampleHost(), folder.path)).toThrow('plugin.json could not be read: ');
  });
});

describe('a plugin.json that is JSON', () => {
  const folder = useTestFolder('probe');

  it.each(['null', '[]', '"probe"'])('must be an object, unlike %s', (contents) => {
    folder.write({ 'plugin.json': contents });

    expect(() => readManifest(sampleHost(), folder.path)).toThrow(new PluginRefusedError('plugin.json is not a JSON object.'));
  });

  it.each(['{}', '{ "id": 7 }', '{ "id": ["probe"] }'])('must have text for its id, unlike %s', (contents) => {
    folder.write({ 'plugin.json': contents });

    expect(() => readManifest(sampleHost(), folder.path)).toThrow(new PluginRefusedError('The id in plugin.json must be text.'));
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
    expect(versionOf(own)).toThrow(new PluginRefusedError('The plugin probe has no version: give one in its plugin.json, or in the host for all.'));
  });
});
