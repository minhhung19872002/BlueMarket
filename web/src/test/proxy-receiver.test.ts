import { describe, expect, it } from 'vitest';
import { receiverBody, receiverProblem, type TypedReceiver } from '../components/ProxyReceiverForm';

// Phase 15 (HSMT UC53 "Thay đổi thông tin người mua hộ, nhận hộ"): the web checkout takes a receiver typed in, like the app (Q45)
const ok: TypedReceiver = { receiverName: ' Chị Lan ', phone: '+84 912 345 678', provinceCode: '01', wardCode: '00004', street: ' Thôn 3 ' };

describe('typed proxy receiver', () => {
  it('is usable once name, phone, province, ward and street are there', () => {
    expect(receiverProblem(ok)).toBeNull();
    expect(receiverProblem({ ...ok, receiverName: ' ' })).toMatch(/họ tên/);
    expect(receiverProblem({ ...ok, phone: '12' })).toMatch(/điện thoại/);
    expect(receiverProblem({ ...ok, wardCode: '' })).toMatch(/Phường\/Xã/);
    expect(receiverProblem({ ...ok, street: '' })).toMatch(/địa chỉ cụ thể/);
  });

  it('is sent trimmed with a 0xxxxxxxxx phone, the shape the checkout API takes', () => {
    expect(receiverBody(ok)).toEqual({ receiverName: 'Chị Lan', phone: '0912345678', provinceCode: '01', wardCode: '00004', street: 'Thôn 3' });
  });
});
