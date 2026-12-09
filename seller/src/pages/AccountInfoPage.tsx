import { useEffect, useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { Alert, Avatar, Button, Card, Descriptions, Form, Input, Radio, Space, Spin, Typography, Upload } from 'antd'
import { UploadOutlined, UserOutlined } from '@ant-design/icons'
import { accountApi, contactKind, GENDER_LABELS, profileBody, type Gender } from '../api/account'
import { uploadMedia } from '../api/seller'
import { ApiError } from '../api/http'
import { useAuthStore } from '../stores/auth'
import { formatDate } from '../lib/datetime'

interface ProfileForm {
  fullName: string
  gender: Gender | null
  dateOfBirth: string
}

const errorText = (e: unknown, fallback: string) =>
  e instanceof ApiError ? e.fieldErrors[0]?.message ?? e.message : fallback

/** The header shows the signed-in person: keep it in step after a change */
const syncUser = (patch: Partial<{ fullName: string; avatarUrl: string | null; phone: string | null; email: string | null }>) => {
  const { user } = useAuthStore.getState()
  if (user) useAuthStore.setState({ user: { ...user, ...patch } })
}

/**
 * UC08 "Thông tin tài khoản" of the shop owner / staff: name, gender, date of birth, avatar; a new phone or email is confirmed
 * by the code sent to it (same endpoints as the buyer's profile). Shop name, tax code and legal name are not here: the operator
 * edits them (UC04) or they change with the legal papers.
 */
const AccountInfoPage = () => {
  const queryClient = useQueryClient()
  const me = useQuery({ queryKey: ['account-me'], queryFn: accountApi.me })
  const [form] = Form.useForm<ProfileForm>()
  const [notice, setNotice] = useState('')
  const [newContact, setNewContact] = useState('')
  const [code, setCode] = useState('')
  const [codeSent, setCodeSent] = useState(false)

  useEffect(() => {
    if (me.data) form.setFieldsValue({ fullName: me.data.fullName, gender: me.data.gender, dateOfBirth: me.data.dateOfBirth ?? '' })
  }, [me.data, form])

  const refresh = () => queryClient.invalidateQueries({ queryKey: ['account-me'] })
  const save = useMutation({
    mutationFn: (v: ProfileForm) => accountApi.updateProfile(profileBody(v)),
    onSuccess: (res, v) => { setNotice(res.message); syncUser({ fullName: v.fullName.trim() }); void refresh() },
  })
  const avatar = useMutation({
    mutationFn: async (file: File) => accountApi.setAvatar((await uploadMedia('avatar', file)).id),
    onSuccess: (res) => { setNotice(res.message); syncUser({ avatarUrl: res.data }); void refresh() },
  })
  const sendCode = useMutation({
    mutationFn: () => accountApi.requestContactChange(newContact.trim()),
    onSuccess: () => setCodeSent(true),
  })
  const confirm = useMutation({
    mutationFn: () => accountApi.confirmContactChange(newContact.trim(), code.trim()),
    onSuccess: (res) => {
      setNotice(res.message)
      syncUser(contactKind(newContact) === 'email' ? { email: newContact.trim() } : { phone: newContact.replace(/\D/g, '').replace(/^84/, '0') })
      setNewContact('')
      setCode('')
      setCodeSent(false)
      void refresh()
    },
  })

  if (me.isPending) return <Spin />
  if (me.isError || !me.data) return <Alert type="error" showIcon message={errorText(me.error, 'Không tải được thông tin tài khoản.')} />
  const a = me.data

  return (
    <Space direction="vertical" size="large" style={{ width: '100%', maxWidth: 720 }} data-testid="account-info-page">
      <Typography.Title level={3} style={{ margin: 0 }}>Thông tin tài khoản</Typography.Title>
      {notice && <Alert type="success" showIcon message={notice} closable onClose={() => setNotice('')} />}

      <Card title="Thông tin cá nhân">
        <Space align="start" size="large" wrap>
          <Space direction="vertical" align="center">
            <Avatar size={96} src={a.avatarUrl ?? undefined} icon={<UserOutlined />} alt="Ảnh đại diện" />
            <Upload accept="image/jpeg,image/png,image/webp" showUploadList={false}
              beforeUpload={(file) => { avatar.mutate(file); return false }}>
              <Button icon={<UploadOutlined />} loading={avatar.isPending} data-testid="account-avatar">Đổi ảnh đại diện</Button>
            </Upload>
            {avatar.isError && <Typography.Text type="danger">{errorText(avatar.error, 'Không tải được ảnh.')}</Typography.Text>}
          </Space>
          <Form<ProfileForm> form={form} layout="vertical" style={{ minWidth: 320 }} requiredMark={false}
            onFinish={(v) => { setNotice(''); save.mutate(v) }}>
            <Form.Item label="Họ và tên" name="fullName" rules={[{ required: true, whitespace: true, message: 'Vui lòng nhập họ tên.' }, { max: 100 }]}>
              <Input autoComplete="name" data-testid="account-fullname" />
            </Form.Item>
            <Form.Item label="Giới tính" name="gender">
              <Radio.Group options={(Object.keys(GENDER_LABELS) as Gender[]).map((g) => ({ value: g, label: GENDER_LABELS[g] }))} />
            </Form.Item>
            <Form.Item label="Ngày sinh" name="dateOfBirth">
              <Input type="date" />
            </Form.Item>
            {save.isError && <Alert type="error" showIcon message={errorText(save.error, 'Không lưu được.')} style={{ marginBottom: 16 }} />}
            <Button type="primary" htmlType="submit" loading={save.isPending} data-testid="account-save">Lưu</Button>
          </Form>
        </Space>
      </Card>

      <Card title="Đăng nhập và liên hệ">
        <Descriptions column={1} size="small" style={{ marginBottom: 16 }}>
          <Descriptions.Item label="Số điện thoại">{a.phone ?? 'Chưa có'}</Descriptions.Item>
          <Descriptions.Item label="Email">{a.email ?? 'Chưa có'}</Descriptions.Item>
          <Descriptions.Item label="Tham gia từ">{formatDate(a.createdAt)}</Descriptions.Item>
        </Descriptions>
        <Typography.Paragraph type="secondary">
          Đổi số điện thoại hoặc email: mã xác thực được gửi tới số / email mới, nhập đúng mã thì mới đổi.
        </Typography.Paragraph>
        <Space wrap>
          <Input placeholder="Số điện thoại hoặc email mới" value={newContact} style={{ width: 260 }} aria-label="Liên hệ mới"
            onChange={(e) => { setNewContact(e.target.value); setCodeSent(false) }} data-testid="account-contact" />
          <Button disabled={!contactKind(newContact)} loading={sendCode.isPending} onClick={() => sendCode.mutate()} data-testid="account-contact-send">
            {codeSent ? 'Gửi lại mã' : 'Gửi mã'}
          </Button>
        </Space>
        {codeSent && (
          <Space wrap style={{ marginTop: 12 }}>
            <Input placeholder="Mã 6 số" inputMode="numeric" maxLength={6} value={code} style={{ width: 140 }} aria-label="Mã xác thực"
              onChange={(e) => setCode(e.target.value.replace(/\D/g, ''))} data-testid="account-contact-code" />
            <Button type="primary" disabled={code.length !== 6} loading={confirm.isPending} onClick={() => confirm.mutate()}
              data-testid="account-contact-confirm">Xác nhận</Button>
          </Space>
        )}
        {(sendCode.isError || confirm.isError) && (
          <Alert type="error" showIcon style={{ marginTop: 12 }} message={errorText(sendCode.error ?? confirm.error, 'Không thực hiện được.')} />
        )}
      </Card>
    </Space>
  )
}

export default AccountInfoPage
