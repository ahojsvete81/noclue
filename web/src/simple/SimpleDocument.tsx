import { useMemo, useState } from 'react'
import Markdown, { type Components } from 'react-markdown'
import remarkGfm from 'remark-gfm'
import type { JudgeFinding } from '../api/score'
import type { AnnotationSpan, AnnotationsView } from '../api/workspace'
import { Button, Icon, inputCls } from '../components/ui'
import { annIds, annotateMarkdown } from '../components/workspace/annotate'
import { splitSegments, type Para } from '../components/workspace/paragraphs'
import { cx } from '../lib'
import {
  buildFallbackSpans,
  isYellowSpan,
  normText,
  replaceParagraphInContent,
  replaceSpanInParagraph,
  tbdHint,
} from './highlights'

function spanKindLabel(s: AnnotationSpan): string {
  switch (s.kind) {
    case 'tbd':
      return 'Incomplete placeholder [TBD]'
    case 'unsourced':
      return 'Unsourced figure'
    case 'finding':
      return 'Weak passage (AI review)'
    case 'requirement':
      return 'Unconfirmed requirement'
    default:
      return s.label || 'Needs review'
  }
}

function spanHighlightClass(list: AnnotationSpan[], active: boolean): string {
  const hasUnsourced = list.some((s) => s.kind === 'unsourced')
  const hasTbd = list.some((s) => s.kind === 'tbd')
  const ring = active ? 'ring-2 ring-amber-500/80 shadow-xs' : ''
  if (hasUnsourced) {
    return cx(
      'cursor-pointer rounded-[3px] bg-amber-200/90 px-0.5 text-amber-950 underline decoration-amber-600 decoration-2 underline-offset-2 transition hover:bg-amber-300/90 dark:bg-amber-400/30 dark:text-amber-100',
      ring,
    )
  }
  if (hasTbd) {
    return cx(
      'cursor-pointer rounded-[3px] bg-yellow-300/90 px-1 py-0.5 font-medium text-yellow-950 border-b-2 border-yellow-600 transition hover:bg-yellow-300 dark:bg-yellow-400/35 dark:text-yellow-100 dark:border-yellow-400',
      ring,
    )
  }
  return cx(
    'cursor-pointer rounded-[3px] bg-yellow-200/80 px-0.5 text-yellow-950 border-b-2 border-dashed border-yellow-500 transition hover:bg-yellow-200 dark:bg-yellow-400/25 dark:text-yellow-100 dark:border-yellow-400/80',
    ring,
  )
}

export function SimpleDocument({
  content,
  ann,
  findings,
  highlightEnabled,
  canEdit,
  ownerName,
  onSwitchToOwner,
  saving,
  onSaveContent,
  onSelectQuestion,
}: {
  content: string
  ann: AnnotationsView | null
  findings: JudgeFinding[]
  highlightEnabled: boolean
  canEdit: boolean
  ownerName: string | null
  onSwitchToOwner?: () => void
  saving?: boolean
  onSaveContent: (newContent: string) => Promise<void>
  onSelectQuestion?: (questionId: string) => void
}) {
  const segments = useMemo(() => splitSegments(content), [content])
  const [selected, setSelected] = useState<{ paraIndex: number; spans: AnnotationSpan[] } | null>(null)
  const [editingPara, setEditingPara] = useState<number | null>(null)

  const handleReplaceSpan = async (para: Para, span: AnnotationSpan, value: string) => {
    if (!canEdit) return
    const updatedPara = replaceSpanInParagraph(para.text, span.start, span.end, value, span.kind === 'tbd')
    const updatedFull = replaceParagraphInContent(content, para.index, updatedPara)
    await onSaveContent(updatedFull)
    setSelected(null)
  }

  const handleSaveParagraph = async (para: Para, newParaText: string) => {
    if (!canEdit) return
    const updatedFull = replaceParagraphInContent(content, para.index, newParaText)
    await onSaveContent(updatedFull)
    setEditingPara(null)
  }

  return (
    <div className="space-y-2">
      <div className="flex items-center justify-between px-3 text-[11.5px] text-faint">
        <span>
          {canEdit
            ? 'Click any yellow highlight to replace it inline, or double-click any paragraph to edit in place.'
            : ownerName
              ? `Read-only — only ${ownerName} can edit this section. Click any yellow highlight to inspect details.`
              : 'Read-only — assign an expert above to enable editing.'}
        </span>
      </div>
      {segments.map((seg, i) => {
        if (seg.kind === 'heading') {
          return (
            <div key={`h-${i}`} className="md px-3 pt-2">
              <Markdown remarkPlugins={[remarkGfm]}>{seg.text}</Markdown>
            </div>
          )
        }
        if (seg.kind === 'rule') {
          return <hr key={`r-${i}`} className="my-4 border-line" />
        }
        const a = ann?.paragraphs[seg.index]
        const useBackend = !!a && normText(a.text) === normText(seg.text)
        const spans = highlightEnabled
          ? useBackend
            ? a.spans.filter(isYellowSpan)
            : buildFallbackSpans(seg.text, findings)
          : []
        const paraSelected = selected?.paraIndex === seg.index ? selected.spans : null
        const hasIssues = highlightEnabled && (spans.length > 0 || (useBackend && (a.state === 'partial' || a.state === 'problem')))

        return (
          <SimpleParagraph
            key={`p-${seg.index}`}
            para={seg}
            spans={spans}
            hasIssues={hasIssues}
            canEdit={canEdit}
            ownerName={ownerName}
            onSwitchToOwner={onSwitchToOwner}
            isEditing={canEdit && editingPara === seg.index}
            saving={!!saving}
            selectedSpans={paraSelected}
            onStartEdit={() => {
              if (!canEdit) return
              setSelected(null)
              setEditingPara(seg.index)
            }}
            onCancelEdit={() => setEditingPara(null)}
            onSaveEdit={(val) => handleSaveParagraph(seg, val)}
            onSelectSpans={(list) => {
              setEditingPara(null)
              setSelected((prev) =>
                prev && prev.paraIndex === seg.index && prev.spans.map((x) => x.id).join(',') === list.map((x) => x.id).join(',')
                  ? null
                  : { paraIndex: seg.index, spans: list },
              )
            }}
            onReplaceSpan={(span, val) => handleReplaceSpan(seg, span, val)}
            onCloseDetail={() => setSelected(null)}
            onSelectQuestion={onSelectQuestion}
          />
        )
      })}
    </div>
  )
}

function SimpleParagraph({
  para,
  spans,
  hasIssues,
  canEdit,
  ownerName,
  onSwitchToOwner,
  isEditing,
  saving,
  selectedSpans,
  onStartEdit,
  onCancelEdit,
  onSaveEdit,
  onSelectSpans,
  onReplaceSpan,
  onCloseDetail,
  onSelectQuestion,
}: {
  para: Para
  spans: AnnotationSpan[]
  hasIssues: boolean
  canEdit: boolean
  ownerName: string | null
  onSwitchToOwner?: () => void
  isEditing: boolean
  saving: boolean
  selectedSpans: AnnotationSpan[] | null
  onStartEdit: () => void
  onCancelEdit: () => void
  onSaveEdit: (newParaText: string) => Promise<void>
  onSelectSpans: (spans: AnnotationSpan[]) => void
  onReplaceSpan: (span: AnnotationSpan, value: string) => Promise<void>
  onCloseDetail: () => void
  onSelectQuestion?: (questionId: string) => void
}) {
  const [paraDraft, setParaDraft] = useState(para.text)
  const md = useMemo(() => (spans.length > 0 ? annotateMarkdown(para.text, spans) : para.text), [para.text, spans])
  const selectedIds = useMemo(() => new Set((selectedSpans ?? []).map((s) => s.id)), [selectedSpans])

  const components = useMemo<Components>(() => {
    const byId = new Map(spans.map((s) => [s.id, s]))
    return {
      a: ({ href, children }) => {
        const ids = annIds(href)
        if (!ids) {
          return (
            <a href={href} target="_blank" rel="noreferrer">
              {children}
            </a>
          )
        }
        const list = ids.map((id) => byId.get(id)).filter((s): s is AnnotationSpan => !!s)
        if (list.length === 0) return <>{children}</>
        const active = list.some((s) => selectedIds.has(s.id))
        const tip = list.map((s) => `${spanKindLabel(s)}${s.detail ? `: ${s.detail}` : s.label ? `: ${s.label}` : ''}`).join('\n')
        return (
          <mark
            role="button"
            tabIndex={0}
            title={canEdit ? `${tip}\n(Click to edit inline)` : tip}
            onClick={(e) => {
              e.preventDefault()
              e.stopPropagation()
              onSelectSpans(list)
            }}
            onKeyDown={(e) => {
              if (e.key === 'Enter' || e.key === ' ') {
                e.preventDefault()
                onSelectSpans(list)
              }
            }}
            className={spanHighlightClass(list, active)}
          >
            {children}
          </mark>
        )
      },
    }
  }, [spans, selectedIds, canEdit, onSelectSpans])

  if (isEditing && canEdit) {
    const rows = Math.max(3, Math.min(14, paraDraft.split('\n').length + 1))
    return (
      <div className="fade-in rounded-xl border border-teal/50 bg-surface p-3 shadow-card">
        <textarea
          value={paraDraft}
          rows={rows}
          autoFocus
          disabled={saving}
          onChange={(e) => setParaDraft(e.target.value)}
          onKeyDown={(e) => {
            if (e.key === 'Escape') onCancelEdit()
            if ((e.metaKey || e.ctrlKey) && e.key === 'Enter' && paraDraft !== para.text) {
              e.preventDefault()
              void onSaveEdit(paraDraft)
            }
          }}
          className={cx(inputCls, 'w-full resize-y font-mono text-[13px] leading-relaxed')}
        />
        <div className="mt-2 flex items-center justify-between gap-2">
          <span className="text-[11.5px] text-faint">Ctrl+Enter to save · Esc to cancel</span>
          <div className="flex items-center gap-1.5">
            <Button size="sm" variant="ghost" disabled={saving} onClick={onCancelEdit}>
              Cancel
            </Button>
            <Button
              size="sm"
              variant="primary"
              icon="check"
              loading={saving}
              disabled={paraDraft === para.text}
              onClick={() => void onSaveEdit(paraDraft)}
            >
              Save paragraph
            </Button>
          </div>
        </div>
      </div>
    )
  }

  return (
    <div
      onDoubleClick={() => {
        if (!canEdit) return
        setParaDraft(para.text)
        onStartEdit()
      }}
      className={cx(
        'group relative rounded-lg px-3 py-1.5 transition',
        hasIssues
          ? 'border-l-[3px] border-yellow-400 bg-yellow-50/45 hover:bg-yellow-50/75 dark:bg-yellow-500/5 dark:hover:bg-yellow-500/10'
          : 'border-l-[3px] border-transparent hover:bg-sunken/40',
      )}
    >
      {canEdit && (
        <button
          type="button"
          title="Edit this paragraph inline"
          onClick={() => {
            setParaDraft(para.text)
            onStartEdit()
          }}
          className="absolute right-2 top-1.5 z-10 inline-flex cursor-pointer items-center gap-1 rounded-md border border-line bg-surface/95 px-2 py-0.5 text-[11px] font-medium text-muted opacity-0 shadow-xs transition hover:border-line-strong hover:text-fg group-hover:opacity-100"
        >
          <Icon name="edit" className="size-3" />
          Edit
        </button>
      )}

      <div className="md scroll-thin overflow-x-auto">
        <Markdown remarkPlugins={[remarkGfm]} components={components}>
          {md}
        </Markdown>
      </div>

      {selectedSpans && selectedSpans.length > 0 && (
        <InlineSpanEditor
          key={selectedSpans.map((s) => s.id).join('-')}
          paraText={para.text}
          spans={selectedSpans}
          canEdit={canEdit}
          ownerName={ownerName}
          onSwitchToOwner={onSwitchToOwner}
          saving={saving}
          onReplace={onReplaceSpan}
          onClose={onCloseDetail}
          onSelectQuestion={onSelectQuestion}
        />
      )}
    </div>
  )
}

function InlineSpanEditor({
  paraText,
  spans,
  canEdit,
  ownerName,
  onSwitchToOwner,
  saving,
  onReplace,
  onClose,
  onSelectQuestion,
}: {
  paraText: string
  spans: AnnotationSpan[]
  canEdit: boolean
  ownerName: string | null
  onSwitchToOwner?: () => void
  saving: boolean
  onReplace: (span: AnnotationSpan, value: string) => Promise<void>
  onClose: () => void
  onSelectQuestion?: (questionId: string) => void
}) {
  // Pick the primary span to edit (prefer TBD, then unsourced, then first)
  const primary = spans.find((s) => s.kind === 'tbd') ?? spans.find((s) => s.kind === 'unsourced') ?? spans[0]!
  const rawSlice = paraText.slice(primary.start, primary.end)
  const isTbd = primary.kind === 'tbd'
  const [value, setValue] = useState(isTbd ? '' : rawSlice)

  const handleSubmit = (e: React.FormEvent) => {
    e.preventDefault()
    if (!canEdit) return
    const trimmed = value.trim()
    if (!trimmed) return
    void onReplace(primary, trimmed)
  }

  return (
    <div className="fade-in mt-2 rounded-xl border border-yellow-300 bg-yellow-50/95 p-3 text-[12.5px] text-yellow-950 shadow-card dark:border-yellow-500/40 dark:bg-yellow-950/50 dark:text-yellow-100">
      <div className="flex items-start justify-between gap-2">
        <div className="space-y-1">
          {spans.map((s) => (
            <div key={s.id}>
              <span className="font-semibold">{spanKindLabel(s)}</span>
              {(s.detail || s.label) && <span className="ml-1.5 opacity-85">— {s.detail || s.label}</span>}
            </div>
          ))}
        </div>
        <button
          type="button"
          onClick={onClose}
          className="cursor-pointer rounded px-1.5 py-0.5 text-xs opacity-60 hover:bg-yellow-200/60 hover:opacity-100"
          aria-label="Close"
        >
          ✕
        </button>
      </div>

      {canEdit ? (
        <form onSubmit={handleSubmit} className="mt-2.5 flex flex-wrap items-center gap-2">
          <input
            type="text"
            value={value}
            autoFocus
            disabled={saving}
            onChange={(e) => setValue(e.target.value)}
            onKeyDown={(e) => {
              if (e.key === 'Escape') onClose()
            }}
            placeholder={isTbd ? `Replace with: ${tbdHint(rawSlice)}…` : 'Edit highlighted text…'}
            className={cx(inputCls, 'h-8 min-w-[220px] flex-1 bg-surface py-1 text-[13px] text-fg')}
          />
          <Button type="submit" size="sm" variant="primary" icon="check" loading={saving} disabled={saving || !value.trim()}>
            {isTbd ? 'Fill in' : 'Replace'}
          </Button>
          {primary.questionId && onSelectQuestion && (
            <Button type="button" size="sm" variant="ghost" onClick={() => onSelectQuestion(primary.questionId!)}>
              Question →
            </Button>
          )}
        </form>
      ) : (
        <div className="mt-2 flex flex-wrap items-center justify-between gap-2 border-t border-yellow-300/60 pt-2 text-[12px] dark:border-yellow-500/30">
          <span className="opacity-85">
            {ownerName ? `Only ${ownerName} can edit this section.` : 'Assign an expert to this section to edit it.'}
          </span>
          <div className="flex items-center gap-2">
            {ownerName && onSwitchToOwner && (
              <button
                type="button"
                onClick={onSwitchToOwner}
                className="cursor-pointer rounded bg-yellow-200/80 px-2 py-0.5 text-[11.5px] font-semibold text-yellow-950 hover:bg-yellow-300 dark:bg-yellow-500/30 dark:text-yellow-100"
              >
                Switch to {ownerName}
              </button>
            )}
            {primary.questionId && onSelectQuestion && (
              <button
                type="button"
                onClick={() => onSelectQuestion(primary.questionId!)}
                className="cursor-pointer text-[11.5px] font-semibold underline"
              >
                Question →
              </button>
            )}
          </div>
        </div>
      )}
    </div>
  )
}
