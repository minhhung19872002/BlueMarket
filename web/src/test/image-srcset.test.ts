import { describe, expect, it } from 'vitest';
import { findLines, sourceFiles } from './scan';

// Wave 9 (L295): an uploaded photo is stored at 200, 600 and 1200 px. An <img> that shows one without srcSet always
// downloads the width the API happened to name — on the home page six mall-brand fills fetched the 1200 px photo next to
// the 200 px one already shown, and chat / return thumbnails of 48–64 px did the same.
describe('uploaded photos', () => {
  it('every <img> of an uploaded photo offers the stored widths (srcSet) or names one (sizedImage)', () => {
    const files = sourceFiles(['.tsx']);
    const bare = findLines(files, /<img[^>]*src=\{imageOrPlaceholder\(/).filter((line) => !line.includes('srcSet='));
    expect(bare).toEqual([]);
  });
});
