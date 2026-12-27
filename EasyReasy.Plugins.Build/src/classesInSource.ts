import ts from 'typescript';

/** The operators whose expression can come to either side: `a || b`, `a ?? b` and, as part of the text, `a + b`. */
const COMES_TO_EITHER_SIDE: ReadonlySet<ts.SyntaxKind> = new Set([ts.SyntaxKind.BarBarToken, ts.SyntaxKind.QuestionQuestionToken, ts.SyntaxKind.PlusToken]);

/**
 * The classes named in a module's JSX (`className`, and any other property ending in it) and in its calls to `cn`,
 * which joins classes. In an expression those are the strings it can come to, not those it compares or looks up by.
 */
export function classesInSource(fileName: string, source: string): string[] {
  const found: string[] = [];

  function joinsClasses(call: ts.CallExpression): boolean {
    return call.expression.getText() === 'cn';
  }

  function collect(node: ts.Node): void {
    if (ts.isTypeNode(node)) return;

    if (ts.isStringLiteralLike(node) || ts.isTemplateHead(node) || ts.isTemplateMiddleOrTemplateTail(node)) {
      found.push(...node.text.split(/\s+/).filter(Boolean));
    } else if (ts.isConditionalExpression(node)) {
      visit(node.condition);
      collect(node.whenTrue);
      collect(node.whenFalse);
    } else if (ts.isBinaryExpression(node)) {
      const operator = node.operatorToken.kind;
      if (COMES_TO_EITHER_SIDE.has(operator)) {
        collect(node.left);
        collect(node.right);
      } else if (operator === ts.SyntaxKind.AmpersandAmpersandToken) {
        visit(node.left);
        collect(node.right);
      } else {
        visit(node.left);
        visit(node.right);
      }
    } else if (ts.isElementAccessExpression(node)) {
      const variants = node.expression;
      if (ts.isObjectLiteralExpression(variants)) {
        for (const each of variants.properties) {
          if (ts.isPropertyAssignment(each)) collect(each.initializer);
          else visit(each);
        }
      } else {
        collect(variants);
      }
      visit(node.argumentExpression);
    } else if (ts.isCallExpression(node) && !joinsClasses(node)) {
      // `['a', 'b'].join(' ')` comes to what it is called on.
      collect(node.expression);
      node.arguments.forEach(visit);
    } else {
      // The keys of `cn({ key: on, other })`; a quoted one is a string above.
      if (ts.isPropertyAssignment(node) && ts.isIdentifier(node.name)) found.push(node.name.text);
      if (ts.isShorthandPropertyAssignment(node)) found.push(node.name.text);
      ts.forEachChild(node, collect);
    }
  }

  function visit(node: ts.Node): void {
    if (ts.isJsxAttribute(node) && /classname$/i.test(node.name.getText()) && node.initializer) collect(node.initializer);
    else if (ts.isCallExpression(node) && joinsClasses(node)) node.arguments.forEach(collect);
    else ts.forEachChild(node, visit);
  }

  // By its extension: read as TSX, a .ts file's `<string>x` would hide what follows it.
  visit(ts.createSourceFile(fileName, source, ts.ScriptTarget.Latest, true));
  return found;
}
