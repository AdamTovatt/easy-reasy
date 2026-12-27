import ts from 'typescript';

/** Whether the ES module `source` has a default export of its own, which `export *` leaves out. */
export function hasDefaultExport(fileName: string, source: string): boolean {
  return ts.createSourceFile(fileName, source, ts.ScriptTarget.Latest).statements.some((statement) => {
    if (ts.isExportAssignment(statement)) return !statement.isExportEquals;
    if (ts.isExportDeclaration(statement)) {
      const clause = statement.exportClause;
      if (!clause) return false;
      return ts.isNamedExports(clause) ? clause.elements.some(({ name }) => name.text === 'default') : clause.name.text === 'default';
    }
    return ts.canHaveModifiers(statement) && (ts.getModifiers(statement) ?? []).some(({ kind }) => kind === ts.SyntaxKind.DefaultKeyword);
  });
}
