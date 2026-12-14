import { useState } from 'react'
import { Alert, App, Button, Checkbox, DatePicker, Descriptions, Drawer, Form, Input, InputNumber, Modal, Radio, Select, Space, Statistic, Typography } from 'antd'
import { PlusOutlined } from '@ant-design/icons'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import dayjs, { type Dayjs } from 'dayjs'
import { ApiError } from '../api/http'
import {
  CHANNEL_LABEL, CAMPAIGN_STATUS_LABEL, campaignApi, crmApi, parseChannels,
  type CampaignAudience, type CampaignChannel, type MarketingCampaign, type MarketingCampaignRow, type MarketingCampaignStatus,
} from '../api/crm'
import { marketingApi } from '../api/marketing'
import { membersApi } from '../api/members'
import { promoApi } from '../api/promo'
import { formatDateTime } from '../lib/datetime'
import { formatNumber, formatPrice } from '../lib/money'
import { CRM_CAMPAIGN_STATUS } from '../lib/status'
import DataTable from '../components/DataTable'
import RowActions from '../components/RowActions'
import StatusTag from '../components/StatusTag'

// UC63 danh sách chiến dịch (CRM)

const errorText = (e: unknown, fallback: string) => (e instanceof ApiError ? e.fieldErrors?.[0]?.message ?? e.message : fallback)
const CHANNELS = Object.keys(CHANNEL_LABEL) as CampaignChannel[]
const percent = (part: number, whole: number) => (whole > 0 ? `${formatNumber(Math.round((part * 1000) / whole) / 10)}%` : '—')

type FormValues = {
  name: string; goal?: string; period: [Dayjs, Dayjs]
  statusId?: string; tierId?: string; unionOrganizationId?: string; provinceCode?: string; minSpend?: number; maxSpend?: number
  channels: CampaignChannel[]; title: string; message: string; voucherId?: string; landingPageId?: string; link?: string
}

const audienceOf = (v: Partial<FormValues>): CampaignAudience => ({
  statusId: v.statusId ?? null, tierId: v.tierId ?? null, unionOrganizationId: v.unionOrganizationId ?? null,
  provinceCode: v.provinceCode ?? null, minSpend: v.minSpend ?? null, maxSpend: v.maxSpend ?? null,
})

/** Searchable single pick from a remote list. */
const useOptions = () => {
  const [unionQ, setUnionQ] = useState('')
  const [voucherQ, setVoucherQ] = useState('')
  const statuses = useQuery({ queryKey: ['crm-statuses-all'], queryFn: () => crmApi.statuses({ isActive: true, page: 1, pageSize: 100 }) })
  const tiers = useQuery({ queryKey: ['crm-tiers-all'], queryFn: () => crmApi.tiers({ isActive: true, page: 1, pageSize: 100 }) })
  const provinces = useQuery({ queryKey: ['provinces'], queryFn: promoApi.provinces, staleTime: Infinity })
  const unions = useQuery({ queryKey: ['campaign-unions', unionQ], queryFn: () => membersApi.unions({ keyword: unionQ, isActive: true, page: 1, pageSize: 30 }) })
  const vouchers = useQuery({ queryKey: ['campaign-vouchers', voucherQ], queryFn: () => promoApi.vouchers(voucherQ, 1, 30) })
  const pages = useQuery({ queryKey: ['campaigns'], queryFn: marketingApi.campaigns })
  return { statuses, tiers, provinces, unions, vouchers, pages, setUnionQ, setVoucherQ }
}

const CampaignForm = ({ editing, onClose }: { editing: MarketingCampaign | 'new'; onClose: () => void }) => {
  const { message } = App.useApp()
  const queryClient = useQueryClient()
  const [form] = Form.useForm<FormValues>()
  const o = useOptions()
  const values = Form.useWatch([], form) as Partial<FormValues> | undefined
  const audience = audienceOf(values ?? {})
  const count = useQuery({ queryKey: ['campaign-audience', audience], queryFn: () => campaignApi.audienceCount(audience), enabled: !!values })
  const id = editing === 'new' ? null : editing.id
  const save = useMutation({
    mutationFn: (v: FormValues) => campaignApi.save(id, {
      name: v.name, goal: v.goal ?? null, startAt: v.period[0].toISOString(), endAt: v.period[1].toISOString(), audience: audienceOf(v),
      channels: v.channels.join(', '), title: v.title, message: v.message, voucherId: v.voucherId ?? null, landingPageId: v.landingPageId ?? null,
      link: v.link?.trim() || null,
    }),
    onSuccess: (r) => { void message.success(r.message); void queryClient.invalidateQueries({ queryKey: ['crm-campaigns'] }); onClose() },
    onError: (e) => void message.error(errorText(e, 'Không lưu được chiến dịch.')),
  })
  const initial: Partial<FormValues> = editing === 'new'
    ? { period: [dayjs(), dayjs().add(14, 'day')], channels: ['InApp'] }
    : {
        name: editing.name, goal: editing.goal ?? undefined, period: [dayjs(editing.startAt), dayjs(editing.endAt)],
        statusId: editing.audience.statusId ?? undefined, tierId: editing.audience.tierId ?? undefined,
        unionOrganizationId: editing.audience.unionOrganizationId ?? undefined, provinceCode: editing.audience.provinceCode ?? undefined,
        minSpend: editing.audience.minSpend ?? undefined, maxSpend: editing.audience.maxSpend ?? undefined,
        channels: parseChannels(editing.channels), title: editing.title, message: editing.message,
        voucherId: editing.voucherId ?? undefined, landingPageId: editing.landingPageId ?? undefined, link: editing.link ?? undefined,
      }
  const sms = values?.channels?.includes('Sms')
  return (
    <Modal open width={860} title={id ? 'Sửa chiến dịch' : 'Thêm chiến dịch'} okText="Lưu" cancelText="Đóng" onCancel={onClose} onOk={() => form.submit()}
      confirmLoading={save.isPending} destroyOnClose>
      <Form form={form} layout="vertical" initialValues={initial} onFinish={(v) => save.mutate(v)}>
        <Form.Item name="name" label="Tên chiến dịch" rules={[{ required: true, message: 'Nhập tên.' }]}><Input maxLength={200} /></Form.Item>
        <Space align="start" wrap>
          <Form.Item name="goal" label="Mục tiêu"><Input style={{ width: 360, maxWidth: '100%' }} maxLength={1000} placeholder="VD: kích hoạt đoàn viên mới mua đơn đầu" /></Form.Item>
          <Form.Item name="period" label="Thời gian" rules={[{ required: true, message: 'Chọn thời gian.' }]}>
            <DatePicker.RangePicker showTime format="DD/MM/YYYY HH:mm" />
          </Form.Item>
        </Space>
        <Typography.Title level={5}>Tập khách hàng mục tiêu</Typography.Title>
        <Space align="start" wrap>
          <Form.Item name="statusId" label="Trạng thái"><Select allowClear style={{ width: 180 }} placeholder="Tất cả"
            options={(o.statuses.data?.items ?? []).map((s) => ({ value: s.id, label: s.name }))} /></Form.Item>
          <Form.Item name="tierId" label="Hạng"><Select allowClear style={{ width: 180 }} placeholder="Tất cả"
            options={(o.tiers.data?.items ?? []).map((t) => ({ value: t.id, label: t.name }))} /></Form.Item>
          <Form.Item name="unionOrganizationId" label="Đơn vị công đoàn"><Select allowClear showSearch filterOption={false} onSearch={o.setUnionQ}
            style={{ width: 260 }} placeholder="Tất cả" options={(o.unions.data?.items ?? []).map((u) => ({ value: u.id, label: u.name }))} /></Form.Item>
          <Form.Item name="provinceCode" label="Tỉnh / thành"><Select allowClear showSearch optionFilterProp="label" style={{ width: 200 }} placeholder="Tất cả"
            options={(o.provinces.data ?? []).map((p) => ({ value: p.code, label: p.name }))} /></Form.Item>
          <Form.Item name="minSpend" label="Chi tiêu từ"><InputNumber min={0} step={100000} style={{ width: 150 }} /></Form.Item>
          <Form.Item name="maxSpend" label="đến"><InputNumber min={0} step={100000} style={{ width: 150 }} /></Form.Item>
        </Space>
        <Alert type="info" showIcon style={{ marginBottom: 16 }} data-testid="campaign-audience-count"
          message={count.isFetching ? 'Đang đếm…' : `Tập mục tiêu hiện có ${formatNumber(count.data ?? 0)} khách hàng.`}
          description={sms ? `Kênh SMS dùng tối đa ${formatNumber(count.data ?? 0)} tin trong hạn mức SMS.` : undefined} />
        <Form.Item name="channels" label="Kênh gửi" rules={[{ required: true, type: 'array', min: 1, message: 'Chọn ít nhất một kênh.' }]}>
          <Checkbox.Group options={CHANNELS.map((c) => ({ value: c, label: CHANNEL_LABEL[c] }))} />
        </Form.Item>
        <Form.Item name="title" label="Tiêu đề" rules={[{ required: true, message: 'Nhập tiêu đề.' }]}><Input maxLength={200} /></Form.Item>
        <Form.Item name="message" label="Nội dung" rules={[{ required: true, message: 'Nhập nội dung.' }]}><Input.TextArea rows={3} maxLength={1000} showCount /></Form.Item>
        <Space align="start" wrap>
          <Form.Item name="voucherId" label="Voucher gắn kèm"><Select allowClear showSearch filterOption={false} onSearch={o.setVoucherQ} style={{ width: 260 }}
            options={(o.vouchers.data?.items ?? []).map((v) => ({ value: v.id, label: `${v.code} — ${v.name}` }))} /></Form.Item>
          <Form.Item name="landingPageId" label="Landing page gắn kèm"><Select allowClear showSearch optionFilterProp="label" style={{ width: 260 }}
            options={(o.pages.data ?? []).map((p) => ({ value: p.id, label: `${p.name} (/lp/${p.slug})` }))} /></Form.Item>
          <Form.Item name="link" label="Hoặc liên kết" extra="Khi không có landing page"><Input style={{ width: 240 }} placeholder="/… hoặc https://…" /></Form.Item>
        </Space>
      </Form>
    </Modal>
  )
}

const CampaignDetail = ({ id, onClose }: { id: string; onClose: () => void }) => {
  const detail = useQuery({ queryKey: ['crm-campaign', id], queryFn: () => campaignApi.get(id) })
  const c = detail.data
  return (
    <Drawer open width={760} title={c?.name ?? 'Chiến dịch'} onClose={onClose}>
      {c && (
        <Space direction="vertical" size="large" style={{ width: '100%' }}>
          <Space size="large" wrap data-testid="campaign-stats">
            <Statistic title="Người nhận" value={formatNumber(c.stats.recipients)} />
            <Statistic title="Đã mở" value={formatNumber(c.stats.opened)} suffix={<small>{percent(c.stats.opened, c.stats.recipients)}</small>} />
            <Statistic title="Click" value={formatNumber(c.stats.clicked)} suffix={<small>{percent(c.stats.clicked, c.stats.recipients)}</small>} />
            <Statistic title="Đơn phát sinh" value={formatNumber(c.stats.orders)} />
            <Statistic title="Giá trị đơn" value={formatPrice(c.stats.orderValue)} />
            {c.voucherId && <Statistic title="Lượt dùng voucher" value={formatNumber(c.stats.voucherUses)} />}
          </Space>
          <Descriptions column={1} size="small" bordered>
            <Descriptions.Item label="Trạng thái"><StatusTag map={CRM_CAMPAIGN_STATUS} value={c.status} /></Descriptions.Item>
            <Descriptions.Item label="Mục tiêu">{c.goal ?? '—'}</Descriptions.Item>
            <Descriptions.Item label="Thời gian">{formatDateTime(c.startAt)} – {formatDateTime(c.endAt)}</Descriptions.Item>
            <Descriptions.Item label="Kênh">{parseChannels(c.channels).map((x) => CHANNEL_LABEL[x]).join(', ')}</Descriptions.Item>
            <Descriptions.Item label="Gửi lúc">{c.sentAt ? formatDateTime(c.sentAt) : c.scheduledAt ? `Hẹn ${formatDateTime(c.scheduledAt)}` : '—'}</Descriptions.Item>
            <Descriptions.Item label="Tiêu đề">{c.title}</Descriptions.Item>
            <Descriptions.Item label="Nội dung">{c.message}</Descriptions.Item>
            <Descriptions.Item label="Voucher">{c.voucherCode ?? '—'}</Descriptions.Item>
            <Descriptions.Item label="Landing page">{c.landingPageSlug ? <a href={`/lp/${c.landingPageSlug}`} target="_blank" rel="noreferrer">{c.landingPageName}</a> : c.link ?? '—'}</Descriptions.Item>
          </Descriptions>
          <Typography.Text type="secondary">
            Đã mở = đọc thông báo in-app; click = mở liên kết của chiến dịch khi đã đăng nhập; đơn phát sinh = đơn (không tính đơn huỷ) người nhận đặt từ lúc gửi tới khi chiến dịch kết thúc.
          </Typography.Text>
        </Space>
      )}
    </Drawer>
  )
}

const CrmCampaignsPage = () => {
  const { message } = App.useApp()
  const queryClient = useQueryClient()
  const [q, setQ] = useState('')
  const [status, setStatus] = useState<MarketingCampaignStatus | undefined>()
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(20)
  const [editing, setEditing] = useState<MarketingCampaign | 'new' | null>(null)
  const [viewing, setViewing] = useState<string | null>(null)
  const [sending, setSending] = useState<MarketingCampaignRow | null>(null)
  const [when, setWhen] = useState<'now' | 'later'>('now')
  const [at, setAt] = useState<Dayjs | null>(null)
  const list = useQuery({ queryKey: ['crm-campaigns', q, status, page, pageSize], queryFn: () => campaignApi.list({ q, status, page, pageSize }) })
  const refresh = () => void queryClient.invalidateQueries({ queryKey: ['crm-campaigns'] })
  const run = useMutation({
    mutationFn: (action: () => Promise<{ message: string }>) => action(),
    onSuccess: (r) => { void message.success(r.message); setSending(null); refresh() },
    onError: (e) => void message.error(errorText(e, 'Không thực hiện được.')),
  })
  const openEdit = async (id: string) => {
    try { setEditing(await campaignApi.get(id)) } catch (e) { void message.error(errorText(e, 'Không tải được chiến dịch.')) }
  }

  return (
    <>
      <DataTable<MarketingCampaignRow>
        header={{
          title: 'Chiến dịch',
          description: 'Gửi thông điệp tới tập khách hàng chọn theo bộ lọc CRM qua in-app, push, SMS, email; kèm voucher, landing page và theo dõi hiệu quả',
          actions: <Button type="primary" icon={<PlusOutlined aria-hidden />} onClick={() => setEditing('new')}>Thêm chiến dịch</Button>,
        }}
        search={{ value: q, onSearch: (v) => { setQ(v); setPage(1) }, placeholder: 'Tên chiến dịch', width: 260 }}
        filters={<Select allowClear placeholder="Trạng thái" style={{ width: 160 }} value={status}
          options={Object.entries(CAMPAIGN_STATUS_LABEL).map(([value, label]) => ({ value, label }))}
          onChange={(v?: MarketingCampaignStatus) => { setStatus(v); setPage(1) }} />}
        onReset={() => { setQ(''); setStatus(undefined); setPage(1) }}
        rowKey="id" testId="crm-campaigns" emptyText="Chưa có chiến dịch"
        loading={list.isPending} fetching={list.isFetching && !list.isPending} error={list.error} dataSource={list.data?.items}
        paging={{ page, pageSize, total: list.data?.totalCount, sizeChanger: true, onChange: (p, s) => { setPage(s !== pageSize ? 1 : p); setPageSize(s) } }}
        columns={[
          { title: 'Chiến dịch', dataIndex: 'name', render: (v: string, r) => <a onClick={() => setViewing(r.id)}>{v}</a> },
          { title: 'Thời gian', render: (_, r) => <><span className="cell-nowrap">{formatDateTime(r.startAt)}</span><span className="cell-sub">đến {formatDateTime(r.endAt)}</span></> },
          { title: 'Kênh', dataIndex: 'channels', render: (v: string) => parseChannels(v).map((x) => CHANNEL_LABEL[x]).join(', ') },
          { title: 'Người nhận', dataIndex: 'recipients', align: 'right', render: (v: number) => formatNumber(v) },
          { title: 'Trạng thái', dataIndex: 'status', render: (s: MarketingCampaignStatus, r) => (
            <><StatusTag map={CRM_CAMPAIGN_STATUS} value={s} />{r.scheduledAt && s === 'Scheduled' && <span className="cell-sub">{formatDateTime(r.scheduledAt)}</span>}</>
          ) },
          {
            title: '', key: 'actions', align: 'right',
            render: (_, r) => {
              const editable = r.status === 'Draft' || r.status === 'Scheduled'
              return (
                <RowActions name={r.name}
                  primary={editable
                    ? <Button size="small" type="primary" onClick={() => { setSending(r); setWhen('now'); setAt(null) }}>Gửi</Button>
                    : <Button size="small" onClick={() => setViewing(r.id)}>Xem</Button>}
                  items={[
                    { key: 'view', label: 'Xem chi tiết', onClick: () => setViewing(r.id), hidden: !editable },
                    { key: 'edit', label: 'Sửa', onClick: () => void openEdit(r.id), hidden: !editable },
                    { key: 'cancel', label: 'Huỷ chiến dịch', hidden: !editable, confirm: { title: `Huỷ chiến dịch "${r.name}"?`, okText: 'Huỷ chiến dịch' },
                      onClick: () => run.mutate(() => campaignApi.cancel(r.id)) },
                    { key: 'delete', label: 'Xoá', danger: true, hidden: r.status === 'Sending', confirm: { title: `Xoá chiến dịch "${r.name}"?`, okText: 'Xoá' },
                      onClick: () => run.mutate(() => campaignApi.remove(r.id)) },
                  ]} />
              )
            },
          },
        ]}
      />
      {editing && <CampaignForm editing={editing} onClose={() => setEditing(null)} />}
      {viewing && <CampaignDetail id={viewing} onClose={() => setViewing(null)} />}
      <Modal open={!!sending} title={`Gửi chiến dịch "${sending?.name ?? ''}"`} okText={when === 'now' ? 'Gửi ngay' : 'Hẹn giờ'} cancelText="Đóng"
        onCancel={() => setSending(null)} confirmLoading={run.isPending} okButtonProps={{ disabled: when === 'later' && !at }}
        onOk={() => sending && run.mutate(() => campaignApi.send(sending.id, when === 'now' ? null : at!.toISOString()))}>
        <Radio.Group value={when} onChange={(e) => setWhen(e.target.value as 'now' | 'later')}
          options={[{ value: 'now', label: 'Gửi ngay' }, { value: 'later', label: 'Hẹn giờ gửi' }]} />
        {when === 'later' && (
          <div style={{ marginTop: 12 }}>
            <DatePicker showTime format="DD/MM/YYYY HH:mm" value={at} onChange={setAt} disabledDate={(d) => d.isBefore(dayjs(), 'day')} />
          </div>
        )}
        <Typography.Paragraph type="secondary" style={{ marginTop: 12 }}>
          Gửi xong thì chiến dịch không sửa được nữa. Danh sách người nhận lấy theo tập mục tiêu tại thời điểm gửi.
        </Typography.Paragraph>
      </Modal>
    </>
  )
}

export default CrmCampaignsPage
