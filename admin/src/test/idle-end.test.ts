import { describe, expect, it } from 'vitest';
import { ApiError, idleEndNotice } from '../api/http';

// ATTT 2.1b (Phase 17 item 35): the server closed an idle session — the page says why the user must sign in again
describe('idle session end notice', () => {
  it('names the idle timeout only when the server gave it as the reason', () => {
    const idle = new ApiError(401, 'Phiên đăng nhập đã kết thúc do không thao tác. Vui lòng đăng nhập lại.', [], { reason: 'SESSION_IDLE_TIMEOUT' });
    expect(idleEndNotice(idle)).toBe('Phiên đăng nhập đã kết thúc do không thao tác. Vui lòng đăng nhập lại.');
    expect(idleEndNotice(new ApiError(401, 'Phiên đăng nhập đã hết hạn.'))).toBeNull();
    expect(idleEndNotice(new Error('network'))).toBeNull();
  });
});
