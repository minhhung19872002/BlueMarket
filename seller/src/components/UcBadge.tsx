
/**
 * HSMT use-case code of each screen (Chương V 3.2.1, STT 1–64). Not shown on screen (the on-screen badge was dropped
 * on 09/12/2026, SPEC 5): only the screenshot script uses it to name the images and build screenshots/INDEX.md.
 */
export const UC_BY_PATH: Record<string, string> = {
  '/dang-nhap': 'UC06',
  '/dang-ky-ban-hang': 'UC07',
  '/thiet-lap': 'UC08',
  '/trang-tri-shop': 'UC08',
  '/san-pham': 'UC09',
  '/danh-muc-shop': 'UC11',
  '/danh-muc/mau': 'UC13',
  '/ho-so-phap-ly': 'UC08',
  '/doi-tac': 'UC10',
  '/ban-tin': 'UC17',
  '/doi-mat-khau': 'UC08',
  '/thong-tin-tai-khoan': 'UC08',
  '/danh-muc/don-vi-tinh': 'UC14',
  '/danh-muc/ke-hang': 'UC15',
  '/danh-muc/size': 'UC16',
  '/tai-chinh': 'UC20 · UC21 · UC22',
  '/thu-chi': 'UC20 · UC21',
  '/cong-no': 'UC22',
  '/nhap-hang': 'UC23',
  '/xuat-ban': 'UC24',
  '/phieu-tra-hang': 'UC25',
  '/xuat-nhap-ton': 'UC26',
  '/thong-ke': 'UC27',
  '/kho-hang': 'UC23 · UC26',
  '/don-hang': 'UC24',
  '/tra-hang': 'UC25',
  '/phan-tich': 'UC27',
  '/tong-quan': 'UC27',
  '/ma-giam-gia': 'UC58',
  '/marketing': 'UC59',
}

export const ucOf = (path: string, map: Record<string, string>): string | undefined => {
  const key = Object.keys(map).filter((p) => path === p || path.startsWith(`${p}/`)).sort((a, b) => b.length - a.length)[0]
  return key ? map[key] : undefined
}
