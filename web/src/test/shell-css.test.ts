import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { describe, expect, it } from 'vitest';
import { SRC_ROOT, stripComments } from './scan';

// The header and footer are on every page, but components/ui/ui.css comes only with the pages that use the UI kit (a
// lazily loaded chunk). A shared sh-* class the shell uses must be defined in a stylesheet every page loads — else a page
// opened directly (say /tai-khoan/voucher) showed the image-search button's screen-reader label across the header.
const SHELL = ['components/Header.tsx', 'components/Footer.tsx'];
const ALWAYS_LOADED = ['index.css', 'App.css', 'components/Header.css', 'components/Footer.css'];

const read = (file: string) => stripComments(readFileSync(join(SRC_ROOT, file), 'utf8'));

describe('shell styles', () => {
  it('every sh-* class of the header and footer is defined in a stylesheet loaded on every page', () => {
    const css = ALWAYS_LOADED.map(read).join('\n');
    const missing = SHELL.flatMap((file) =>
      [...new Set([...read(file).matchAll(/(?<![\w-])(sh-[a-z0-9-]+)/g)].map((m) => m[1]))]
        .filter((cls) => !new RegExp(`\\.${cls}(?![a-z0-9-])`).test(css))
        .map((cls) => `${file}: .${cls}`),
    );
    expect(missing).toEqual([]);
  });
});
