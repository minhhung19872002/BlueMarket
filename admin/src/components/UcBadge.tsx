
/**
 * HSMT use-case code of each screen (Chương V 3.2.1, STT 1–64). Not shown on screen (the on-screen badge was dropped
 * on 09/12/2026, SPEC 5): only the screenshot script uses it to name the images and build screenshots/INDEX.md.
 */
export const UC_BY_PATH: Record<string, string> = {
  '/dang-nhap': 'UC01 · UC57',
  '/chinh-sach-bao-mat': 'UC01',
  '/xac-thuc-2-lop': 'UC01',
  '/doi-mat-khau': 'UC01',
  '/vai-tro': 'UC02',
  '/nguoi-dung': 'UC02 · UC03',
  '/doan-vien': 'UC40',
  '/doan-vien/import': 'Mục 8',
  '/ban-giao-du-lieu': 'Mục 11',
  '/shop': 'UC04',
  '/shop-lien-ket': 'UC05',
  '/duyet-san-pham': 'UC09',
  '/nganh-hang': 'UC11',
  '/danh-muc-chung': 'UC13',
  '/noi-dung': 'UC17 · UC18 · UC19',
  '/voucher': 'UC58',
  '/phieu-qua-tang': 'UC43',
  '/crm/khach-hang': 'UC60',
  '/crm/trang-thai': 'UC61',
  '/crm/hang': 'UC62',
  '/crm/flash-sale': 'UC59',
  '/crm/chien-dich': 'UC63',
  '/crm/landing-page': 'UC64',
  '/marketing': 'UC59',
  '/ban-tin': 'UC17',
  '/cskh': 'UC55',
  '/nhat-ky': 'ATTT 3.1',
}

export const ucOf = (path: string, map: Record<string, string>): string | undefined => {
  const key = Object.keys(map).filter((p) => path === p || path.startsWith(`${p}/`)).sort((a, b) => b.length - a.length)[0]
  return key ? map[key] : undefined
}
