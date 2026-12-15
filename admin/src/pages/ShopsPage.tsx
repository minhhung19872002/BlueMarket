import { useEffect, useState } from 'react'
import { useSearchParams } from 'react-router-dom'
import { Alert, App as AntApp, Button, Checkbox, Descriptions, Drawer, Image, Input, Modal, Select, Space, Typography } from 'antd'
import { CheckOutlined, CloseOutlined, DeleteOutlined, EditOutlined, LockOutlined, PlusOutlined, ProfileOutlined, UnlockOutlined } from '@ant-design/icons'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { catalogApi, type ShopRow, type ShopStatus } from '../api/catalog'
import { ApiError } from '../api/http'
import { formatDateTime } from '../lib/datetime'
import { P, can } from '../permissions'
import { formatNumber } from '../lib/money'
import { SHOP_STATUS } from '../lib/status'
import ShopPenalties from '../components/ShopPenalties'
import CreateShopModal from '../components/CreateShopModal'
import EditShopModal from '../components/EditShopModal'
import ShopBranchesStaff from '../components/ShopBranchesStaff'
import ShopLegalDocuments from '../components/ShopLegalDocuments'
import { apiRequest } from '../api/http'
import DataTable from '../components/DataTable'
import RowActions from '../components/RowActions'
import StatusTag, { ToneTag } from '../components/StatusTag'

const STATUSES = Object.keys(SHOP_STATUS) as ShopStatus[]

const ShopsPage = ({ permissions }: { permissions: string[] }) => {
  const { message } = AntApp.useApp()
  const queryClient = useQueryClient()
  // UC04 Xem danh sách: every shop at first; "Chờ duyệt" is one choice of the filter (Phase 17 item 4)
  const [status, setStatus] = useState<ShopStatus | undefined>()
  const [search, setSearch] = useState('')
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(20)
  const [province, setProvince] = useState<string | undefined>()
  const [creating, setCreating] = useState(false)
  const [viewing, setViewing] = useState<string | null>(null)
  // ?xem={id}: opened from the "Cửa hàng chờ duyệt" notice (Phase 17 item 40)
  const [params, setParams] = useSearchParams()
  const linked = params.get('xem')
  useEffect(() => {
    if (!linked) return
    setViewing(linked)
    setParams((p) => { p.delete('xem'); return p }, { replace: true })
  }, [linked, setParams])
  const [editing, setEditing] = useState<string | null>(null)
  const [pending, setPending] = useState<{ action: 'reject' | 'lock' | 'identity'; id: string } | null>(null)
  const [reason, setReason] = useState('')

  const shops = useQuery({
    queryKey: ['shops', status, search, province, page, pageSize],
    queryFn: () => catalogApi.shops({ status, q: search, provinceCode: province, page, pageSize }),
  })
  const provinces = useQuery({
    queryKey: ['divisions'], staleTime: Infinity,
    queryFn: () => apiRequest<{ code: string; name: string }[]>('/admin-divisions'),
  })
  const provinceName = (code: string | null) => provinces.data?.find((p) => p.code === code)?.name ?? code
  // Signed KYC URLs expire after 5 minutes: never cache this query
  const detail = useQuery({ queryKey: ['shop', viewing], queryFn: () => catalogApi.shop(viewing!), enabled: !!viewing, staleTime: 0, gcTime: 0 })

  const refresh = (text: string) => {
    void message.success(text)
    setPending(null)
    setReason('')
    void queryClient.invalidateQueries({ queryKey: ['shops'] })
    void queryClient.invalidateQueries({ queryKey: ['shop'] })
  }
  const fail = (e: unknown) => void message.error(e instanceof ApiError ? e.fieldErrors[0]?.message ?? e.message : 'Thao tác thất bại.')
  const act = useMutation({
    mutationFn: (v: { id: string; action: 'approve' | 'reject' | 'lock' | 'unlock'; reason?: string }) => catalogApi.moderateShop(v.id, v.action, v.reason),
    onSuccess: (r) => refresh(r.message),
    onError: fail,
  })
  const identity = useMutation({
    mutationFn: (v: { id: string; approve: boolean; reason?: string }) => catalogApi.reviewLegalIdentity(v.id, v.approve, v.reason),
    onSuccess: (r) => refresh(r.message),
    onError: fail,
  })
  const remove = useMutation({
    mutationFn: (id: string) => catalogApi.deleteShop(id),
    onSuccess: (r) => { setViewing(null); refresh(r.message) },
    onError: fail,
  })
  const labels = useMutation({
    mutationFn: (v: { id: string; isMall: boolean; isPreferred: boolean }) => catalogApi.setLabels(v.id, v.isMall, v.isPreferred),
    onSuccess: (r) => refresh(r.message),
    onError: fail,
  })

  const d = detail.data
  const canReview = can(permissions, P.ShopReview)
  const canLock = can(permissions, P.ShopLock)
  return (
    <>
      <DataTable<ShopRow>
        header={{ title: 'Shop', description: 'Duyệt hồ sơ đăng ký bán hàng, gắn nhãn Mall / Yêu thích, khoá shop và quản lý điểm phạt' }}
        search={{ value: search, onSearch: (v) => { setSearch(v); setPage(1) }, placeholder: 'Tên shop, MST, chủ shop, SĐT', width: 280 }}
        filters={(
          <>
            <Select<ShopStatus> allowClear placeholder="Mọi trạng thái" style={{ width: 180 }} value={status} aria-label="Lọc theo trạng thái"
              onChange={(v) => { setStatus(v); setPage(1) }}
              options={STATUSES.map((v) => ({ value: v, label: SHOP_STATUS[v].label }))} />
            <Select allowClear showSearch optionFilterProp="label" placeholder="Mọi tỉnh / thành" style={{ width: 200 }} value={province}
              aria-label="Lọc theo tỉnh" onChange={(v) => { setProvince(v); setPage(1) }}
              options={(provinces.data ?? []).map((p) => ({ value: p.code, label: p.name }))} />
          </>
        )}
        actions={canReview ? <Button type="primary" icon={<PlusOutlined aria-hidden />} onClick={() => setCreating(true)}>Tạo cửa hàng</Button> : undefined}
        onReset={() => { setStatus('PendingReview'); setSearch(''); setProvince(undefined); setPage(1) }}
        rowKey="id"
        loading={shops.isPending}
        fetching={shops.isFetching && !shops.isPending}
        error={shops.error}
        dataSource={shops.data?.items}
        emptyText={status === 'PendingReview' ? 'Không có hồ sơ nào chờ duyệt' : 'Không có shop phù hợp'}
        paging={{ page, pageSize, total: shops.data?.totalCount, sizeChanger: true, onChange: (p, s) => { setPage(s !== pageSize ? 1 : p); setPageSize(s) } }}
        columns={[
          {
            title: 'Shop',
            render: (_, s) => (
              <Space size={6} wrap>
                <Typography.Link onClick={() => setViewing(s.id)}>{s.name}</Typography.Link>
                {s.type === 'Mall' && <ToneTag tone="error">Mall</ToneTag>}
                {s.isPreferred && <ToneTag tone="warning">Yêu thích</ToneTag>}
              </Space>
            ),
          },
          { title: 'Chủ shop', render: (_, s) => <><span className="cell-main">{s.ownerName}</span>{s.ownerPhone && <span className="cell-sub">{s.ownerPhone}</span>}</> },
          { title: 'MST / Tỉnh', render: (_, s) => <><span className="cell-main">{s.taxCode ?? '—'}</span><span className="cell-sub">{provinceName(s.provinceCode) ?? ''}</span></> },
          { title: 'Sản phẩm', dataIndex: 'productCount', align: 'right', render: (v: number) => formatNumber(v) },
          { title: 'Trạng thái', dataIndex: 'status', render: (v: ShopStatus) => <StatusTag map={SHOP_STATUS} value={v} /> },
          { title: 'Đăng ký', dataIndex: 'createdAt', render: (v: string) => <span className="cell-nowrap">{formatDateTime(v)}</span> },
          {
            title: '', key: 'actions', align: 'right',
            render: (_, s) => (
              <RowActions name={s.name}
                primary={s.status === 'PendingReview' && canReview
                  ? <Button size="small" type="primary" icon={<ProfileOutlined aria-hidden />} onClick={() => setViewing(s.id)}>Xem hồ sơ</Button>
                  : <Button size="small" onClick={() => setViewing(s.id)}>Chi tiết</Button>}
                items={[
                  { key: 'edit', icon: <EditOutlined aria-hidden />, label: 'Sửa', testId: 'edit-shop', hidden: !canReview, onClick: () => setEditing(s.id) },
                  { key: 'approve', icon: <CheckOutlined aria-hidden />, label: 'Duyệt', hidden: !(s.status === 'PendingReview' && canReview),
                    confirm: { title: `Duyệt shop ${s.name}?`, content: 'Nên xem hồ sơ định danh trước khi duyệt.', okText: 'Duyệt' },
                    onClick: () => act.mutateAsync({ id: s.id, action: 'approve' }).catch(() => undefined) },
                  { key: 'unlock', icon: <UnlockOutlined aria-hidden />, label: 'Mở khoá', hidden: !(s.status === 'Locked' && canLock),
                    onClick: () => act.mutate({ id: s.id, action: 'unlock' }) },
                  // Both open the reason dialog: the reason is the confirmation
                  { key: 'reject', icon: <CloseOutlined aria-hidden />, label: 'Từ chối hồ sơ', danger: true, hidden: !(s.status === 'PendingReview' && canReview),
                    onClick: () => setPending({ action: 'reject', id: s.id }) },
                  { key: 'lock', icon: <LockOutlined aria-hidden />, label: 'Khoá shop', danger: true,
                    // L290: only a shop that is selling can be locked (the server refuses the rest)
                    hidden: !((s.status === 'Active' || s.status === 'Vacation') && canLock),
                    onClick: () => setPending({ action: 'lock', id: s.id }) },
                  { key: 'delete', icon: <DeleteOutlined aria-hidden />, label: 'Xoá', danger: true, testId: 'delete-shop', hidden: !canLock,
                    confirm: { title: `Xoá cửa hàng ${s.name}?`, content: 'Chỉ xoá được cửa hàng chưa có đơn hàng / chứng từ; cửa hàng đã giao dịch hãy dùng "Khoá shop".', okText: 'Xoá' },
                    onClick: () => remove.mutateAsync(s.id).catch(() => undefined) },
                ]} />
            ),
          },
        ]}
      />

      <Drawer title={d?.name} open={!!viewing} onClose={() => setViewing(null)} width={720}>
        {d && (
          <Space direction="vertical" style={{ width: '100%' }}>
            {d.rejectReason && <Alert type="warning" showIcon message={`Lần trước bị từ chối: ${d.rejectReason}`} />}
            {d.lockReason && <Alert type="error" showIcon message={`Bị khoá: ${d.lockReason}`} />}
            <Descriptions column={1} size="small" bordered>
              <Descriptions.Item label="Trạng thái"><StatusTag map={SHOP_STATUS} value={d.status} /></Descriptions.Item>
              <Descriptions.Item label="Chủ shop">{d.ownerName} {d.ownerPhone}</Descriptions.Item>
              <Descriptions.Item label="Loại">{d.type}</Descriptions.Item>
              <Descriptions.Item label="Địa chỉ lấy hàng">{d.warehouse ? `${d.warehouse.contactName} · ${d.warehouse.phone} · ${d.warehouse.address}` : '—'}</Descriptions.Item>
              <Descriptions.Item label="Tài khoản nhận tiền">{d.bankName ? `${d.bankName} ****${d.bankAccountLast4}` : '—'}</Descriptions.Item>
              <Descriptions.Item label="Mô tả">{d.description || '—'}</Descriptions.Item>
            </Descriptions>
            {d.kyc && (
              <>
                <Typography.Title level={5}>Hồ sơ định danh</Typography.Title>
                <Descriptions column={1} size="small" bordered>
                  <Descriptions.Item label="Tên pháp lý">{d.kyc.legalName}</Descriptions.Item>
                  {d.kyc.idCardNumberMasked && <Descriptions.Item label="Số CCCD">{d.kyc.idCardNumberMasked}</Descriptions.Item>}
                  {d.kyc.taxCode && <Descriptions.Item label="Mã số thuế">{d.kyc.taxCode}</Descriptions.Item>}
                </Descriptions>
                {d.kyc.identityChangeRequestedAt && (
                  <Alert type="warning" showIcon data-testid="identity-change"
                    message={`Shop xin đổi thông tin pháp lý: ${d.kyc.pendingLegalName}${d.kyc.pendingTaxCode ? ` · MST ${d.kyc.pendingTaxCode}` : ''}`}
                    description={`Gửi lúc ${formatDateTime(d.kyc.identityChangeRequestedAt)}. Đối chiếu với giấy chứng nhận đăng ký kinh doanh trước khi duyệt.`}
                    action={canReview && (
                      <Space direction="vertical">
                        <Button size="small" type="primary" loading={identity.isPending} onClick={() => identity.mutate({ id: d.id, approve: true })}>Duyệt</Button>
                        <Button size="small" danger onClick={() => setPending({ action: 'identity', id: d.id })}>Từ chối</Button>
                      </Space>
                    )} />
                )}
                <Typography.Text type="secondary">Ảnh giấy tờ mở qua liên kết ký có hạn 5 phút.</Typography.Text>
                <Image.PreviewGroup>
                  <Space wrap>
                    {[d.kyc.idCardFrontUrl, d.kyc.idCardBackUrl].filter((u): u is string => !!u).map((u) => (
                      <Image key={u} src={u} width={220} data-testid="kyc-image" />
                    ))}
                  </Space>
                </Image.PreviewGroup>
                {d.kyc.businessLicenseUrl && <a href={d.kyc.businessLicenseUrl} target="_blank" rel="noreferrer">Xem giấy phép kinh doanh</a>}
              </>
            )}
            <Space wrap>
              {canReview && <Button icon={<EditOutlined aria-hidden />} onClick={() => setEditing(d.id)}>Sửa</Button>}
              {d.status === 'PendingReview' && can(permissions, P.ShopReview) && (
                <>
                  <Button type="primary" onClick={() => act.mutate({ id: d.id, action: 'approve' })}>Duyệt</Button>
                  <Button onClick={() => setPending({ action: 'reject', id: d.id })}>Từ chối</Button>
                </>
              )}
              {(d.status === 'Active' || d.status === 'Vacation') && can(permissions, P.ShopLock) && (
                <Button danger onClick={() => setPending({ action: 'lock', id: d.id })}>Khoá shop</Button>
              )}
              {d.status === 'Locked' && can(permissions, P.ShopLock) && <Button onClick={() => act.mutate({ id: d.id, action: 'unlock' })}>Mở khoá</Button>}
            </Space>
            {can(permissions, P.ShopLabel) && (d.status === 'Active' || d.status === 'Vacation') && (
              <Space>
                <Checkbox checked={d.type === 'Mall'} onChange={(e) => labels.mutate({ id: d.id, isMall: e.target.checked, isPreferred: d.isPreferred })}>Chợ Tết Mall</Checkbox>
                <Checkbox checked={d.isPreferred} onChange={(e) => labels.mutate({ id: d.id, isMall: d.type === 'Mall', isPreferred: e.target.checked })}>Shop yêu thích</Checkbox>
              </Space>
            )}
            <ShopLegalDocuments shopId={d.id} canReview={canReview} />
            <ShopBranchesStaff shopId={d.id} canEdit={canReview} />
            {d.status !== 'PendingReview' && <ShopPenalties shopId={d.id} canEdit={can(permissions, P.ShopPenalty)} />}
          </Space>
        )}
      </Drawer>

      <EditShopModal shopId={editing} onClose={() => setEditing(null)} />
      <CreateShopModal open={creating} onClose={() => setCreating(false)} onCreated={() => void queryClient.invalidateQueries({ queryKey: ['shops'] })} />

      <Modal title={pending?.action === 'lock' ? 'Khoá shop' : pending?.action === 'identity' ? 'Từ chối đổi thông tin pháp lý' : 'Từ chối hồ sơ'}
        open={!!pending} onCancel={() => setPending(null)}
        okText="Xác nhận" cancelText="Huỷ" okButtonProps={{ danger: true, disabled: !reason.trim(), loading: act.isPending || identity.isPending }}
        onOk={() => {
          if (!pending) return
          if (pending.action === 'identity') identity.mutate({ id: pending.id, approve: false, reason })
          else act.mutate({ id: pending.id, action: pending.action, reason })
        }}>
        <Input.TextArea rows={3} placeholder="Lý do (chủ shop sẽ nhận được)" value={reason} onChange={(e) => setReason(e.target.value)} />
      </Modal>
    </>
  )
}

export default ShopsPage
