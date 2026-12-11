import { useRef, useState } from 'react'
import type { FileSummary } from '../api/types'
import { cx, formatBytes, relTime } from '../lib'
import { Button, Icon, Spinner } from './ui'

export function FileDrop({
  onFiles,
  busy,
  label = 'Drop the RFP here',
  hint = 'PDF, DOCX, PPTX, XLSX, CSV, TXT or MD',
  compact,
}: {
  onFiles: (files: File[]) => void
  busy?: boolean
  label?: string
  hint?: string
  compact?: boolean
}) {
  const input = useRef<HTMLInputElement>(null)
  const [over, setOver] = useState(false)
  const depth = useRef(0)

  return (
    <div
      onDragEnter={(e) => {
        e.preventDefault()
        depth.current++
        setOver(true)
      }}
      onDragOver={(e) => e.preventDefault()}
      onDragLeave={() => {
        depth.current = Math.max(0, depth.current - 1)
        if (depth.current === 0) setOver(false)
      }}
      onDrop={(e) => {
        e.preventDefault()
        depth.current = 0
        setOver(false)
        const files = Array.from(e.dataTransfer.files)
        if (files.length) onFiles(files)
      }}
      className={cx(
        'group relative flex items-center gap-3 rounded-xl border border-dashed transition-all',
        compact ? 'px-3 py-2.5' : 'px-4 py-4',
        over ? 'border-violet bg-violet-soft/60 scale-[1.01]' : 'border-line-strong bg-sunken/60 hover:border-faint',
      )}
    >
      <div className={cx('grid shrink-0 place-items-center rounded-lg bg-surface text-muted shadow-card', compact ? 'size-8' : 'size-10', over && 'text-violet')}>
        {busy ? <Spinner /> : <Icon name="upload" className="size-4.5" />}
      </div>
      <div className="min-w-0 flex-1">
        <div className="text-[13.5px] font-medium">{busy ? 'Uploading and extracting text…' : over ? 'Release to upload' : label}</div>
        <div className="text-xs text-muted">{hint}</div>
      </div>
      <Button size="sm" onClick={() => input.current?.click()} disabled={busy}>
        Browse
      </Button>
      <input
        ref={input}
        type="file"
        multiple
        className="hidden"
        accept=".pdf,.docx,.pptx,.xlsx,.xlsm,.csv,.txt,.md,application/pdf,text/plain,text/markdown,text/csv,application/vnd.openxmlformats-officedocument.wordprocessingml.document,application/vnd.openxmlformats-officedocument.spreadsheetml.sheet,application/vnd.openxmlformats-officedocument.presentationml.presentation"
        onChange={(e) => {
          const files = Array.from(e.target.files ?? [])
          if (files.length) onFiles(files)
          e.target.value = ''
        }}
      />
    </div>
  )
}

export function FileList({ files, onDelete, deletingId }: { files: FileSummary[]; onDelete?: (f: FileSummary) => void; deletingId?: number | null }) {
  if (files.length === 0) return null
  return (
    <ul className="divide-y divide-line">
      {files.map((f) => (
        <li key={f.id} className="fade-in flex items-center gap-3 py-2.5">
          <div className="grid size-8 shrink-0 place-items-center rounded-md bg-sunken text-muted">
            <Icon name="file" />
          </div>
          <div className="min-w-0 flex-1">
            <div className="truncate text-[13px] font-medium" title={f.fileName}>
              {f.fileName}
            </div>
            <div className="flex flex-wrap gap-x-2 text-[11.5px] text-muted">
              <span className="font-mono">{formatBytes(f.sizeBytes)}</span>
              {f.pageCount > 0 && <span className="font-mono">{f.pageCount} p.</span>}
              <span className="font-mono">{f.textLength.toLocaleString('en')} chars</span>
              <span>· {f.uploadedBy || 'unknown'} · {relTime(f.createdAt)}</span>
            </div>
          </div>
          {onDelete && (
            <Button size="sm" variant="ghost" icon="trash" aria-label="Delete file" loading={deletingId === f.id} onClick={() => onDelete(f)} />
          )}
        </li>
      ))}
    </ul>
  )
}
