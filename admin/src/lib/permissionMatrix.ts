import type { Permission } from '../api/admin'

/**
 * UC02 "Phân quyền cho nhóm quyền": the permission catalogue laid out as a matrix — one row per module (phân hệ), one
 * column per kind of action. Codes read MODULE.OBJECT.ACTION; the action picks the column.
 * TODO-CONFIRM (Q35): the HSMT lists Xem / Thêm / Sửa / Xoá / Duyệt / In / Xuất; permissions are not split that finely
 * (MANAGE covers add / edit / delete, printing and exporting come with the right to view).
 */
export const ACTION_COLUMNS = [
  { key: 'view', title: 'Xem (in, xuất)', actions: ['VIEW'] },
  { key: 'manage', title: 'Thêm / sửa / xoá', actions: ['MANAGE', 'UPDATE', 'GRANT'] },
  { key: 'approve', title: 'Duyệt / xử lý', actions: ['REVIEW', 'APPROVE', 'RESOLVE', 'RECONCILE', 'MODERATE', 'INTERVENE'] },
  { key: 'lock', title: 'Khoá / phạt', actions: ['LOCK', 'BAN', 'PENALTY'] },
  { key: 'other', title: 'Khác', actions: [] as string[] },
] as const

export type ActionColumn = (typeof ACTION_COLUMNS)[number]['key']

export interface MatrixRow {
  module: string
  cells: Record<ActionColumn, Permission[]>
}

export const columnOf = (code: string): ActionColumn => {
  const action = code.split('.').slice(2).join('.')
  return ACTION_COLUMNS.find((c) => (c.actions as readonly string[]).includes(action))?.key ?? 'other'
}

/** Rows in the catalogue's order of first appearance; every permission lands in exactly one cell. */
export const buildMatrix = (catalog: Permission[]): MatrixRow[] => {
  const rows = new Map<string, MatrixRow>()
  for (const p of catalog) {
    let row = rows.get(p.module)
    if (!row) {
      row = { module: p.module, cells: { view: [], manage: [], approve: [], lock: [], other: [] } }
      rows.set(p.module, row)
    }
    row.cells[columnOf(p.code)].push(p)
  }
  return [...rows.values()]
}

/** Tick or untick a set of codes ("chọn tất cả" of a row, a column or the whole matrix). */
export const toggleAll = (value: string[], codes: string[], on: boolean): string[] =>
  on ? [...new Set([...value, ...codes])] : value.filter((c) => !codes.includes(c))

/** State of a group checkbox: all / some / none of its codes ticked. */
export const groupState = (value: string[], codes: string[]) => {
  const n = codes.filter((c) => value.includes(c)).length
  return { checked: codes.length > 0 && n === codes.length, indeterminate: n > 0 && n < codes.length }
}

const fold = (v: string) => v.normalize('NFD').replace(/[̀-ͯ]/g, '').replace(/đ/g, 'd').replace(/Đ/g, 'D').toLowerCase()

/** UC02 "Tìm kiếm" nhóm quyền: case- and accent-insensitive match on code, name and description (L226). */
export const filterRoles = <T extends { code: string; name: string; description: string }>(roles: readonly T[], query: string): T[] => {
  const q = fold(query.trim())
  return q ? roles.filter((r) => [r.code, r.name, r.description].some((v) => fold(v ?? '').includes(q))) : [...roles]
}
