/** Refuses a plugin for a reason its author can do something about: `buildPlugin` writes the message alone. */
export class PluginRefusedError extends Error {
  override name = 'PluginRefusedError';
}
