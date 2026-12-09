// M50 – the tabs of "Đơn mua" (UC44–UC49). UC44 "Chờ xác nhận" and UC45 "Chờ lấy hàng" are separate tabs (Phase 15).
import type { OrderTab } from '@/lib/types';
import type { OrderCounts } from './api';

// Labels are translation keys, resolved at render time
export const ORDER_TABS: { key: OrderTab; label: string }[] = [
  { key: 'All', label: 'orders.list.tabs.all' },
  { key: 'PendingConfirm', label: 'orders.list.tabs.pendingConfirm' },
  { key: 'AwaitingPickup', label: 'orders.list.tabs.awaitingPickup' },
  { key: 'Shipping', label: 'orders.list.tabs.shipping' },
  { key: 'Completed', label: 'orders.list.tabs.completed' },
  { key: 'Cancelled', label: 'orders.list.tabs.cancelled' },
  { key: 'Returns', label: 'orders.list.tabs.returns' },
];

// Badges on the tabs that wait on someone
export const COUNTED: Partial<Record<OrderTab, keyof OrderCounts>> = {
  PendingConfirm: 'pendingConfirm', AwaitingPickup: 'awaitingPickup', Shipping: 'shipping',
};

const VALID_TABS: OrderTab[] = ['All', 'AwaitingPayment', 'PendingConfirm', 'AwaitingPickup', 'Shipping', 'Completed', 'Cancelled', 'Returns'];

/** ?tab= of a shortcut, notification or deep link → the tab to open. The old shared tab (Processing) opens "Chờ xác nhận". */
export function tabFromParam(param?: string): OrderTab {
  if (param === 'Processing') return 'PendingConfirm';
  return VALID_TABS.includes(param as OrderTab) ? (param as OrderTab) : 'All';
}
