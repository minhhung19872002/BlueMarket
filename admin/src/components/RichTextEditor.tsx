import { useEffect, useRef } from 'react'
import { Button, Space, Tooltip } from 'antd'
import {
  BoldOutlined, ItalicOutlined, LinkOutlined, OrderedListOutlined, PictureOutlined, UnderlineOutlined, UnorderedListOutlined,
} from '@ant-design/icons'

/**
 * Small rich-text editor (UC08 giới thiệu, bài viết) on a contentEditable area — headings, bold / italic / underline,
 * lists, links and images by URL. The server sanitises whatever HTML arrives (IHtmlSanitizer), so this is only an
 * authoring aid, not a security boundary.
 */
const RichTextEditor = ({ value, onChange, placeholder, testId, minHeight = 200 }: {
  value: string; onChange: (html: string) => void; placeholder?: string; testId?: string; minHeight?: number
}) => {
  const area = useRef<HTMLDivElement>(null)

  // Only push outside changes into the DOM: rewriting it on every keystroke would move the caret
  useEffect(() => {
    if (area.current && area.current.innerHTML !== value) area.current.innerHTML = value
  }, [value])

  const run = (command: string, arg?: string) => {
    area.current?.focus()
    document.execCommand(command, false, arg)
    onChange(area.current?.innerHTML ?? '')
  }
  const askUrl = (label: string) => {
    const url = window.prompt(label, 'https://')?.trim()
    return url && /^https?:\/\//i.test(url) ? url : null
  }

  const tool = (title: string, icon: JSX.Element, action: () => void) => (
    <Tooltip title={title}><Button size="small" icon={icon} aria-label={title} onMouseDown={(e) => e.preventDefault()} onClick={action} /></Tooltip>
  )

  return (
    <div className="rte">
      <Space size={4} wrap className="rte-toolbar">
        <Button size="small" onMouseDown={(e) => e.preventDefault()} onClick={() => run('formatBlock', 'H2')}>Tiêu đề</Button>
        <Button size="small" onMouseDown={(e) => e.preventDefault()} onClick={() => run('formatBlock', 'P')}>Đoạn văn</Button>
        {tool('Đậm', <BoldOutlined />, () => run('bold'))}
        {tool('Nghiêng', <ItalicOutlined />, () => run('italic'))}
        {tool('Gạch chân', <UnderlineOutlined />, () => run('underline'))}
        {tool('Danh sách', <UnorderedListOutlined />, () => run('insertUnorderedList'))}
        {tool('Danh sách số', <OrderedListOutlined />, () => run('insertOrderedList'))}
        {tool('Liên kết', <LinkOutlined />, () => { const url = askUrl('Địa chỉ liên kết'); if (url) run('createLink', url) })}
        {tool('Chèn ảnh (URL)', <PictureOutlined />, () => { const url = askUrl('Địa chỉ ảnh'); if (url) run('insertImage', url) })}
      </Space>
      <div ref={area} className="rte-area" contentEditable suppressContentEditableWarning role="textbox" aria-multiline="true"
        aria-label={placeholder} data-placeholder={placeholder} data-testid={testId} style={{ minHeight }}
        onInput={() => onChange(area.current?.innerHTML ?? '')} />
    </div>
  )
}

export default RichTextEditor
