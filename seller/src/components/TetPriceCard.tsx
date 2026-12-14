import { useEffect, useState } from 'react'
import { App, Button, Card, InputNumber, Table, Typography } from 'antd'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { tetPriceApi, type TetPriceSku } from '../api/tetPrices'
import { ApiError } from '../api/http'
import { formatPrice } from '../lib/money'
import { formatDate } from '../lib/datetime'

/**
 * UC09 "giá ưu đãi Chợ Tết" of each variant of a saved product. It applies only during the programme period (set by the
 * platform); a cheaper shop discount or Flash Sale still wins. Empty = no Chợ Tết price.
 */
const TetPriceCard = ({ shopId, productId }: { shopId: string; productId: string }) => {
  const { message } = App.useApp()
  const queryClient = useQueryClient()
  const key = ['tet-prices', shopId, productId]
  const query = useQuery({ queryKey: key, queryFn: () => tetPriceApi.get(shopId, productId) })
  const [draft, setDraft] = useState<Record<string, number | null>>({})
  const [saving, setSaving] = useState(false)
  useEffect(() => {
    if (query.data) setDraft(Object.fromEntries(query.data.skus.map((s) => [s.skuId, s.tetPrice])))
  }, [query.data])

  const save = async () => {
    setSaving(true)
    try {
      const data = await tetPriceApi.save(shopId, productId, Object.entries(draft).map(([skuId, tetPrice]) => ({ skuId, tetPrice: tetPrice || null })))
      queryClient.setQueryData(key, data.data)
      message.success(data.message ?? 'Đã lưu giá ưu đãi Chợ Tết.')
    } catch (err) {
      message.error(err instanceof ApiError ? (err.fieldErrors[0]?.message ?? err.message) : 'Không lưu được giá ưu đãi Chợ Tết.')
    } finally {
      setSaving(false)
    }
  }

  const variant = (s: TetPriceSku) => [s.option1, s.option2].filter(Boolean).join(' / ') || 'Mặc định'
  return (
    <Card title="Giá ưu đãi Chợ Tết" loading={query.isLoading} data-testid="tet-price-card"
      extra={<Button type="primary" loading={saving} onClick={() => void save()} data-testid="tet-price-save">Lưu giá Chợ Tết</Button>}>
      {query.data && (
        <Typography.Paragraph type="secondary">
          Áp dụng từ {formatDate(query.data.from)} đến hết {formatDate(query.data.to)} (do Ban tổ chức cấu hình). Giá phải thấp hơn giá bán;
          để trống nếu phân loại không có giá Chợ Tết. Nếu cùng lúc có chương trình giảm giá / Flash Sale rẻ hơn thì khách được giá rẻ hơn.
        </Typography.Paragraph>
      )}
      <Table<TetPriceSku> scroll={{ x: 'max-content' }} rowKey="skuId" size="small" pagination={false} dataSource={query.data?.skus ?? []}
        columns={[
          { title: 'Phân loại', render: (_, s) => <>{variant(s)}{s.sellerSku && <Typography.Text type="secondary"> · {s.sellerSku}</Typography.Text>}</> },
          { title: 'Giá niêm yết', dataIndex: 'originalPrice', render: formatPrice },
          { title: 'Giá bán', dataIndex: 'price', render: formatPrice },
          {
            title: 'Giá ưu đãi Chợ Tết',
            render: (_, s) => (
              <InputNumber<number> min={0} max={s.price - 1} step={1000} style={{ width: 180 }} addonAfter="₫"
                value={draft[s.skuId] ?? null} onChange={(v) => setDraft((d) => ({ ...d, [s.skuId]: v }))}
                aria-label={`Giá ưu đãi Chợ Tết – ${variant(s)}`} data-testid="tet-price-input" />
            ),
          },
        ]} />
    </Card>
  )
}

export default TetPriceCard
