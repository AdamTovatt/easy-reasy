import postcss from 'postcss';

// A character of a class is a letter, digit, hyphen or underscore, anything beyond ASCII, or escaped: by its code point in
// hexadecimal, with a space after it where the next could be read as part of it, or by a backslash alone.
const CLASS = /\.((?:\\[0-9a-f]{1,6}\s?|\\.|[\w-]|[^\x00-\x7f])+)/gi;
const ESCAPED = /\\(?:([0-9a-f]{1,6})\s?|(.))/gi;

/** The classes in the selectors of `css`, unescaped. */
export function classesInCss(css: string): string[] {
  const found: string[] = [];
  postcss.parse(css).walkRules((rule) => {
    found.push(...classesIn(rule.selector));
  });
  return found;
}

/** The classes in `selector`, unescaped. */
export function classesIn(selector: string): string[] {
  return [...selector.matchAll(CLASS)].map(([, name]) => unescaped(name));
}

function unescaped(name: string): string {
  return name.replace(ESCAPED, (_, codePoint: string | undefined, character: string) => (
    codePoint ? String.fromCodePoint(parseInt(codePoint, 16)) : character
  ));
}
