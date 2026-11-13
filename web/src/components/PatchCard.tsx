import { useState, type ReactNode } from 'react'
import type { ItemUpdate, Section, SectionPatch } from '../api/types'
import { cx, errorText, relTime } from '../lib'
import { SourceList } from './Sources'
import { Avatar, Button, Chip, Icon, ItemStateChip } from './ui'
import { WordDiff } from './WordDiff'

/** Scrolls to a patch card and flashes it (used by "Used in proposed change #N"). */
export function focusPatch(id: number) {
  const el = document.getElementById(`patch-${id}`)
  if (!el) return false
  el.scrollIntoView({ behavior: 'smooth', block: 'center' })
  el.classList.remove('patch-flash')
  void el.offsetWidth
  el.classList.add('patch-flash')
  setTimeout(() => el.classList.remove('patch-flash'), 1800)
  return true
}

const short = (s: string | null | undefined, n = 160) => (!s ? '' : s.length > n ? s.slice(0, n - 1).trimEnd() + '…' : s)

export function PatchCard({
  patch,
  section,
  onAccept,
  onReject,
  busy,
  error,
  diff,
}: {
  patch: SectionPatch
  /** paragraph-level diff to show instead of the whole-text word diff (section workspace, tables stay tables) */
  diff?: ReactNode
  section: Section
  onAccept: () => void
  onReject: () => void
  busy?: 'accept' | 'reject' | null
  error?: unknown
}) {
  const [open, setOpen] = useState(false)
  const proposed = patch.status === 'proposed'
  const fromAnswers = patch.origin === 'answers'
  const stale = proposed && patch.baseVersion !== section.version
  const itemsByKey = new Map(section.items.map((i) => [i.key, i]))
  const contentChanged = patch.newContent != null && patch.newContent !== section.content
  const answers = (patch.questionIds ?? []).map((id) => section.questions.find((q) => q.id === id)).filter((q) => !!q)
  const expanded = proposed || open

  const title = fromAnswers
    ? `Agent incorporated ${answers.length || patch.questionIds?.length || 0} answer${(answers.length || patch.questionIds?.length) === 1 ? '' : 's'}`
    : 'Proposed patch'

  return (
    <div
      id={`patch-${patch.id}`}
      className={cx(
        'fade-in scroll-mt-24 overflow-hidden rounded-xl border bg-surface transition-shadow',
        proposed ? (fromAnswers ? 'border-teal/45 shadow-pop' : 'border-violet/40 shadow-pop') : 'border-line opacity-80',
      )}
    >
      <button
        type="button"
        disabled={proposed}
        onClick={() => setOpen((x) => !x)}
        className={cx(
          'flex w-full items-start gap-2.5 px-3.5 py-2.5 text-left',
          proposed ? (fromAnswers ? 'bg-teal-soft/60' : 'bg-violet-soft/60') : 'cursor-pointer bg-sunken/60 hover:bg-sunken',
        )}
      >
        <div
          className={cx(
            'mt-0.5 grid size-6 shrink-0 place-items-center rounded-md',
            proposed
              ? fromAnswers
                ? 'bg-teal text-white dark:text-[#06201c]'
                : 'bg-violet text-white dark:text-[#120d2b]'
              : 'bg-surface text-muted ring-1 ring-line',
          )}
        >
          <Icon name={fromAnswers ? 'sparkle' : 'edit'} className="size-3.5" />
        </div>
        <div className="min-w-0 flex-1">
          <div className="flex flex-wrap items-center gap-2">
            <span className={cx('text-[11px] font-semibold uppercase tracking-[0.06em]', fromAnswers ? 'text-teal-strong' : 'text-violet')}>{title}</span>
            <span className="font-mono text-[11px] text-faint">
              #{patch.id} · base v{patch.baseVersion}
            </span>
            {patch.status === 'accepted' && <Chip tone="teal">Accepted{patch.decidedBy ? ` by ${patch.decidedBy}` : ''}</Chip>}
            {patch.status === 'rejected' && <Chip tone="neutral">Rejected{patch.decidedBy ? ` by ${patch.decidedBy}` : ''}</Chip>}
            {patch.status === 'superseded' && <Chip tone="neutral">Replaced by a newer proposal</Chip>}
          </div>
          <div className="mt-0.5 text-[13.5px] font-medium leading-snug">{patch.summary || 'Untitled change'}</div>
        </div>
        {!proposed && <Icon name="chevron" className={cx('mt-1 size-3.5 text-faint transition', open && 'rotate-90')} />}
      </button>

      {expanded && (
        <div className="space-y-3 px-3.5 py-3">
          {answers.length > 0 && (
            <div>
              <div className="mb-1.5 text-[11px] font-medium uppercase tracking-[0.06em] text-faint">Based on these answers</div>
              <ul className="space-y-1.5">
                {answers.map((q) => (
                  <li key={q.id} className="rounded-lg border border-line bg-sunken/50 px-2.5 py-2 text-[12.5px]">
                    <div className="text-muted">{q.text}</div>
                    <div className="mt-1 flex items-start gap-1.5">
                      <Avatar name={q.answeredBy || '?'} className="size-5 text-[9px]" />
                      <span className="min-w-0">
                        <span className="font-medium">{q.answeredBy || 'Expert'}:</span> <span className="text-fg/85">“{short(q.answer)}”</span>
                      </span>
                    </div>
                  </li>
                ))}
              </ul>
            </div>
          )}

          {patch.itemUpdates.length > 0 && (
            <div>
              <div className="mb-1.5 text-[11px] font-medium uppercase tracking-[0.06em] text-faint">Checklist changes</div>
              <ul className="space-y-2">
                {patch.itemUpdates.map((u) => (
                  <ItemChange key={u.key} u={u} cur={itemsByKey.get(u.key)} />
                ))}
              </ul>
            </div>
          )}

          {patch.newContent != null &&
            (contentChanged ? (
              <div>
                <div className="mb-1.5 text-[11px] font-medium uppercase tracking-[0.06em] text-faint">Text changes</div>
                {diff ?? <WordDiff oldText={section.content} newText={patch.newContent} />}
              </div>
            ) : proposed ? (
              <div className="text-xs text-muted">Content unchanged.</div>
            ) : null)}

          {stale && (
            <div className="flex items-start gap-2 rounded-lg bg-amber-soft px-2.5 py-2 text-[12.5px] text-amber">
              <Icon name="info" className="mt-0.5 size-3.5" />
              The section changed since this patch was proposed (v{patch.baseVersion} → v{section.version}). Accepting will likely be refused.
            </div>
          )}
          {error ? (
            <div className="rounded-lg bg-red-soft px-2.5 py-2 text-[12.5px] text-red">
              {(error as { status?: number }).status === 409 ? 'Conflict: the section has changed since this patch was proposed.' : errorText(error)}
            </div>
          ) : null}

          {proposed && (
            <div className="flex items-center gap-2 pt-0.5">
              <Button variant="teal" size="sm" icon="check" onClick={onAccept} loading={busy === 'accept'} disabled={!!busy}>
                Accept
              </Button>
              <Button variant="secondary" size="sm" icon="x" onClick={onReject} loading={busy === 'reject'} disabled={!!busy}>
                Reject
              </Button>
              <span className="ml-auto text-[11px] text-faint">{relTime(patch.createdAt)}</span>
            </div>
          )}
        </div>
      )}
    </div>
  )
}

function ItemChange({ u, cur }: { u: ItemUpdate; cur?: { text: string; state: string } }) {
  return (
    <li className="rounded-lg border border-line px-2.5 py-2">
      <div className="flex flex-wrap items-center gap-1.5">
        {cur && <ItemStateChip state={cur.state} />}
        <Icon name="arrow" className="size-3.5 text-faint" />
        <ItemStateChip state={u.state} />
        <span className="ml-1 min-w-0 flex-1 text-[13px] font-medium">{cur?.text ?? u.key}</span>
      </div>
      {u.reason && (
        <div className="mt-1.5 flex gap-1.5 text-[12.5px] text-fg/85">
          <span className="shrink-0 font-semibold text-muted">Why:</span>
          <span>{u.reason}</span>
        </div>
      )}
      {u.note && <div className="mt-1 text-[12.5px] text-muted">{u.note}</div>}
      <SourceList sources={u.sources} className="mt-1.5" />
    </li>
  )
}
