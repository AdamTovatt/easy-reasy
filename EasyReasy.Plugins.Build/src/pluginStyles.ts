import type { AcceptedPlugin } from 'postcss';
import tailwindcss, { type Config } from 'tailwindcss';
import { classesIn } from './classesInCss.ts';
import type { PluginBuildHost } from './pluginHost.ts';

/**
 * The PostCSS plugin that writes the utilities of the plugin `id` found in `content`: the app's scales and colours under a
 * class prefix of the plugin's own (`markdown-` in `hover:markdown-flex`), so its utilities and the app's never meet.
 * The app marks its dark theme with the class `dark`. Preflight is off, and so are the preset's plugins, which write the
 * theme's variables: both are the app's to set once.
 */
export function pluginStyles(host: PluginBuildHost, id: string, content: Config['content']): AcceptedPlugin {
  return tailwindcss({
    presets: [{ ...host.preset, plugins: [] }],
    prefix: `${id}-`,
    // An attribute selector, because Tailwind puts the prefix before a class in the selector too.
    darkMode: ['variant', '&:is([class~="dark"] *)'],
    corePlugins: { preflight: false },
    content,
  });
}

/**
 * The PostCSS plugin that takes Tailwind's arbitrary properties (`[mask-type:luminance]`) out again. They get no prefix, so
 * the same one in the app would be overridden by the plugin's, and Tailwind makes one of anything that looks so, also in a
 * comment. One used as a class is refused with the app's other utilities.
 */
export function withoutArbitraryProperties(): AcceptedPlugin {
  return {
    postcssPlugin: 'without-arbitrary-properties',
    OnceExit(root) {
      root.walkRules((rule) => {
        if (classesIn(rule.selector).some((name) => /(?:^|:)!?\[[\w-]+:.*\]$/.test(name))) rule.remove();
      });
    },
  };
}
