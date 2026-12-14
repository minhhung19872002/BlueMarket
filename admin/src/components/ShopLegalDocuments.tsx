import { useState } from 'react'
import { App as AntApp, Button, Input, Modal, Space, Table, Tag, Typography } from 'antd'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { catalogApi, type LegalDocument } from '../api/catalog'
import { ApiError } from '../api/http'
import { formatDateTime } from '../lib/datetime'

const TYPE: Record<string, string> = {
  BusinessLicense: 'ĐKKD', FoodSafety: 'ATTP', Trademark: 'Nhãn hiệu', Distribution: 'Phân phối', ProductQuality: 'Công bố CL', Other: 'Khác',
}
const STATUS: Record<string, JSX.Element> = {
  Pending: <Tag color="gold">Chờ duyệt</Tag>, Approved: <Tag color="green">Đã duyệt</Tag>, Rejected: <Tag color="red">Từ chối</Tag>,
}

/** UC04 / UC08: the shop's legal papers in the shop drawer; files open through 5-minute signed links. */
const ShopLegalDocuments = ({ shopId, canReview }: { shopId: string; canReview: boolean }) => {
  const { message } = AntApp.useApp()
  const queryClient = useQueryClient()
  const [rejecting, setRejecting] = useState<LegalDocument | null>(null)
  const [reason, setReason] = useState('')
  // Signed URLs expire: never cache
  const docs = useQuery({ queryKey: ['shop-legal', shopId], queryFn: () => catalogApi.shopLegalDocuments(shopId), staleTime: 0, gcTime: 0 })
  const review = useMutation({
    mutationFn: (v: { id: string; approve: boolean; reason?: string }) => catalogApi.reviewLegalDocument(shopId, v.id, v.approve, v.reason),
    onSuccess: (r) => {
      void message.success(r.message)
      setRejecting(null)
      setReason('')
      void queryClient.invalidateQueries({ queryKey: ['shop-legal', shopId] })
    },
    onError: (e) => void message.error(e instanceof ApiError ? e.message : 'Thao tác thất bại.'),
  })
  return (
    <>
      <Typography.Title level={5} style={{ margin: 0 }}>Hồ sơ pháp lý</Typography.Title>
      <Table<LegalDocument> scroll={{ x: 'max-content' }} rowKey="id" size="small" pagination={false} loading={docs.isPending} dataSource={docs.data ?? []}
        locale={{ emptyText: 'Chưa có giấy tờ' }}
        columns={[
          { title: 'Loại', dataIndex: 'type', render: (v: string) => TYPE[v] ?? v },
          { title: 'Giấy tờ', render: (_, d) => <><span className="cell-main">{d.title}</span><span className="cell-sub">{d.number ?? ''}{d.expiresOn ? ` · HH ${d.expiresOn}` : ''}</span></> },
          { title: 'Trạng thái', render: (_, d) => <>{STATUS[d.status]}{d.rejectReason && <span className="cell-sub">{d.rejectReason}</span>}</> },
          { title: 'Gửi lúc', dataIndex: 'uploadedAt', render: (v: string) => formatDateTime(v) },
          {
            title: '', key: 'actions', align: 'right',
            render: (_, d) => (
              <Space size={4}>
                {d.fileUrl && <Button size="small" href={d.fileUrl} target="_blank" rel="noreferrer">Xem</Button>}
                {canReview && d.status === 'Pending' && (
                  <>
                    <Button size="small" type="primary" loading={review.isPending} onClick={() => review.mutate({ id: d.id, approve: true })}>Duyệt</Button>
                    <Button size="small" danger onClick={() => setRejecting(d)}>Từ chối</Button>
                  </>
                )}
              </Space>
            ),
          },
        ]} />
      <Modal open={!!rejecting} title={`Từ chối: ${rejecting?.title ?? ''}`} onCancel={() => setRejecting(null)} okText="Từ chối" cancelText="Huỷ"
        okButtonProps={{ danger: true, disabled: !reason.trim(), loading: review.isPending }}
        onOk={() => rejecting && review.mutate({ id: rejecting.id, approve: false, reason: reason.trim() })}>
        <Input.TextArea rows={3} placeholder="Lý do (cửa hàng sẽ thấy)" value={reason} onChange={(e) => setReason(e.target.value)} />
      </Modal>
    </>
  )
}

export default ShopLegalDocuments
