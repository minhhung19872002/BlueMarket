import { useQuery } from '@tanstack/react-query';
import { union } from '@/lib/endpoints';
import { unionOrdersApi } from './api';

/**
 * "Đặt hộ cho …" on the officer's own orders (M50, M51). The order DTOs carry no proxy information, so the officer's
 * latest proxy orders (GET /api/union/orders) give the member's name by order code. Members never see who ordered for them
 * (the order belongs to the officer) — backend gap, see the report.
 */
export function useProxyLabels(enabled = true): Map<string, string> {
  const me = useQuery({ queryKey: ['union-me'], queryFn: union.me, enabled, staleTime: 300_000 });
  const orders = useQuery({
    queryKey: ['union-orders', 'labels'],
    queryFn: () => unionOrdersApi.list('', 1, 100),
    enabled: enabled && me.data?.isOfficer === true,
    staleTime: 60_000,
  });
  return new Map((orders.data?.items ?? []).map((o) => [o.code, o.memberName]));
}
