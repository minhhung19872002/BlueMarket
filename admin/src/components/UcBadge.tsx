import { useQuery } from '@tanstack/react-query'
import { useLocation } from 'react-router-dom'
import { apiRequest } from '../api/http'

/**
 * SPEC 5: in the Demo environment (SITE.MODE = demo) every screen shows the HSMT use-case code in a corner, for the
 * screenshots matched against Chương V. Hidden on a live site.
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

const UcBadge = ({ map = UC_BY_PATH, path }: { map?: Record<string, string>; path?: string }) => {
  const location = useLocation()
  const site = useQuery({
    queryKey: ['site'],
    queryFn: () => apiRequest<{ mode?: string }>('/site', { auth: false }),
    staleTime: 3_600_000,
  })
  const uc = ucOf(path ?? location.pathname, map)
  if (site.data?.mode !== 'demo' || !uc) return null
  return (
    <div className="uc-badge" data-testid="uc-badge" aria-hidden="true">
      {uc}
    </div>
  )
}

export default UcBadge
