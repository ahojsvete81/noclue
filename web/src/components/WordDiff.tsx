import { diffWords } from 'diff'
import { useMemo, useState } from 'react'

const CONTEXT = 140

/** Word-level diff of old vs new markdown; long unchanged stretches collapse to their edges. */
export function WordDiff({ oldText, newText }: { oldText: string; newText: string }) {
  const [expanded, setExpanded] = useState(false)
  const parts = useMemo(() => diffWords(oldText, newText), [oldText, newText])
  const added = parts.filter((p) => p.added).reduce((a, p) => a + p.value.split(/\s+/).filter(Boolean).length, 0)
  const removed = parts.filter((p) => p.removed).reduce((a, p) => a + p.value.split(/\s+/).filter(Boolean).length, 0)

  return (
    <div>
      <div className="mb-1.5 flex items-center gap-2 font-mono text-[11px]">
        <span className="text-teal-strong">+{added} words</span>
        <span className="text-red">−{removed} words</span>
        <button className="ml-auto cursor-pointer font-sans text-[11.5px] text-muted hover:text-fg" onClick={() => setExpanded((x) => !x)}>
          {expanded ? 'Collapse' : 'Show full text'}
        </button>
      </div>
      <div className="scroll-thin max-h-[300px] overflow-y-auto whitespace-pre-wrap break-words rounded-lg border border-line bg-sunken/60 px-3 py-2.5 text-[12.5px] leading-[1.6]">
        {parts.map((p, i) => {
          if (p.added)
            return (
              <ins key={i} className="rounded-[3px] bg-teal-soft text-teal-strong no-underline decoration-transparent">
                {p.value}
              </ins>
            )
          if (p.removed)
            return (
              <del key={i} className="rounded-[3px] bg-red-soft text-red line-through decoration-red/50">
                {p.value}
              </del>
            )
          const v = p.value
          if (expanded || v.length <= CONTEXT * 2 + 40) return <span key={i} className="text-muted">{v}</span>
          const head = i === 0 ? '' : v.slice(0, CONTEXT)
          const tail = i === parts.length - 1 ? '' : v.slice(-CONTEXT)
          return (
            <span key={i} className="text-muted">
              {head}
              <span className="mx-0.5 rounded bg-surface px-1.5 font-mono text-[10.5px] text-faint ring-1 ring-line">… {v.length - head.length - tail.length} chars …</span>
              {tail}
            </span>
          )
        })}
      </div>
    </div>
  )
}
