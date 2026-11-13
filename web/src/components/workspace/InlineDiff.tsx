import { diffWords } from 'diff'
import { useMemo } from 'react'

/** Word diff inline in the running text: removed struck in red, added in teal. */
export function InlineDiff({ before, after, className }: { before: string; after: string; className?: string }) {
  const parts = useMemo(() => diffWords(before, after), [before, after])
  return (
    <div className={className ?? 'whitespace-pre-wrap break-words text-[14.5px] leading-[1.65]'}>
      {parts.map((p, i) =>
        p.added ? (
          <ins key={i} className="rounded-[3px] bg-teal-soft px-0.5 text-teal-strong no-underline">
            {p.value}
          </ins>
        ) : p.removed ? (
          <del key={i} className="rounded-[3px] bg-red-soft px-0.5 text-red line-through decoration-red/60">
            {p.value}
          </del>
        ) : (
          <span key={i}>{p.value}</span>
        ),
      )}
    </div>
  )
}
