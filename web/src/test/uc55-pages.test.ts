import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { describe, expect, it } from 'vitest';
import { UC_BY_PATH, ucOf } from '../components/UcBadge';

// Phase 15 A2 (HSMT UC55): the footer links every guide and policy of the customer care block, and the badge (used by
// tools/screenshots) tags those pages UC55
const UC55_PAGES = ['huong-dan-mua-hang', 'huong-dan-ban-hang', 'chinh-sach-tra-hang', 'chinh-sach-thanh-toan', 'chinh-sach-bao-hanh',
  'chinh-sach-quyen-rieng-tu'];

describe('UC55 pages', () => {
  const footer = readFileSync(join(__dirname, '..', 'components', 'Footer.tsx'), 'utf8');

  it('footer links the help center and all eight guide / policy pages (quyền riêng tư separate from bảo mật)', () => {
    expect(footer).toContain("to: '/tro-giup'");
    for (const slug of [...UC55_PAGES, 'chinh-sach-bao-mat', 'dieu-khoan-su-dung']) expect(footer).toContain(`to: '/trang/${slug}'`);
  });

  it('the guide and policy pages carry the UC55 badge, the other static pages stay UC54', () => {
    for (const slug of UC55_PAGES) expect(ucOf(`/trang/${slug}`, UC_BY_PATH)).toBe('UC55');
    expect(ucOf('/trang/gioi-thieu', UC_BY_PATH)).toBe('UC54');
    expect(ucOf('/tro-giup/tro-giup-huy-don', UC_BY_PATH)).toBe('UC55');
  });
});
