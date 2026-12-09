import { readFileSync } from 'node:fs'
import { join } from 'node:path'
import { describe, expect, it } from 'vitest'
import { contactKind, profileBody } from '../api/account'
import { UC_BY_PATH } from '../components/UcBadge'

// Phase 15 (HSMT UC08 "Sửa thông tin tài khoản"): the shop owner edits their own name, avatar, phone / email in the seller app
describe('seller account info', () => {
  it('sends a trimmed name and no empty date of birth', () => {
    expect(profileBody({ fullName: '  Nguyễn Văn A ', gender: 'Male', dateOfBirth: '' })).toEqual({ fullName: 'Nguyễn Văn A', gender: 'Male', dateOfBirth: null })
    expect(profileBody({ fullName: 'B', dateOfBirth: '1990-02-03' })).toEqual({ fullName: 'B', gender: null, dateOfBirth: '1990-02-03' })
  })

  it('asks for a code only for a phone number or an email', () => {
    expect(contactKind('0912 345 678')).toBe('phone')
    expect(contactKind('+84912345678')).toBe('phone')
    expect(contactKind('chu.shop@example.vn')).toBe('email')
    expect(contactKind('12345')).toBeNull()
    expect(contactKind('')).toBeNull()
  })

  it('is a route of the app, in the user menu, tagged UC08', () => {
    const app = readFileSync(join(__dirname, '..', 'App.tsx'), 'utf8')
    expect(app).toContain('<Route path="/thong-tin-tai-khoan" element={<AccountInfoPage />} />')
    expect(app).toContain("navigate('/thong-tin-tai-khoan')")
    expect(UC_BY_PATH['/thong-tin-tai-khoan']).toBe('UC08')
  })
})
