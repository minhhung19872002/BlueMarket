import { useState } from 'react'
import { App, Badge, Button, Card, Empty, Input, List, Segmented, Space, Tag, Typography, theme } from 'antd'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { ApiError } from '../api/http'
import { supportApi, type SupportFilter } from '../api/support'
import PageHeader from '../components/PageHeader'
import { formatDateTime } from '../lib/datetime'

// UC55 "Chat với CSKH": operators answer buyers. The inbox refreshes every 15 s; the open conversation every 5 s.

const FILTERS: { value: SupportFilter; label: string }[] = [
  { value: 'Open', label: 'Đang mở' }, { value: 'Unread', label: 'Chưa đọc' }, { value: 'Mine', label: 'Của tôi' },
  { value: 'Closed', label: 'Đã đóng' }, { value: 'All', label: 'Tất cả' },
]

const Conversation = ({ id, onClosed }: { id: string; onClosed: () => void }) => {
  const { message } = App.useApp()
  const { token } = theme.useToken()
  const queryClient = useQueryClient()
  const [body, setBody] = useState('')
  const messages = useQuery({ queryKey: ['support-messages', id], queryFn: () => supportApi.messages(id), refetchInterval: 5_000 })
  const onError = (e: unknown) => message.error(e instanceof ApiError ? e.message : 'Không thực hiện được.')
  const refresh = () => {
    void queryClient.invalidateQueries({ queryKey: ['support-messages', id] })
    void queryClient.invalidateQueries({ queryKey: ['support-inbox'] })
  }
  const reply = useMutation({ mutationFn: () => supportApi.reply(id, body.trim()), onSuccess: () => { setBody(''); refresh() }, onError })
  const update = useMutation({
    mutationFn: (v: { close?: boolean; assignToMe?: boolean }) => supportApi.update(id, v),
    onSuccess: (r, v) => { message.success(r.message); refresh(); if (v.close) onClosed() },
    onError,
  })
  return (
    <Card size="small" title="Hội thoại" extra={(
      <Space>
        <Button size="small" onClick={() => update.mutate({ assignToMe: true })}>Nhận xử lý</Button>
        <Button size="small" danger onClick={() => update.mutate({ close: true })}>Đóng</Button>
      </Space>
    )}>
      <div style={{ maxHeight: 420, overflowY: 'auto', display: 'flex', flexDirection: 'column', gap: 8, marginBottom: 12 }} data-testid="support-thread">
        {(messages.data ?? []).map((m) => (
          <div key={m.id} style={{ alignSelf: m.fromStaff ? 'flex-end' : 'flex-start', maxWidth: '75%', padding: '6px 10px', borderRadius: 8,
            background: m.fromStaff ? token.colorPrimaryBg : token.colorFillQuaternary }}>
            <Typography.Text type="secondary" style={{ fontSize: 11 }}>{m.fromStaff ? (m.senderName ?? 'CSKH') : 'Người mua'} · {formatDateTime(m.createdAt)}</Typography.Text>
            <div style={{ whiteSpace: 'pre-wrap' }}>{m.body}</div>
          </div>
        ))}
      </div>
      <Space.Compact style={{ width: '100%' }}>
        <Input.TextArea value={body} onChange={(e) => setBody(e.target.value)} maxLength={2000} autoSize={{ minRows: 1, maxRows: 4 }} placeholder="Trả lời…"
          onPressEnter={(e) => { if (!e.shiftKey && body.trim()) { e.preventDefault(); reply.mutate() } }} aria-label="Trả lời" />
        <Button type="primary" disabled={!body.trim()} loading={reply.isPending} onClick={() => reply.mutate()} data-testid="support-reply">Gửi</Button>
      </Space.Compact>
    </Card>
  )
}

const SupportChatPage = () => {
  const { token } = theme.useToken()
  const [filter, setFilter] = useState<SupportFilter>('Open')
  const [q, setQ] = useState('')
  const [selected, setSelected] = useState<string | null>(null)
  const inbox = useQuery({ queryKey: ['support-inbox', filter, q], queryFn: () => supportApi.list({ filter, q, page: 1, pageSize: 50 }), refetchInterval: 15_000 })
  return (
    <>
      <PageHeader title="Chat với CSKH" description="Trả lời câu hỏi của người mua gửi từ Trung tâm trợ giúp." />
      <Space style={{ marginBottom: 12 }} wrap>
        <div className="segmented-scroll"><Segmented value={filter} onChange={(v) => setFilter(v as SupportFilter)} options={FILTERS} /></div>
        <Input.Search allowClear placeholder="Tên / SĐT người mua" onSearch={setQ} style={{ width: 260 }} />
      </Space>
      <div style={{ display: 'grid', gridTemplateColumns: 'minmax(280px, 1fr) 2fr', gap: 16 }}>
        <Card size="small" bodyStyle={{ padding: 0 }}>
          <List loading={inbox.isLoading} dataSource={inbox.data?.items ?? []} locale={{ emptyText: <Empty description="Không có hội thoại" /> }}
            data-testid="support-inbox"
            renderItem={(c) => (
              <List.Item onClick={() => setSelected(c.id)} style={{ cursor: 'pointer', padding: '10px 12px', background: selected === c.id ? token.controlItemBgActive : undefined }}>
                <List.Item.Meta
                  title={<Space><Badge count={c.unread} size="small"><span>{c.userName}</span></Badge>{c.status === 'Closed' && <Tag>Đã đóng</Tag>}</Space>}
                  description={(
                    <>
                      <div>{c.lastMessagePreview}</div>
                      <Typography.Text type="secondary" style={{ fontSize: 12 }}>
                        {c.userPhoneMasked} · {formatDateTime(c.lastMessageAt)}{c.assignedName ? ` · ${c.assignedName}` : ''}
                      </Typography.Text>
                    </>
                  )} />
              </List.Item>
            )} />
        </Card>
        {selected ? <Conversation key={selected} id={selected} onClosed={() => setSelected(null)} /> : <Card size="small"><Empty description="Chọn một hội thoại" /></Card>}
      </div>
    </>
  )
}

export default SupportChatPage
