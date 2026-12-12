// HSMT 3.2.6 (Phase 17 item 40): live events from the server over SignalR — new orders, shops waiting for review, OTP
// requests refused as abuse. Each one refreshes the lists it touches and shows a notice with the way to act on it.
import { App as AntApp, Button } from 'antd'
import { useQueryClient } from '@tanstack/react-query'
import { useLocation, useNavigate } from 'react-router-dom'
import { useRealtimeEvent } from '../lib/realtime'
import { P, can } from '../permissions'

export const LiveAlerts = ({ permissions }: { permissions: string[] }) => {
  const { notification } = AntApp.useApp()
  const queryClient = useQueryClient()
  const navigate = useNavigate()
  const location = useLocation()
  const go = (key: string, path: string) => () => {
    notification.destroy(key)
    navigate(path)
  }

  useRealtimeEvent<{ count: number }>('admin.orders.placed', ({ count }) => {
    void queryClient.invalidateQueries({ queryKey: ['admin-orders'] })
    void queryClient.invalidateQueries({ queryKey: ['overview'] })
    if (location.pathname === '/don-hang') return
    notification.info({
      key: 'orders-placed', placement: 'bottomRight',
      message: count === 1 ? 'Có đơn hàng mới' : `Có ${count} đơn hàng mới`,
      btn: <Button size="small" type="primary" onClick={go('orders-placed', '/don-hang')}>Xem đơn hàng</Button>,
    })
  }, can(permissions, P.OrderView))

  useRealtimeEvent<{ shopId: string; name: string }>('admin.shop.submitted', ({ shopId, name }) => {
    void queryClient.invalidateQueries({ queryKey: ['shops'] })
    notification.warning({
      key: `shop-${shopId}`, placement: 'bottomRight', duration: 0,
      message: 'Cửa hàng chờ duyệt',
      description: `${name} vừa gửi hồ sơ đăng ký.`,
      btn: <Button size="small" type="primary" onClick={go(`shop-${shopId}`, `/shop?xem=${shopId}`)}>Xem hồ sơ</Button>,
    })
  }, can(permissions, P.ShopReview))

  useRealtimeEvent<{ abuse: boolean }>('sms.changed', ({ abuse }) => {
    if (!abuse || location.pathname === '/giam-sat-sms') return
    notification.error({
      key: 'otp-abuse', placement: 'bottomRight',
      message: 'Yêu cầu OTP bất thường bị chặn',
      description: 'Có yêu cầu gửi OTP vượt hạn mức hoặc từ IP / khu vực bị chặn.',
      btn: <Button size="small" danger onClick={go('otp-abuse', '/giam-sat-sms')}>Mở Giám sát SMS</Button>,
    })
  }, can(permissions, P.SmsStats) || can(permissions, P.SmsMonitor))

  return null
}
