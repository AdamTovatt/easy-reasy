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

  it.each(['linux-x64', 'images-linux-arm64', 'win', 'images-linux', 'linux-x64-fonts'])('must not read as a server\'s when released, as %s does', (id) => {
    expect(read(id)).toThrow(`The plugin ${id} would be released as sample-${id}.zip, a name that reads as a server's.`);
  });

  it.each(['windows', 'linuxfonts', 'markdown-2'])('may be %s', (id) => {
    expect(read(id)()).toEqual({ id });
  });
});
