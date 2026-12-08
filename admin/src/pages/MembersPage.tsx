import { useState } from 'react'
import { App as AntApp, Button, Form, Input, InputNumber, Modal, Popconfirm, Select, Space, Switch, Tabs, Tag } from 'antd'
import { PlusOutlined } from '@ant-design/icons'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { ApiError } from '../api/http'
import {
  membersApi, UNION_LEVEL_LABEL, VERIFICATION_LABEL,
  type MemberRow, type MemberVerification, type UnionInput, type UnionLevel, type UnionRow,
} from '../api/members'
import { formatDateTime } from '../lib/datetime'
import { giftApi } from '../api/gift'
import DataTable from '../components/DataTable'

const VERIFICATION_COLOR: Record<MemberVerification, string> = { Unverified: 'gold', Verified: 'green', Rejected: 'red' }
const LEVELS = Object.entries(UNION_LEVEL_LABEL).map(([value, label]) => ({ value: value as UnionLevel, label }))
const PARENT_LEVEL: Record<UnionLevel, UnionLevel | null> = { Confederation: null, Provincial: 'Confederation', Grassroots: 'Provincial' }

const errorText = (e: unknown) => (e instanceof ApiError ? e.fieldErrors[0]?.message ?? e.message : 'Không lưu được.')

/** UC40: danh sách đoàn viên chờ xác minh (xác minh / từ chối hàng loạt). */
const MembersTab = () => {
  const { message } = AntApp.useApp()
  const queryClient = useQueryClient()
  const [keyword, setKeyword] = useState('')
  const [verification, setVerification] = useState<MemberVerification | undefined>('Unverified')
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(20)
  const [selected, setSelected] = useState<string[]>([])
  const [rejecting, setRejecting] = useState(false)
  const [reason, setReason] = useState('')
  const members = useQuery({
    queryKey: ['members', keyword, verification, page, pageSize],
    queryFn: () => membersApi.members({ keyword, verification, page, pageSize }),
  })
  const verify = useMutation({
    mutationFn: (approve: boolean) => membersApi.verify({ userIds: selected, approve, reason: approve ? undefined : reason }),
    onSuccess: (r) => {
      void message.success(r.message)
      setSelected([])
      setRejecting(false)
      setReason('')
      void queryClient.invalidateQueries({ queryKey: ['members'] })
    },
    onError: (e) => void message.error(errorText(e)),
  })
  // UC53: cán bộ công đoàn cơ sở được mua hộ, nhận hộ cho đoàn viên trong đơn vị mình quản lý
  const officer = useMutation({
    mutationFn: (m: MemberRow) => giftApi.setOfficer(m.userId, !m.isUnionOfficer),
    onSuccess: (r) => { void message.success(r.message); void queryClient.invalidateQueries({ queryKey: ['members'] }) },
    onError: (e) => void message.error(errorText(e)),
  })

  return (
    <>
      <DataTable<MemberRow>
        header={{ title: 'Đoàn viên', description: 'Tài khoản tự đăng ký chờ công đoàn xác minh; tài khoản do công đoàn nhập sẵn' }}
        search={{ value: keyword, onSearch: (v) => { setKeyword(v); setPage(1) }, placeholder: 'Họ tên, số điện thoại, mã đoàn viên', width: 280 }}
        filters={(
          <Select allowClear placeholder="Trạng thái xác minh" style={{ width: 180 }} value={verification}
            options={Object.entries(VERIFICATION_LABEL).map(([value, label]) => ({ value, label }))}
            onChange={(v?: MemberVerification) => { setVerification(v); setPage(1) }} />
        )}
        actions={(
          <Space>
            <Button type="primary" disabled={!selected.length} loading={verify.isPending && !rejecting} onClick={() => verify.mutate(true)}>
              Xác minh ({selected.length})
            </Button>
            <Button danger disabled={!selected.length} onClick={() => setRejecting(true)}>Từ chối</Button>
          </Space>
        )}
        onReset={() => { setKeyword(''); setVerification('Unverified'); setPage(1) }}
        rowKey="userId"
        rowSelection={{ selectedRowKeys: selected, onChange: (keys) => setSelected(keys as string[]) }}
        loading={members.isPending}
        fetching={members.isFetching && !members.isPending}
        error={members.error}
        dataSource={members.data?.items}
        emptyText="Không có đoàn viên phù hợp"
        paging={{ page, pageSize, total: members.data?.totalCount, sizeChanger: true, onChange: (p, s) => { setPage(s !== pageSize ? 1 : p); setPageSize(s) } }}
        columns={[
          { title: 'Họ tên', dataIndex: 'fullName' },
          { title: 'Số điện thoại', dataIndex: 'phoneMasked' },
          { title: 'Mã đoàn viên', dataIndex: 'memberCode', render: (v: string | null) => v ?? '—' },
          { title: 'Công đoàn cơ sở', dataIndex: 'unionName', render: (v: string | null) => v ?? '—' },
          { title: 'Nguồn', dataIndex: 'source', render: (v: MemberRow['source']) => (v === 'Imported' ? 'Công đoàn nhập' : 'Tự đăng ký') },
          {
            title: 'Xác minh', dataIndex: 'verification',
            render: (v: MemberVerification, m) => <Tag color={VERIFICATION_COLOR[v]} title={m.rejectReason ?? undefined}>{VERIFICATION_LABEL[v]}</Tag>,
          },
          { title: 'Tài khoản', dataIndex: 'status', render: (v: string) => (v === 'PendingActivation' ? <Tag>Chờ kích hoạt</Tag> : v === 'Active' ? 'Hoạt động' : v) },
          { title: 'Tạo lúc', dataIndex: 'createdAt', render: (v: string) => formatDateTime(v) },
          {
            title: 'Cán bộ công đoàn', dataIndex: 'isUnionOfficer',
            render: (v: boolean, m) => (
              <Switch size="small" checked={v} disabled={!m.unionOrganizationId} loading={officer.isPending && officer.variables?.userId === m.userId}
                onChange={() => officer.mutate(m)} aria-label={`Cán bộ công đoàn: ${m.fullName}`} />
            ),
          },
        ]}
      />
      <Modal open={rejecting} title={`Từ chối xác minh ${selected.length} đoàn viên`} okText="Từ chối" cancelText="Huỷ"
        okButtonProps={{ danger: true, loading: verify.isPending, disabled: !reason.trim() }}
        onCancel={() => setRejecting(false)} onOk={() => verify.mutate(false)}>
        <Input.TextArea rows={3} maxLength={500} value={reason} onChange={(e) => setReason(e.target.value)} placeholder="Lý do (đoàn viên sẽ thấy)" />
      </Modal>
    </>
  )
}

type Draft = UnionInput & { id?: string }

/** Cây tổ chức công đoàn: TLĐ → LĐLĐ tỉnh / CĐ ngành → công đoàn cơ sở. */
const UnionsTab = () => {
  const { message } = AntApp.useApp()
  const queryClient = useQueryClient()
  const [keyword, setKeyword] = useState('')
  const [level, setLevel] = useState<UnionLevel | undefined>()
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(20)
  const [draft, setDraft] = useState<Draft | null>(null)
  const [parentSearch, setParentSearch] = useState('')
  const unions = useQuery({
    queryKey: ['union-orgs', keyword, level, page, pageSize],
    queryFn: () => membersApi.unions({ keyword, level, page, pageSize }),
  })
  const parentLevel = draft ? PARENT_LEVEL[draft.level] : null
  const parents = useQuery({
    queryKey: ['union-orgs', 'parents', parentLevel, parentSearch],
    enabled: !!parentLevel,
    queryFn: () => membersApi.unions({ keyword: parentSearch, level: parentLevel ?? undefined, isActive: true, page: 1, pageSize: 50 }),
  })
  const refresh = () => void queryClient.invalidateQueries({ queryKey: ['union-orgs'] })
  const save = useMutation({
    mutationFn: (d: Draft) => membersApi.saveUnion(d.id, d),
    onSuccess: (r) => { void message.success(r.message); setDraft(null); refresh() },
    onError: (e) => void message.error(errorText(e)),
  })
  const remove = useMutation({
    mutationFn: membersApi.deleteUnion,
    onSuccess: (r) => { void message.success(r.message); refresh() },
    onError: (e) => void message.error(errorText(e)),
  })
  const parentOptions = (parents.data?.items ?? []).map((u) => ({ value: u.id, label: `${u.name} (${u.code})` }))

  return (
    <>
      <DataTable<UnionRow>
        header={{ title: 'Đơn vị công đoàn', description: 'Đoàn viên chọn công đoàn cơ sở khi đăng ký; phiếu quà tặng và báo cáo theo đơn vị' }}
        search={{ value: keyword, onSearch: (v) => { setKeyword(v); setPage(1) }, placeholder: 'Tên hoặc mã đơn vị', width: 260 }}
        filters={(
          <Select allowClear placeholder="Cấp" style={{ width: 200 }} value={level} options={LEVELS}
            onChange={(v?: UnionLevel) => { setLevel(v); setPage(1) }} />
        )}
        actions={(
          <Button type="primary" icon={<PlusOutlined aria-hidden />}
            onClick={() => setDraft({ code: '', name: '', level: 'Grassroots', parentId: null, provinceCode: null, isActive: true, sortOrder: 0 })}>
            Thêm đơn vị
          </Button>
        )}
        onReset={() => { setKeyword(''); setLevel(undefined); setPage(1) }}
        rowKey="id"
        loading={unions.isPending}
        fetching={unions.isFetching && !unions.isPending}
        error={unions.error}
        dataSource={unions.data?.items}
        emptyText="Chưa có đơn vị công đoàn"
        paging={{ page, pageSize, total: unions.data?.totalCount, sizeChanger: true, onChange: (p, s) => { setPage(s !== pageSize ? 1 : p); setPageSize(s) } }}
        columns={[
          { title: 'Mã', dataIndex: 'code' },
          { title: 'Tên đơn vị', dataIndex: 'name' },
          { title: 'Cấp', dataIndex: 'level', render: (v: UnionLevel) => UNION_LEVEL_LABEL[v] },
          { title: 'Cấp trên', dataIndex: 'parentName', render: (v: string | null) => v ?? '—' },
          { title: 'Đơn vị con', dataIndex: 'childCount', align: 'right' },
          { title: 'Đoàn viên', dataIndex: 'memberCount', align: 'right' },
          { title: 'Trạng thái', dataIndex: 'isActive', render: (v: boolean) => (v ? <Tag color="green">Hoạt động</Tag> : <Tag>Ngừng</Tag>) },
          {
            title: '', key: 'actions', align: 'right',
            render: (_, u) => (
              <Space>
                <Button size="small" onClick={() => setDraft({ id: u.id, code: u.code, name: u.name, level: u.level, parentId: u.parentId,
                  provinceCode: u.provinceCode, isActive: u.isActive, sortOrder: u.sortOrder })}>Sửa</Button>
                <Popconfirm title={`Xoá đơn vị "${u.name}"?`} okText="Xoá" cancelText="Không" onConfirm={() => remove.mutateAsync(u.id).catch(() => undefined)}>
                  <Button size="small" danger>Xoá</Button>
                </Popconfirm>
              </Space>
            ),
          },
        ]}
      />
      <Modal open={!!draft} title={draft?.id ? 'Sửa đơn vị công đoàn' : 'Thêm đơn vị công đoàn'} onCancel={() => setDraft(null)}
        okText="Lưu" cancelText="Huỷ"
        okButtonProps={{ loading: save.isPending, disabled: !draft?.code.trim() || !draft?.name.trim() || (!!parentLevel && !draft?.parentId) }}
        onOk={() => draft && save.mutate(draft)}>
        {draft && (
          <Form layout="vertical">
            <Form.Item label="Cấp" required>
              <Select value={draft.level} options={LEVELS} onChange={(v: UnionLevel) => setDraft({ ...draft, level: v, parentId: null })} />
            </Form.Item>
            {parentLevel && (
              <Form.Item label={`Cấp trên (${UNION_LEVEL_LABEL[parentLevel]})`} required>
                <Select showSearch filterOption={false} onSearch={setParentSearch} loading={parents.isFetching} value={draft.parentId}
                  options={draft.parentId && !parentOptions.some((o) => o.value === draft.parentId)
                    ? [...parentOptions, { value: draft.parentId, label: 'Đơn vị đang chọn' }] : parentOptions}
                  onChange={(v: string) => setDraft({ ...draft, parentId: v })} placeholder="Tìm đơn vị cấp trên" />
              </Form.Item>
            )}
            <Form.Item label="Mã đơn vị" required>
              <Input value={draft.code} maxLength={30} onChange={(e) => setDraft({ ...draft, code: e.target.value })} />
            </Form.Item>
            <Form.Item label="Tên đơn vị" required>
              <Input value={draft.name} maxLength={250} onChange={(e) => setDraft({ ...draft, name: e.target.value })} />
            </Form.Item>
            <Form.Item label="Mã tỉnh / thành" extra="Để trống với công đoàn ngành toàn quốc">
              <Input value={draft.provinceCode ?? ''} maxLength={10} onChange={(e) => setDraft({ ...draft, provinceCode: e.target.value || null })} />
            </Form.Item>
            <Space size="large">
              <Form.Item label="Thứ tự">
                <InputNumber min={0} value={draft.sortOrder} onChange={(v) => setDraft({ ...draft, sortOrder: v ?? 0 })} />
              </Form.Item>
              <Form.Item label="Hoạt động">
                <Switch checked={draft.isActive} onChange={(v) => setDraft({ ...draft, isActive: v })} />
              </Form.Item>
            </Space>
          </Form>
        )}
      </Modal>
    </>
  )
}

/** UC40 (QTHT): đoàn viên & cây tổ chức công đoàn. */
const MembersPage = () => (
  <Tabs items={[
    { key: 'members', label: 'Đoàn viên', children: <MembersTab /> },
    { key: 'unions', label: 'Đơn vị công đoàn', children: <UnionsTab /> },
  ]} />
)

export default MembersPage
