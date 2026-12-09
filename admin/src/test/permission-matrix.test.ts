import { describe, expect, it } from 'vitest'
import { buildMatrix, columnOf, filterRoles, groupState, toggleAll } from '../lib/permissionMatrix'

const catalog = [
  { code: 'SHOP.SHOP.VIEW', module: 'Shop', name: 'Xem shop' },
  { code: 'SHOP.SHOP.REVIEW', module: 'Shop', name: 'Duyệt shop' },
  { code: 'SHOP.SHOP.LOCK', module: 'Shop', name: 'Khoá shop' },
  { code: 'SHOP.SHOP.LABEL', module: 'Shop', name: 'Cấp nhãn' },
  { code: 'PROMO.VOUCHER.MANAGE', module: 'Khuyến mãi', name: 'Voucher' },
  { code: 'SYS.PARAMETER.UPDATE', module: 'Hệ thống', name: 'Sửa tham số' },
]

describe('UC02 permission matrix', () => {
  it('puts each code under the column of its action', () => {
    expect(columnOf('SHOP.SHOP.VIEW')).toBe('view')
    expect(columnOf('PROMO.VOUCHER.MANAGE')).toBe('manage')
    expect(columnOf('SYS.PARAMETER.UPDATE')).toBe('manage')
    expect(columnOf('SALES.DISPUTE.RESOLVE')).toBe('approve')
    expect(columnOf('CATALOG.PRODUCT.BAN')).toBe('lock')
    expect(columnOf('IAM.USER.RESET_PASSWORD')).toBe('other')
  })

  it('keeps one row per module in catalogue order and loses no permission', () => {
    const rows = buildMatrix(catalog)
    expect(rows.map((r) => r.module)).toEqual(['Shop', 'Khuyến mãi', 'Hệ thống'])
    expect(rows[0].cells.lock.map((p) => p.code)).toEqual(['SHOP.SHOP.LOCK'])
    expect(rows.flatMap((r) => Object.values(r.cells).flat()).length).toBe(catalog.length)
  })

  it('selects and clears a whole row or column, and reports partial selection', () => {
    const shop = ['SHOP.SHOP.VIEW', 'SHOP.SHOP.REVIEW']
    const on = toggleAll(['PROMO.VOUCHER.MANAGE', 'SHOP.SHOP.VIEW'], shop, true)
    expect(on.sort()).toEqual(['PROMO.VOUCHER.MANAGE', 'SHOP.SHOP.REVIEW', 'SHOP.SHOP.VIEW'])
    expect(toggleAll(on, shop, false)).toEqual(['PROMO.VOUCHER.MANAGE'])
    expect(groupState(['SHOP.SHOP.VIEW'], shop)).toEqual({ checked: false, indeterminate: true })
    expect(groupState(shop, shop)).toEqual({ checked: true, indeterminate: false })
  })
})

describe('UC02 role search (L226)', () => {
  const roles = [
    { code: 'TLD_ADMIN', name: 'Cán bộ TLĐ', description: 'Xem toàn bộ dữ liệu' },
    { code: 'CRM_MANAGER', name: 'Cán bộ CRM', description: 'Khuyến mãi, chiến dịch' },
    { code: 'SHOP_OWNER', name: 'Chủ cửa hàng', description: '' },
  ]
  it('matches code, name and description without accents or case', () => {
    expect(filterRoles(roles, 'tld').map((r) => r.code)).toEqual(['TLD_ADMIN'])
    expect(filterRoles(roles, 'cua hang').map((r) => r.code)).toEqual(['SHOP_OWNER'])
    expect(filterRoles(roles, 'CHIEN DICH').map((r) => r.code)).toEqual(['CRM_MANAGER'])
    expect(filterRoles(roles, '  ')).toHaveLength(3)
    expect(filterRoles(roles, 'khong co')).toEqual([])
  })
})
