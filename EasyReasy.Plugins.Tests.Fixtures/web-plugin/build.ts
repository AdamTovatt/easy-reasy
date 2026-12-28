import { resolve } from 'node:path';
import { buildPlugin } from '../../EasyReasy.Plugins.Build/src/index.ts';

// Builds the plugin as a host's script does, for an app that is the npm package's own folder and shares nothing.
await buildPlugin(
  { name: 'sample', root: resolve(import.meta.dirname, '../../EasyReasy.Plugins.Build'), shared: [], preset: {}, appStyles: {} },
  import.meta.dirname,
);
