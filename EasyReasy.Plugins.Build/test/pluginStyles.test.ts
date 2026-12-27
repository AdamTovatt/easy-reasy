import postcss from 'postcss';
import { describe, expect, it } from 'vitest';
import { classesInCss } from '../src/classesInCss.ts';
import { pluginStyles, withoutArbitraryProperties } from '../src/pluginStyles.ts';
import { sampleHost } from './sampleHost.ts';

async function stylesFor(classes: string, directives = '@tailwind components; @tailwind utilities;'): Promise<string> {
  return (await postcss([pluginStyles(sampleHost(), 'markdown', [{ raw: classes, extension: 'html' }]), withoutArbitraryProperties()]).process(directives, { from: undefined })).css;
}

describe('the styles of a plugin', () => {
  it('are the app\'s utilities under the plugin\'s prefix', async () => {
    const styles = await stylesFor('markdown-flex flex -markdown-mt-2 markdown-text-fg markdown-rounded-lg');

    expect(classesInCss(styles).sort()).toEqual(['-markdown-mt-2', 'markdown-flex', 'markdown-rounded-lg', 'markdown-text-fg']);
    expect(styles).toContain('var(--fg)');
    expect(styles).toContain('border-radius: 12px');
  });

  it('follow the app\'s dark theme, whose class has no prefix', async () => {
    const styles = await stylesFor('dark:markdown-hidden');

    expect(styles).toContain('[class~="dark"]');
    expect(styles).not.toContain('.markdown-dark');
  });

  it('leave out arbitrary properties, which get no prefix, and keep arbitrary values and variants', async () => {
    const styles = await stylesFor('[mask-type:luminance] md:[mask-type:alpha] markdown-w-[calc(1px+2px)] [&:hover]:markdown-flex');

    expect(classesInCss(styles).sort()).toEqual(['[&:hover]:markdown-flex', 'markdown-w-[calc(1px+2px)]']);
  });

  it('bring neither preflight nor the theme\'s variables', async () => {
    const styles = await stylesFor('markdown-flex', '@tailwind base; @tailwind utilities;');

    expect(styles).not.toContain('--fg:');
    expect(styles).not.toContain('line-height');
  });
});
