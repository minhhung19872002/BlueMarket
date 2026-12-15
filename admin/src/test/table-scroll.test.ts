import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { describe, expect, it } from 'vitest';
import { rel, SRC_ROOT, sourceFiles, stripComments } from './scan';

// L285: a hand-written antd <Table> without `scroll` grows wider than a 375 px phone and drags the whole page sideways
// (live sweep 14/12/2026: 11 admin screens, /viec-nen even at 768 px). Every table scrolls inside its own box, like
// DataTable does with scroll={{ x: 'max-content' }}.

/** The props of every `<Table …>` / `<Table …/>` opening tag, with its line. */
export function tableTags(src: string): { line: number; props: string }[] {
  const out: { line: number; props: string }[] = [];
  const re = /<Table(?=[\s>/<])/g;
  for (let m = re.exec(src); m; m = re.exec(src)) {
    let depth = 0, i = m.index + 6, quote: string | null = null;
    // <Table<Row> …>: skip the type argument
    if (src[i] === '<') { let d = 0; for (; i < src.length; i++) { if (src[i] === '<') d++; else if (src[i] === '>' && --d === 0) { i++; break; } } }
    for (; i < src.length; i++) {
      const c = src[i];
      if (quote) { if (c === quote && src[i - 1] !== '\\') quote = null; continue; }
      if (c === '"' || c === "'" || c === '`') quote = c;
      else if (c === '{') depth++;
      else if (c === '}') depth--;
      else if (c === '>' && depth === 0) break;
    }
    out.push({ line: src.slice(0, m.index).split('\n').length, props: src.slice(m.index, i) });
  }
  return out;
}

describe('wide tables', () => {
  it('every antd Table scrolls inside its own box (scroll prop)', () => {
    const offenders = sourceFiles(['.tsx']).flatMap((file) =>
      tableTags(stripComments(readFileSync(file, 'utf8')))
        .filter((t) => !/\bscroll=/.test(t.props))
        .map((t) => `${rel(file)}:${t.line}`));
    expect(offenders).toEqual([]);
  });

  it('the page header buttons wrap on a phone', () => {
    const css = readFileSync(join(SRC_ROOT, 'App.css'), 'utf8');
    expect(css).toMatch(/\.page-header-actions\s+\.ant-space\s*\{[^}]*flex-wrap:\s*wrap/);
  });
});

// L286: a fixed inline width of 300 px or more, plus the page and card padding, is wider than a 375 px phone; a row of
// controls in a Space or a card header must wrap instead of pushing the page sideways
describe('narrow screens', () => {
  it('a fixed inline width of 300 px or more also caps at 100 %', () => {
    const offenders = sourceFiles(['.tsx']).flatMap((file) =>
      stripComments(readFileSync(file, 'utf8')).split('\n').flatMap((line, i) =>
        [...line.matchAll(/style=\{\{([^}]*)\}\}/g)]
          .filter((m) => Number(/(?<![\w-])width: ?(\d+)/i.exec(m[1])?.[1] ?? 0) >= 300 && !/maxWidth/.test(m[1]))
          .map(() => `${rel(file)}:${i + 1}`)));
    expect(offenders).toEqual([]);
  });

  it('rows of controls and card headers wrap', () => {
    const css = readFileSync(join(SRC_ROOT, 'App.css'), 'utf8');
    expect(css).toMatch(/\.ant-space-horizontal[^{]*\{[^}]*flex-wrap:\s*wrap/);
    expect(css).toMatch(/\.ant-card-head-wrapper[^{]*\{[^}]*flex-wrap:\s*wrap/);
  });

  // Wave 9 (/cskh at 375 px): a scrolling Segmented inside a Space only scrolls if its Space item may shrink
  it('a scrolling Segmented inside a Space is held to the screen width', () => {
    const css = readFileSync(join(SRC_ROOT, 'App.css'), 'utf8');
    expect(css).toMatch(/\.ant-space-item:has\(> \.segmented-scroll\)\s*\{[^}]*max-width:\s*100%[^}]*min-width:\s*0/);
  });
});
