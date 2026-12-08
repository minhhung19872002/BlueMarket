import { describe, expect, it } from 'vitest'
import { UC_BY_PATH, ucOf } from '../components/UcBadge'

describe('UC badge (SPEC 5, Demo only)', () => {
  it('picks the longest matching route prefix', () => {
    expect(ucOf('/nguoi-dung', UC_BY_PATH)).toBe('UC02 · UC03')
    expect(ucOf('/shop/123', UC_BY_PATH)).toBe('UC04')
    expect(ucOf('/shop-lien-ket', UC_BY_PATH)).toBe('UC05')
    expect(ucOf('/shopping', UC_BY_PATH)).toBeUndefined()
    expect(ucOf('/', UC_BY_PATH)).toBeUndefined()
  })
})
