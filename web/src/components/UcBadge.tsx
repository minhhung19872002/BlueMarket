import { useQuery } from '@tanstack/react-query'
import { useLocation } from 'react-router-dom'
import { apiRequest } from '../api/http'

/**
 * SPEC 5: in the Demo environment (SITE.MODE = demo) every screen shows the HSMT use-case code in a corner, for the
 * screenshots matched against Chương V. Hidden on a live site.
 */
export const UC_BY_PATH: Record<string, string> = {
  '/': 'UC28 · UC30 · UC37 · UC38 · UC56',
  '/danh-muc': 'UC28',
  '/tim-kiem': 'UC29',
  '/tim-kiem-theo-anh': 'UC29',
  '/san-pham': 'UC31 · UC32 · UC33',
  '/shop': 'UC34',
  '/flash-sale': 'UC59',
  '/lp': 'UC64',
  '/trang': 'UC54',
  // UC55 guides and policies (the help center's pages); the other /trang pages (giới thiệu, bảo mật…) stay UC54
  '/trang/huong-dan-mua-hang': 'UC55',
  '/trang/huong-dan-ban-hang': 'UC55',
  '/trang/chinh-sach-tra-hang': 'UC55',
  '/trang/chinh-sach-thanh-toan': 'UC55',
  '/trang/chinh-sach-bao-hanh': 'UC55',
  '/trang/chinh-sach-quyen-rieng-tu': 'UC55',
  '/tro-giup': 'UC55',
  '/dang-nhap': 'UC39',
  '/quen-mat-khau': 'UC40',
  '/kich-hoat': 'UC40',
  '/ma-giam-gia': 'UC35',
  '/tin-tuc': 'UC36',
  '/dang-ky': 'UC40',
  '/tai-khoan/ho-so': 'UC41',
  '/tai-khoan/mat-khau': 'UC41',
  '/tai-khoan/dia-chi': 'UC42',
  '/tai-khoan/voucher': 'UC43',
  '/tai-khoan/mua-ho': 'UC53',
  '/tai-khoan/don-mua': 'UC44 – UC48',
  '/tai-khoan/tra-hang': 'UC49',
  '/yeu-thich': 'UC50',
  '/gio-hang': 'UC51',
  '/thanh-toan': 'UC52',
  '/chat': 'UC31 · UC34',
}

export const ucOf = (path: string, map: Record<string, string>): string | undefined => {
  const key = Object.keys(map).filter((p) => path === p || (p !== '/' && path.startsWith(`${p}/`))).sort((a, b) => b.length - a.length)[0]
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
