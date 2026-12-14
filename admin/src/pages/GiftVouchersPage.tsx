import { useState } from 'react'
import {
  App as AntApp, Button, Card, Col, DatePicker, Descriptions, Drawer, Form, Input, InputNumber, Modal, Popconfirm, Radio, Row, Select, Space, Statistic,
  Switch, Table, Tabs, Tag,
} from 'antd'
import { PlusOutlined } from '@ant-design/icons'
import dayjs from 'dayjs'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { ApiError } from '../api/http'
import {
  BATCH_STATUS_LABEL, giftApi, VOUCHER_STATUS_LABEL,
  type GiftBatchInput, type GiftBatchRow, type GiftBatchStatus, type GiftIssueResult, type GiftIssueTarget, type GiftSettlement, type GiftShopRow,
  type GiftVoucherRow, type GiftVoucherStatus,
} from '../api/gift'
import { catalogApi } from '../api/catalog'
import { membersApi } from '../api/members'
import { saveBlob } from '../api/platform'
import { addDaysIso, formatDate, formatDateTime, formatIsoDay, vnTodayIso } from '../lib/datetime'
import { formatNumber, formatPrice } from '../lib/money'
import DataTable from '../components/DataTable'

const errorText = (e: unknown) => (e instanceof ApiError ? e.fieldErrors[0]?.message ?? e.message : 'Không lưu được.')
const STATUS_COLOR: Record<GiftBatchStatus, string> = { Draft: 'default', Issued: 'green', Revoked: 'red' }
const VOUCHER_COLOR: Record<GiftVoucherStatus, string> = { Active: 'green', Used: 'blue', Revoked: 'red' }

type Draft = GiftBatchInput & { id?: string; status?: GiftBatchStatus; shopOptions?: { value: string; label: string }[]; issuedCount?: number }

const emptyDraft = (): Draft => ({
  name: '', description: null, faceValue: 500_000, validFrom: dayjs().toISOString(), validTo: dayjs().add(60, 'day').toISOString(),
  multiUse: true, shopIds: [], notifySms: false, maxVouchers: null,
})

/** "x / trần" khi đợt có trần số phiếu. */
const issuedOf = (issued: number, max: number | null) => (max == null ? formatNumber(issued) : `${formatNumber(issued)} / ${formatNumber(max)}`)

/** Đợt phát hành: tạo / sửa (nháp), phát hành theo danh sách, đơn vị công đoàn hoặc toàn bộ; thu hồi. */
const BatchesTab = ({ canManage, onOpenVouchers }: { canManage: boolean; onOpenVouchers: (batchId: string) => void }) => {
  const { message } = AntApp.useApp()
  const queryClient = useQueryClient()
  const [keyword, setKeyword] = useState('')
  const [status, setStatus] = useState<GiftBatchStatus | undefined>()
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(20)
  const [draft, setDraft] = useState<Draft | null>(null)
  const [shopSearch, setShopSearch] = useState('')
  const [issuing, setIssuing] = useState<GiftBatchRow | null>(null)
  const [target, setTarget] = useState<GiftIssueTarget>('List')
  const [identifiers, setIdentifiers] = useState('')
  const [orgIds, setOrgIds] = useState<string[]>([])
  const [orgSearch, setOrgSearch] = useState('')
  const [result, setResult] = useState<GiftIssueResult | null>(null)
  const [revoking, setRevoking] = useState<GiftBatchRow | null>(null)
  const [reason, setReason] = useState('')
  const [detail, setDetail] = useState<string | null>(null)

  const batches = useQuery({ queryKey: ['gift-batches', keyword, status, page, pageSize], queryFn: () => giftApi.batches({ keyword, status, page, pageSize }) })
  const shops = useQuery({
    queryKey: ['gift-shops', shopSearch], enabled: !!draft,
    queryFn: () => catalogApi.shops({ q: shopSearch, status: 'Active', page: 1, pageSize: 30 }),
  })
  const orgs = useQuery({
    queryKey: ['gift-orgs', orgSearch], enabled: target === 'Organizations' && !!issuing,
    queryFn: () => membersApi.unions({ keyword: orgSearch, isActive: true, page: 1, pageSize: 50 }),
  })
  const batch = useQuery({ queryKey: ['gift-batch', detail], enabled: !!detail, queryFn: () => giftApi.batch(detail!) })
  const refresh = () => void queryClient.invalidateQueries({ queryKey: ['gift-batches'] })

  const save = useMutation({
    mutationFn: (d: Draft) => giftApi.saveBatch(d.id, {
      name: d.name, description: d.description, faceValue: d.faceValue, validFrom: d.validFrom,
      validTo: d.validTo, multiUse: d.multiUse, shopIds: d.shopIds, notifySms: d.notifySms, maxVouchers: d.maxVouchers,
    }),
    onSuccess: (r) => { void message.success(r.message); setDraft(null); refresh() },
    onError: (e) => void message.error(errorText(e)),
  })
  const remove = useMutation({
    mutationFn: giftApi.deleteBatch,
    onSuccess: (r) => { void message.success(r.message); refresh() },
    onError: (e) => void message.error(errorText(e)),
  })
  const issue = useMutation({
    mutationFn: () => giftApi.issue(issuing!.id, {
      target,
      identifiers: target === 'List' ? identifiers.split(/[\s,;]+/).filter(Boolean) : undefined,
      organizationIds: target === 'Organizations' ? orgIds : undefined,
    }),
    onSuccess: (r) => { void message.success(r.message); setResult(r.data); refresh() },
    onError: (e) => void message.error(errorText(e)),
  })
  const revoke = useMutation({
    mutationFn: () => giftApi.revokeBatch(revoking!.id, reason),
    onSuccess: (r) => { void message.success(r.message); setRevoking(null); setReason(''); refresh() },
    onError: (e) => void message.error(errorText(e)),
  })
  const shopOptions = [...(draft?.shopOptions ?? []), ...(shops.data?.items ?? []).map((s) => ({ value: s.id, label: s.name }))]
    .filter((o, i, all) => all.findIndex((x) => x.value === o.value) === i)

  const edit = async (row: GiftBatchRow) => {
    const b = await giftApi.batch(row.id)
    setDraft({
      id: b.id, status: b.status, name: b.name, description: b.description, faceValue: b.faceValue, validFrom: b.validFrom, validTo: b.validTo,
      multiUse: b.multiUse, shopIds: b.shops.map((s) => s.id), notifySms: b.notifySms, shopOptions: b.shops.map((s) => ({ value: s.id, label: s.name })),
      maxVouchers: b.maxVouchers, issuedCount: b.issuedCount,
    })
  }
  const locked = !!draft?.status && draft.status !== 'Draft'

  return (
    <>
      <DataTable<GiftBatchRow>
        header={{ title: 'Đợt phát hành phiếu quà tặng', description: 'TLĐ phát hành phiếu quà tặng Công đoàn cho đoàn viên; đoàn viên thanh toán bằng phiếu sau khi xác thực OTP' }}
        search={{ value: keyword, onSearch: (v) => { setKeyword(v); setPage(1) }, placeholder: 'Mã hoặc tên đợt', width: 240 }}
        filters={(
          <Select allowClear placeholder="Trạng thái" style={{ width: 160 }} value={status}
            options={Object.entries(BATCH_STATUS_LABEL).map(([value, label]) => ({ value, label }))}
            onChange={(v?: GiftBatchStatus) => { setStatus(v); setPage(1) }} />
        )}
        actions={canManage && <Button type="primary" icon={<PlusOutlined aria-hidden />} onClick={() => setDraft(emptyDraft())}>Tạo đợt phát hành</Button>}
        onReset={() => { setKeyword(''); setStatus(undefined); setPage(1) }}
        rowKey="id"
        loading={batches.isPending}
        fetching={batches.isFetching && !batches.isPending}
        error={batches.error}
        dataSource={batches.data?.items}
        emptyText="Chưa có đợt phát hành"
        paging={{ page, pageSize, total: batches.data?.totalCount, sizeChanger: true, onChange: (p, s) => { setPage(s !== pageSize ? 1 : p); setPageSize(s) } }}
        columns={[
          { title: 'Mã', dataIndex: 'code', render: (v: string, b) => <a onClick={() => setDetail(b.id)}>{v}</a> },
          { title: 'Tên đợt', dataIndex: 'name' },
          { title: 'Mệnh giá', dataIndex: 'faceValue', align: 'right', render: (v: number) => formatPrice(v) },
          { title: 'Hiệu lực', key: 'valid', render: (_, b) => `${formatDate(b.validFrom)} – ${formatDate(b.validTo)}` },
          { title: 'Cách dùng', dataIndex: 'multiUse', render: (v: boolean) => (v ? 'Nhiều lần' : 'Một lần') },
          { title: 'Phạm vi', dataIndex: 'shopCount', render: (v: number) => (v === 0 ? 'Mọi cửa hàng' : `${v} cửa hàng`) },
          { title: 'Đã phát', dataIndex: 'issuedCount', align: 'right', render: (v: number, b) => `${issuedOf(v, b.maxVouchers)} · ${formatPrice(b.issuedValue)}` },
          { title: 'Trạng thái', dataIndex: 'status', render: (v: GiftBatchStatus) => <Tag color={STATUS_COLOR[v]}>{BATCH_STATUS_LABEL[v]}</Tag> },
          {
            title: '', key: 'actions', align: 'right',
            render: (_, b) => (
              <Space>
                <Button size="small" onClick={() => onOpenVouchers(b.id)}>Phiếu</Button>
                {canManage && b.status !== 'Revoked' && <Button size="small" onClick={() => void edit(b)}>Sửa</Button>}
                {canManage && b.status !== 'Revoked' && (
                  <Button size="small" type="primary"
                    onClick={() => { setIssuing(b); setResult(null); setIdentifiers(''); setOrgIds([]); setTarget('List') }}>Phát hành</Button>
                )}
                {canManage && b.status === 'Draft' && (
                  <Popconfirm title={`Xoá đợt "${b.name}"?`} okText="Xoá" cancelText="Không" onConfirm={() => remove.mutateAsync(b.id).catch(() => undefined)}>
                    <Button size="small" danger>Xoá</Button>
                  </Popconfirm>
                )}
                {canManage && b.status === 'Issued' && <Button size="small" danger data-confirm="dialog" onClick={() => setRevoking(b)}>Thu hồi</Button>}
              </Space>
            ),
          },
        ]}
      />

      <Modal open={!!draft} width={640} title={draft?.id ? 'Sửa đợt phát hành' : 'Tạo đợt phát hành'} onCancel={() => setDraft(null)} okText="Lưu" cancelText="Đóng"
        okButtonProps={{ loading: save.isPending, disabled: !draft?.name.trim() }} onOk={() => draft && save.mutate(draft)}>
        {draft && (
          <Form layout="vertical">
            {locked && <p>Đợt đã phát hành: chỉ sửa được tên, mô tả, gia hạn và tuỳ chọn gửi SMS.</p>}
            <Form.Item label="Tên đợt" required>
              <Input value={draft.name} maxLength={200} onChange={(e) => setDraft({ ...draft, name: e.target.value })} />
            </Form.Item>
            <Form.Item label="Mô tả">
              <Input.TextArea rows={2} maxLength={2000} value={draft.description ?? ''} onChange={(e) => setDraft({ ...draft, description: e.target.value || null })} />
            </Form.Item>
            <Space size="large" wrap>
              <Form.Item label="Mệnh giá (₫)" required>
                <InputNumber<number> min={1000} step={10000} style={{ width: 180 }} disabled={locked} value={draft.faceValue}
                  formatter={(v) => formatNumber(Number(v ?? 0))} parser={(v) => Number((v ?? '').replace(/\D/g, ''))}
                  onChange={(v) => setDraft({ ...draft, faceValue: v ?? 0 })} />
              </Form.Item>
              <Form.Item label="Số phiếu tối đa" extra={draft.maxVouchers == null ? 'Để trống: không giới hạn'
                : `Ngân sách tối đa ${formatPrice(draft.maxVouchers * draft.faceValue)}${draft.issuedCount ? ` · đã phát ${formatNumber(draft.issuedCount)}` : ''}`}>
                <InputNumber<number> min={Math.max(1, draft.issuedCount ?? 0)} max={10_000_000} style={{ width: 180 }} value={draft.maxVouchers}
                  placeholder="Không giới hạn" data-testid="gift-batch-max"
                  formatter={(v) => (v == null ? '' : formatNumber(Number(v)))} parser={(v) => Number((v ?? '').replace(/\D/g, ''))}
                  onChange={(v) => setDraft({ ...draft, maxVouchers: v ?? null })} />
              </Form.Item>
              <Form.Item label="Hiệu lực" required>
                <DatePicker.RangePicker showTime format="HH:mm DD/MM/YYYY" allowClear={false}
                  disabled={[locked, false]} value={[dayjs(draft.validFrom), dayjs(draft.validTo)]}
                  onChange={(v) => v?.[0] && v[1] && setDraft({ ...draft, validFrom: v[0].toISOString(), validTo: v[1].toISOString() })} />
              </Form.Item>
            </Space>
            <Form.Item label="Cách dùng" extra="Một lần: dùng cho một đơn, phần còn lại không dùng tiếp. Nhiều lần: trừ dần đến hết số dư.">
              <Radio.Group disabled={locked} value={draft.multiUse} onChange={(e) => setDraft({ ...draft, multiUse: e.target.value as boolean })}
                options={[{ value: true, label: 'Dùng nhiều lần đến hết số dư' }, { value: false, label: 'Dùng một lần' }]} />
            </Form.Item>
            <Form.Item label="Cửa hàng áp dụng" extra="Để trống: mọi cửa hàng tham gia chương trình">
              <Select mode="multiple" showSearch filterOption={false} onSearch={setShopSearch} disabled={locked} value={draft.shopIds}
                options={shopOptions} loading={shops.isFetching} placeholder="Tìm cửa hàng"
                onChange={(v: string[]) => setDraft({ ...draft, shopIds: v, shopOptions: shopOptions.filter((o) => v.includes(o.value)) })} />
            </Form.Item>
            <Form.Item label="Gửi SMS báo cho đoàn viên khi phát hành" extra="Mỗi đoàn viên một tin, tính vào hạn mức SMS">
              <Switch checked={draft.notifySms} onChange={(v) => setDraft({ ...draft, notifySms: v })} />
            </Form.Item>
          </Form>
        )}
      </Modal>

      <Modal open={!!issuing} width={600} title={`Phát hành: ${issuing?.name ?? ''}`} onCancel={() => setIssuing(null)} cancelText="Đóng" okText="Phát hành"
        okButtonProps={{ loading: issue.isPending, disabled: (target === 'List' && !identifiers.trim()) || (target === 'Organizations' && orgIds.length === 0) }}
        onOk={() => issue.mutate()}>
        <Form layout="vertical">
          <Form.Item label="Đối tượng">
            <Radio.Group value={target} onChange={(e) => setTarget(e.target.value as GiftIssueTarget)}
              options={[
                { value: 'List', label: 'Danh sách SĐT / mã đoàn viên' },
                { value: 'Organizations', label: 'Theo đơn vị công đoàn' },
                { value: 'All', label: 'Toàn bộ đoàn viên' },
              ]} />
          </Form.Item>
          {target === 'List' && (
            <Form.Item label="Số điện thoại hoặc mã đoàn viên" extra="Mỗi dòng một giá trị (dán từ Excel), tối đa 50.000">
              <Input.TextArea rows={6} value={identifiers} onChange={(e) => setIdentifiers(e.target.value)} />
            </Form.Item>
          )}
          {target === 'Organizations' && (
            <Form.Item label="Đơn vị công đoàn" extra="Gồm cả các đơn vị cấp dưới">
              <Select mode="multiple" showSearch filterOption={false} onSearch={setOrgSearch} value={orgIds} onChange={setOrgIds} loading={orgs.isFetching}
                options={(orgs.data?.items ?? []).map((o) => ({ value: o.id, label: `${o.name} (${o.code})` }))} placeholder="Tìm đơn vị" />
            </Form.Item>
          )}
          <p>
            Chỉ đoàn viên đủ điều kiện, tài khoản không bị khoá và đã được công đoàn xác minh (hoặc do công đoàn nhập) mới nhận phiếu;
            mỗi đoàn viên một phiếu của đợt này.
          </p>
          {result && (
            <Descriptions size="small" column={2} bordered>
              <Descriptions.Item label="Đã phát hành">{formatNumber(result.issued)} phiếu · {formatPrice(result.issuedValue)}</Descriptions.Item>
              <Descriptions.Item label="Đã có từ trước">{formatNumber(result.alreadyHad)}</Descriptions.Item>
              <Descriptions.Item label="Không đủ điều kiện">{formatNumber(result.ineligible)}</Descriptions.Item>
              <Descriptions.Item label="Không tìm thấy">{result.notFound.length ? result.notFound.join(', ') : '—'}</Descriptions.Item>
            </Descriptions>
          )}
        </Form>
      </Modal>

      <Modal open={!!revoking} title={`Thu hồi đợt "${revoking?.name ?? ''}"`} okText="Thu hồi" cancelText="Đóng"
        okButtonProps={{ danger: true, loading: revoke.isPending, disabled: !reason.trim() }}
        onCancel={() => setRevoking(null)} onOk={() => revoke.mutate()}>
        <p>Mọi phiếu của đợt không dùng được nữa; số tiền đã thanh toán cho các đơn trước đó không bị ảnh hưởng.</p>
        <Input.TextArea rows={3} maxLength={500} value={reason} onChange={(e) => setReason(e.target.value)} placeholder="Lý do thu hồi" />
      </Modal>

      <Drawer open={!!detail} width={560} title={batch.data ? `${batch.data.code} · ${batch.data.name}` : 'Đợt phát hành'} onClose={() => setDetail(null)}>
        {batch.data && (
          <Descriptions column={1} size="small" bordered>
            <Descriptions.Item label="Mệnh giá">{formatPrice(batch.data.faceValue)}</Descriptions.Item>
            <Descriptions.Item label="Hiệu lực">{formatDateTime(batch.data.validFrom)} – {formatDateTime(batch.data.validTo)}</Descriptions.Item>
            <Descriptions.Item label="Phạm vi">{batch.data.shops.length === 0 ? 'Mọi cửa hàng' : batch.data.shops.map((s) => s.name).join(', ')}</Descriptions.Item>
            <Descriptions.Item label="Đã phát hành">{issuedOf(batch.data.issuedCount, batch.data.maxVouchers)} phiếu · {formatPrice(batch.data.issuedValue)}</Descriptions.Item>
            {batch.data.maxVouchers != null && (
              <Descriptions.Item label="Còn phát được">
                {formatNumber(Math.max(0, batch.data.maxVouchers - batch.data.issuedCount))} phiếu ·{' '}
                {formatPrice(Math.max(0, batch.data.maxVouchers - batch.data.issuedCount) * batch.data.faceValue)}
              </Descriptions.Item>
            )}
            <Descriptions.Item label="Đã dùng">{formatNumber(batch.data.usedCount)} phiếu ({formatNumber(batch.data.fullyUsedCount)} dùng hết)</Descriptions.Item>
            <Descriptions.Item label="Thanh toán bằng phiếu">{formatPrice(batch.data.spent)}</Descriptions.Item>
            <Descriptions.Item label="Hoàn lại phiếu">{formatPrice(batch.data.refunded)}</Descriptions.Item>
            <Descriptions.Item label="Số dư còn lại">{formatPrice(batch.data.remaining)}</Descriptions.Item>
            {batch.data.revokeReason && <Descriptions.Item label="Lý do thu hồi">{batch.data.revokeReason}</Descriptions.Item>}
          </Descriptions>
        )}
      </Drawer>
    </>
  )
}

/** Phiếu của một đợt (hoặc mọi đợt): tra cứu theo mã / SĐT / tên, lịch sử dùng, thu hồi từng phiếu. */
const VouchersTab = ({ canManage, batchId }: { canManage: boolean; batchId?: string }) => {
  const { message } = AntApp.useApp()
  const queryClient = useQueryClient()
  const [keyword, setKeyword] = useState('')
  const [status, setStatus] = useState<GiftVoucherStatus | undefined>()
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(20)
  const [historyOf, setHistoryOf] = useState<GiftVoucherRow | null>(null)
  const vouchers = useQuery({
    queryKey: ['gift-vouchers', batchId, keyword, status, page, pageSize],
    queryFn: () => giftApi.vouchers({ batchId, keyword, status, page, pageSize }),
  })
  const history = useQuery({ queryKey: ['gift-history', historyOf?.id], enabled: !!historyOf, queryFn: () => giftApi.history(historyOf!.id) })
  const revoke = useMutation({
    mutationFn: giftApi.revokeVoucher,
    onSuccess: (r) => { void message.success(r.message); void queryClient.invalidateQueries({ queryKey: ['gift-vouchers'] }) },
    onError: (e) => void message.error(errorText(e)),
  })
  return (
    <>
      <DataTable<GiftVoucherRow>
        header={{ title: 'Phiếu quà tặng', description: batchId ? 'Phiếu của đợt đang chọn' : 'Mọi phiếu đã phát hành' }}
        search={{ value: keyword, onSearch: (v) => { setKeyword(v); setPage(1) }, placeholder: 'Mã phiếu, SĐT, mã đoàn viên, họ tên', width: 300 }}
        filters={(
          <Select allowClear placeholder="Trạng thái" style={{ width: 160 }} value={status}
            options={Object.entries(VOUCHER_STATUS_LABEL).map(([value, label]) => ({ value, label }))}
            onChange={(v?: GiftVoucherStatus) => { setStatus(v); setPage(1) }} />
        )}
        onReset={() => { setKeyword(''); setStatus(undefined); setPage(1) }}
        rowKey="id"
        loading={vouchers.isPending}
        fetching={vouchers.isFetching && !vouchers.isPending}
        error={vouchers.error}
        dataSource={vouchers.data?.items}
        emptyText="Không có phiếu phù hợp"
        paging={{ page, pageSize, total: vouchers.data?.totalCount, sizeChanger: true, onChange: (p, s) => { setPage(s !== pageSize ? 1 : p); setPageSize(s) } }}
        columns={[
          { title: 'Mã phiếu', dataIndex: 'code' },
          { title: 'Đoàn viên', dataIndex: 'ownerName', render: (v: string, r) => <>{v}<br /><small>{r.ownerPhoneMasked}{r.memberCode && ` · ${r.memberCode}`}</small></> },
          { title: 'Công đoàn', dataIndex: 'unionName', render: (v: string | null) => v ?? '—' },
          { title: 'Số dư', dataIndex: 'balance', align: 'right', render: (v: number, r) => `${formatPrice(v)} / ${formatPrice(r.faceValue)}` },
          { title: 'Hạn dùng', dataIndex: 'expiresAt', render: (v: string) => formatDateTime(v) },
          { title: 'Trạng thái', dataIndex: 'status', render: (v: GiftVoucherStatus) => <Tag color={VOUCHER_COLOR[v]}>{VOUCHER_STATUS_LABEL[v]}</Tag> },
          {
            title: '', key: 'actions', align: 'right',
            render: (_, r) => (
              <Space>
                <Button size="small" onClick={() => setHistoryOf(r)}>Lịch sử</Button>
                {canManage && r.status !== 'Revoked' && (
                  <Popconfirm title={`Thu hồi phiếu ${r.code}?`} okText="Thu hồi" cancelText="Không" onConfirm={() => revoke.mutateAsync(r.id).catch(() => undefined)}>
                    <Button size="small" danger>Thu hồi</Button>
                  </Popconfirm>
                )}
              </Space>
            ),
          },
        ]}
      />
      <Drawer open={!!historyOf} width={560} title={`Lịch sử phiếu ${historyOf?.code ?? ''}`} onClose={() => setHistoryOf(null)}>
        <Table scroll={{ x: 'max-content' }} rowKey="id" size="small" loading={history.isFetching} dataSource={history.data} pagination={false} locale={{ emptyText: 'Chưa sử dụng' }}
          columns={[
            { title: 'Thời gian', dataIndex: 'createdAt', render: (v: string) => formatDateTime(v) },
            { title: 'Số tiền', dataIndex: 'amount', align: 'right', render: (v: number, t) => `${t.kind === 'Spend' ? '−' : '+'}${formatPrice(v)}` },
            {
              title: 'Nội dung', dataIndex: 'note',
              render: (v: string, t) => <>{v}{t.shopName && <><br /><small>{t.shopName}</small></>}{t.placedByOfficer && <Tag>Mua hộ</Tag>}</>,
            },
          ]} />
      </Drawer>
    </>
  )
}

/** Đối soát: giá trị phiếu đã dùng theo cửa hàng và kỳ, lập kỳ đối soát, đánh dấu đã thanh toán, xuất Excel. */
const SettlementTab = ({ canManage }: { canManage: boolean }) => {
  const { message } = AntApp.useApp()
  const queryClient = useQueryClient()
  const today = vnTodayIso()
  const [range, setRange] = useState({ from: addDaysIso(today, -7), to: addDaysIso(today, -1) })
  const [keyword, setKeyword] = useState('')
  const [paidFilter, setPaidFilter] = useState<boolean | undefined>(false)
  const [page, setPage] = useState(1)
  const [paying, setPaying] = useState<GiftSettlement | null>(null)
  const [reference, setReference] = useState('')
  const report = useQuery({ queryKey: ['gift-shop-report', range, keyword], queryFn: () => giftApi.shopReport({ ...range, keyword }) })
  const settlements = useQuery({ queryKey: ['gift-settlements', paidFilter, page], queryFn: () => giftApi.settlements({ isPaid: paidFilter, page, pageSize: 20 }) })
  const refresh = () => {
    void queryClient.invalidateQueries({ queryKey: ['gift-settlements'] })
    void queryClient.invalidateQueries({ queryKey: ['gift-shop-report'] })
  }
  const create = useMutation({
    mutationFn: () => giftApi.createSettlements(range.from, range.to),
    onSuccess: (r) => { void message.success(r.message); refresh() },
    onError: (e) => void message.error(errorText(e)),
  })
  const pay = useMutation({
    mutationFn: () => giftApi.markPaid(paying!.id, reference),
    onSuccess: (r) => { void message.success(r.message); setPaying(null); setReference(''); refresh() },
    onError: (e) => void message.error(errorText(e)),
  })
  const exportFile = async () => {
    try {
      saveBlob(await giftApi.exportShopReport(range.from, range.to), `doi-soat-phieu-qua-tang-${range.from}-${range.to}.xlsx`)
    } catch (e) {
      void message.error(errorText(e))
    }
  }
  return (
    <>
      <Card title="Giá trị phiếu quà tặng đã dùng theo cửa hàng" extra={(
        <Space wrap>
          <DatePicker.RangePicker format="DD/MM/YYYY" allowClear={false} value={[dayjs(range.from), dayjs(range.to)]}
            onChange={(v) => v?.[0] && v[1] && setRange({ from: v[0].format('YYYY-MM-DD'), to: v[1].format('YYYY-MM-DD') })} />
          <Input.Search allowClear placeholder="Tên cửa hàng / MST" style={{ width: 200 }} onSearch={setKeyword} />
          <Button onClick={() => void exportFile()}>Xuất Excel</Button>
          {canManage && <Button type="primary" loading={create.isPending} onClick={() => create.mutate()}>Lập kỳ đối soát</Button>}
        </Space>
      )}>
        {report.data && (
          <Row gutter={16} style={{ marginBottom: 12 }}>
            <Col span={6}><Statistic title="Số đơn" value={report.data.orders} /></Col>
            <Col span={6}><Statistic title="Thanh toán bằng phiếu" value={formatPrice(report.data.spent)} /></Col>
            <Col span={6}><Statistic title="Hoàn lại phiếu" value={formatPrice(report.data.refunded)} /></Col>
            <Col span={6}><Statistic title="Giá trị đối soát" value={formatPrice(report.data.net)} /></Col>
          </Row>
        )}
        <Table<GiftShopRow> scroll={{ x: 'max-content' }} rowKey="shopId" size="small" loading={report.isFetching} dataSource={report.data?.rows} pagination={{ pageSize: 20 }}
          columns={[
            { title: 'Cửa hàng', dataIndex: 'shopName' },
            { title: 'MST', dataIndex: 'taxCode', render: (v: string | null) => v ?? '—' },
            { title: 'Số đơn', dataIndex: 'orders', align: 'right' },
            { title: 'Đã dùng', dataIndex: 'spent', align: 'right', render: (v: number) => formatPrice(v) },
            { title: 'Hoàn lại', dataIndex: 'refunded', align: 'right', render: (v: number) => formatPrice(v) },
            { title: 'Đối soát', dataIndex: 'net', align: 'right', render: (v: number) => formatPrice(v) },
            {
              title: 'Kỳ', key: 'st',
              render: (_, r) => (r.settlementId ? (r.settlementPaid ? <Tag color="green">Đã thanh toán</Tag> : <Tag color="gold">Chờ thanh toán</Tag>) : '—'),
            },
          ]} />
      </Card>
      <Card title="Các kỳ đối soát" style={{ marginTop: 16 }} extra={(
        <Select style={{ width: 180 }} value={paidFilter === undefined ? 'all' : String(paidFilter)}
          options={[{ value: 'false', label: 'Chờ thanh toán' }, { value: 'true', label: 'Đã thanh toán' }, { value: 'all', label: 'Tất cả' }]}
          onChange={(v: string) => { setPaidFilter(v === 'all' ? undefined : v === 'true'); setPage(1) }} />
      )}>
        <Table<GiftSettlement> scroll={{ x: 'max-content' }} rowKey="id" size="small" loading={settlements.isFetching} dataSource={settlements.data?.items}
          pagination={{ current: page, pageSize: 20, total: settlements.data?.totalCount, onChange: setPage }}
          columns={[
            { title: 'Cửa hàng', dataIndex: 'shopName' },
            { title: 'Kỳ', key: 'period', render: (_, s) => `${formatIsoDay(s.periodFrom)} – ${formatIsoDay(s.periodTo)}` },
            { title: 'Số đơn', dataIndex: 'orders', align: 'right' },
            { title: 'Giá trị', dataIndex: 'net', align: 'right', render: (v: number) => formatPrice(v) },
            {
              title: 'Trạng thái', key: 'paid',
              render: (_, s) => (s.isPaid
                ? <Tag color="green" title={s.paymentReference ?? undefined}>Đã thanh toán {s.paidAt && formatDate(s.paidAt)}</Tag>
                : <Tag color="gold">Chờ thanh toán</Tag>),
            },
            {
              title: '', key: 'a', align: 'right',
              render: (_, s) => canManage && !s.isPaid && <Button size="small" onClick={() => setPaying(s)}>Đánh dấu đã thanh toán</Button>,
            },
          ]} />
      </Card>
      <Modal open={!!paying} title={`Thanh toán kỳ đối soát · ${paying?.shopName ?? ''}`} okText="Xác nhận" cancelText="Đóng"
        okButtonProps={{ loading: pay.isPending, disabled: !reference.trim() }} onCancel={() => setPaying(null)} onOk={() => pay.mutate()}>
        <p>Giá trị: <strong>{paying && formatPrice(paying.net)}</strong></p>
        <Input value={reference} maxLength={100} onChange={(e) => setReference(e.target.value)} placeholder="Số chứng từ / mã giao dịch chuyển khoản" />
      </Modal>
    </>
  )
}

/** Báo cáo cho TLĐ: phát hành / kích hoạt / đã dùng / còn lại, theo tỉnh, đơn vị công đoàn, cửa hàng, ngày. */
const StatsTab = () => {
  const today = vnTodayIso()
  const [range, setRange] = useState({ from: addDaysIso(today, -29), to: today })
  const stats = useQuery({ queryKey: ['gift-stats', range], queryFn: () => giftApi.stats(range) })
  const s = stats.data
  const breakdownColumns = [
    { title: 'Tên', dataIndex: 'label' },
    { title: 'Số phiếu', dataIndex: 'vouchers', align: 'right' as const, render: (v: number) => formatNumber(v) },
    { title: 'Giá trị phát hành', dataIndex: 'issuedValue', align: 'right' as const, render: (v: number) => formatPrice(v) },
    { title: 'Phiếu đã dùng', dataIndex: 'usedVouchers', align: 'right' as const, render: (v: number) => formatNumber(v) },
    { title: 'Đã chi tiêu', dataIndex: 'spentNet', align: 'right' as const, render: (v: number) => formatPrice(v) },
    { title: 'Còn lại', dataIndex: 'remaining', align: 'right' as const, render: (v: number) => formatPrice(v) },
  ]
  return (
    <Space direction="vertical" style={{ width: '100%' }} size="middle">
      <DatePicker.RangePicker format="DD/MM/YYYY" allowClear={false} value={[dayjs(range.from), dayjs(range.to)]}
        onChange={(v) => v?.[0] && v[1] && setRange({ from: v[0].format('YYYY-MM-DD'), to: v[1].format('YYYY-MM-DD') })} />
      {s && (
        <Row gutter={[16, 16]}>
          <Col span={6}><Card><Statistic title="Đợt phát hành" value={s.batches} /></Card></Col>
          <Col span={6}><Card><Statistic title="Phiếu đã phát hành" value={formatNumber(s.vouchers)} /></Card></Col>
          <Col span={6}><Card><Statistic title="Giá trị phát hành" value={formatPrice(s.issuedValue)} /></Card></Col>
          <Col span={6}><Card><Statistic title="Đoàn viên đã kích hoạt / nhận phiếu" value={`${formatNumber(s.activatedMembers)} / ${formatNumber(s.members)}`} /></Card></Col>
          <Col span={6}><Card><Statistic title="Phiếu đã dùng" value={formatNumber(s.usedVouchers)} /></Card></Col>
          <Col span={6}><Card><Statistic title="Đã chi tiêu (sau hoàn)" value={formatPrice(s.spentNet)} /></Card></Col>
          <Col span={6}><Card><Statistic title="Số dư còn lại" value={formatPrice(s.remaining)} /></Card></Col>
          <Col span={6}><Card><Statistic title="Số dư đã hết hạn" value={formatPrice(s.expired)} /></Card></Col>
        </Row>
      )}
      <Card title="Chi tiêu theo ngày">
        <Table scroll={{ x: 'max-content' }} rowKey="day" size="small" loading={stats.isFetching} dataSource={s?.days.filter((d) => d.spent > 0 || d.refunded > 0)} pagination={{ pageSize: 10 }}
          locale={{ emptyText: 'Chưa có giao dịch trong kỳ' }}
          columns={[
            { title: 'Ngày', dataIndex: 'day', render: (v: string) => formatIsoDay(v) },
            { title: 'Số đơn', dataIndex: 'orders', align: 'right' },
            { title: 'Thanh toán bằng phiếu', dataIndex: 'spent', align: 'right', render: (v: number) => formatPrice(v) },
            { title: 'Hoàn lại', dataIndex: 'refunded', align: 'right', render: (v: number) => formatPrice(v) },
          ]} />
      </Card>
      <Card title="Theo tỉnh / thành">
        <Table scroll={{ x: 'max-content' }} rowKey="key" size="small" dataSource={s?.byProvince} columns={breakdownColumns} pagination={{ pageSize: 10 }} />
      </Card>
      <Card title="Theo đơn vị công đoàn (30 đơn vị lớn nhất)">
        <Table scroll={{ x: 'max-content' }} rowKey="key" size="small" dataSource={s?.byUnion} columns={breakdownColumns} pagination={{ pageSize: 10 }} />
      </Card>
      <Card title="Cửa hàng nhận nhiều phiếu nhất trong kỳ">
        <Table scroll={{ x: 'max-content' }} rowKey="shopId" size="small" dataSource={s?.topShops} pagination={false}
          columns={[
            { title: 'Cửa hàng', dataIndex: 'shopName' },
            { title: 'Số đơn', dataIndex: 'orders', align: 'right' },
            { title: 'Giá trị', dataIndex: 'net', align: 'right', render: (v: number) => formatPrice(v) },
          ]} />
      </Card>
    </Space>
  )
}

/** SPEC 7.1 (QTHT / TLĐ): phiếu quà tặng Công đoàn. */
const GiftVouchersPage = ({ canManage }: { canManage: boolean }) => {
  const [tab, setTab] = useState('batches')
  const [batchId, setBatchId] = useState<string | undefined>()
  return (
    <Tabs activeKey={tab} onChange={(k) => { setTab(k); if (k !== 'vouchers') setBatchId(undefined) }} items={[
      { key: 'batches', label: 'Đợt phát hành', children: <BatchesTab canManage={canManage} onOpenVouchers={(id) => { setBatchId(id); setTab('vouchers') }} /> },
      { key: 'vouchers', label: 'Phiếu quà tặng', children: <VouchersTab key={batchId ?? 'all'} canManage={canManage} batchId={batchId} /> },
      { key: 'settlement', label: 'Đối soát cửa hàng', children: <SettlementTab canManage={canManage} /> },
      { key: 'stats', label: 'Báo cáo', children: <StatsTab /> },
    ]} />
  )
}

export default GiftVouchersPage
