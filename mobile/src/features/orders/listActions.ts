/**
 * The buttons on an order card of "Đơn mua". The list has no per-order actions from the server, so they follow the server's
 * rules for the status (BuyerOrderFeatures.Actions): "Đã nhận hàng" only once delivered (the order cannot go from "Đang giao"
 * straight to "Hoàn thành"), a review only once completed, a return from delivered on (the server checks the window and any
 * open request). L303: the card offered "Đã nhận hàng" on a shipping order and "Đánh giá" on a delivered one — both a 409.
 */
export type ListAction = 'cancel' | 'chat' | 'received' | 'review' | 'again' | 'return';

export function listActions(status: string, placedForMe = false): ListAction[] {
  if (placedForMe) return []; // Q44: the union officer who placed it acts on it
  switch (status) {
    case 'PendingPayment':
    case 'PendingConfirmation':
    case 'ReadyToShip':
      return ['cancel', 'chat'];
    case 'Delivered':
      return ['received', 'return', 'again'];
    case 'Completed':
      return ['review', 'again', 'return'];
    case 'Cancelled':
      return ['again'];
    default:
      return [];
  }
}
