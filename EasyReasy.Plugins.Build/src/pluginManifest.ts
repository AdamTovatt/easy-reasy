import { readFileSync } from 'node:fs';
import { basename, join, resolve } from 'node:path';
import type { PluginBuildHost } from './pluginHost.ts';
import { PluginRefusedError } from './pluginRefusedError.ts';

/** A plugin's `plugin.json`, with the version it is built with. */
export interface PluginManifest {
  readonly id: string;
  readonly version: string;
  readonly serverAssembly?: string;
  /** The rest, which the build passes on unread. */
  readonly [field: string]: unknown;
}

/** The `plugin.json` in `folder`, its id and version checked, with the host's version if it gives one. */
export function readManifest(host: PluginBuildHost, folder: string): PluginManifest {
  const manifest = parse(join(folder, 'plugin.json'));
  checkId(manifest.id, basename(resolve(folder)));

  const version = host.version ?? manifest.version;
  if (typeof version !== 'string' || !version.trim()) throw new PluginRefusedError(`The plugin ${manifest.id} has no version: give one in its plugin.json, or in the host for all.`);
  return { ...manifest, version };
}

function parse(file: string): Partial<PluginManifest> & { id: string } {
  let json: unknown;
  try {
    // Unlike reading it as `utf8`, this leaves out the byte order mark some editors write, as the server does.
    json = JSON.parse(new TextDecoder().decode(readFileSync(file)));
  } catch (error) {
    throw new PluginRefusedError(`plugin.json could not be read: ${(error as Error).message}`, { cause: error });
  }

  if (typeof json !== 'object' || json === null || Array.isArray(json)) throw new PluginRefusedError('plugin.json is not a JSON object.');
  if (!('id' in json) || typeof json.id !== 'string') throw new PluginRefusedError('The id in plugin.json must be text.');
  return { ...json, id: json.id };
}

function checkId(id: string, folderName: string): void {
  if (id !== folderName) throw new PluginRefusedError(`plugin.json has the id ${id}; it must be its folder's name, ${folderName}.`);

  // The server's own rule, which would skip the plugin.
  if (!/^[a-z0-9-]+$/.test(id)) throw new PluginRefusedError(`The id ${id} must be lowercase letters, digits and hyphens.`);
}
