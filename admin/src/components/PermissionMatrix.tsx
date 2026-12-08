import { Checkbox, Table, Tooltip, Typography } from 'antd'
import type { Permission } from '../api/admin'
import { ACTION_COLUMNS, buildMatrix, groupState, toggleAll, type MatrixRow } from '../lib/permissionMatrix'

interface Props {
  catalog: Permission[]
  value?: string[]
  onChange?: (value: string[]) => void
  disabled?: boolean
}

/** UC02: function × action matrix with "select all" per module (row), per action (column) and overall. Form control. */
const PermissionMatrix = ({ catalog, value = [], onChange, disabled }: Props) => {
  const rows = buildMatrix(catalog)
  const set = (codes: string[], on: boolean) => onChange?.(toggleAll(value, codes, on))
  const rowCodes = (r: MatrixRow) => Object.values(r.cells).flat().map((p) => p.code)
  const allCodes = catalog.map((p) => p.code)
  const all = groupState(value, allCodes)

  return (
    <Table<MatrixRow>
      rowKey="module"
      size="small"
      bordered
      pagination={false}
      dataSource={rows}
      data-testid="permission-matrix"
      scroll={{ x: 900 }}
      columns={[
        {
          title: (
            <Checkbox {...all} disabled={disabled} onChange={(e) => set(allCodes, e.target.checked)} data-testid="perm-all">
              Phân hệ
            </Checkbox>
          ),
          key: 'module',
          width: 190,
          fixed: 'left',
          render: (_, r) => {
            const codes = rowCodes(r)
            return (
              <Checkbox {...groupState(value, codes)} disabled={disabled} onChange={(e) => set(codes, e.target.checked)}
                aria-label={`Chọn tất cả quyền phân hệ ${r.module}`}>
                <Typography.Text strong>{r.module}</Typography.Text>
              </Checkbox>
            )
          },
        },
        ...ACTION_COLUMNS.map((col) => {
          const codes = rows.flatMap((r) => r.cells[col.key].map((p) => p.code))
          return {
            title: (
              <Checkbox {...groupState(value, codes)} disabled={disabled || codes.length === 0}
                onChange={(e) => set(codes, e.target.checked)} aria-label={`Chọn cả cột ${col.title}`}>
                {col.title}
              </Checkbox>
            ),
            key: col.key,
            render: (_: unknown, r: MatrixRow) => (
              <div className="perm-cell">
                {r.cells[col.key].map((p) => (
                  <Tooltip key={p.code} title={p.code}>
                    <Checkbox checked={value.includes(p.code)} disabled={disabled}
                      onChange={(e) => set([p.code], e.target.checked)}>
                      {p.name}
                    </Checkbox>
                  </Tooltip>
                ))}
              </div>
            ),
          }
        }),
      ]}
    />
  )
}

export default PermissionMatrix
