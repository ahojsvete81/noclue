import { useQuery } from '@tanstack/react-query'
import { api } from '../api/client'
import type { SourceRef } from '../api/types'
import { cx } from '../lib'
import { usePersona } from '../persona'
import { Icon } from './ui'

const kindLabel: Record<string, { label: string; cls: string }> = {
  rfp: { label: 'RFP', cls: 'bg-teal-soft text-teal-strong' },
  kb_document: { label: 'KB document', cls: 'bg-sunken text-muted' },
  kb_project: { label: 'Past project', cls: 'bg-sunken text-muted' },
  material: { label: 'Material', cls: 'bg-violet-soft text-violet' },
  expert: { label: 'Expert', cls: 'bg-amber-soft text-amber' },
}

/** Resolves "kb_document:7", "kb_project:3", "expert:3" / "expert:Jane Doe" to a readable name. */
function useRefResolver() {
  const docs = useQuery({ queryKey: ['documents'], queryFn: api.documents, staleTime: 60_000 })
  const projects = useQuery({ queryKey: ['kbProjects'], queryFn: api.kbProjects, staleTime: 60_000 })
  const { expertById } = usePersona()
  return (s: SourceRef) => {
    const m = /^(kb_document|kb_project|expert):(.+)$/.exec(s.ref)
    if (!m) return s.ref
    const [, kind, rest] = m
    const n = Number(rest)
    if (kind === 'kb_document' && Number.isFinite(n)) return docs.data?.find((d) => d.id === n)?.title ?? s.ref
    if (kind === 'kb_project' && Number.isFinite(n)) return projects.data?.find((d) => d.id === n)?.name ?? s.ref
    if (kind === 'expert') return Number.isFinite(n) ? (expertById(n)?.name ?? s.ref) : rest!
    return s.ref
  }
}

export function SourceList({ sources, className }: { sources: SourceRef[]; className?: string }) {
  const resolve = useRefResolver()
  if (!sources.length) return null
  return (
    <ul className={cx('space-y-1.5', className)}>
      {sources.map((s, i) => {
        const k = kindLabel[s.kind] ?? { label: s.kind, cls: 'bg-sunken text-muted' }
        const name = resolve(s)
        return (
          <li key={i} className="text-[12.5px]">
            <div className="flex flex-wrap items-center gap-1.5">
              <span className={cx('rounded px-1.5 py-px text-[10.5px] font-semibold uppercase tracking-[0.04em]', k.cls)}>{k.label}</span>
              <span className="font-mono text-[11.5px] text-muted" title={s.ref}>
                {name}
              </span>
            </div>
            {s.quote && (
              <blockquote className="mt-1 flex gap-1.5 rounded-md border-l-2 border-teal/50 bg-sunken/70 px-2.5 py-1.5 text-[12.5px] italic text-fg/85">
                <Icon name="quote" className="mt-0.5 size-3 text-faint" />
                <span className="min-w-0 break-words">{s.quote}</span>
              </blockquote>
            )}
          </li>
        )
      })}
    </ul>
  )
}
