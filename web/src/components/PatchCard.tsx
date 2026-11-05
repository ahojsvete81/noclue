import type { Section, SectionPatch } from '../api/types'
import { cx, errorText, relTime } from '../lib'
import { SourceList } from './Sources'
import { Button, Chip, Icon, ItemStateChip } from './ui'
import { WordDiff } from './WordDiff'

export function PatchCard({
  patch,
  section,
  onAccept,
  onReject,
  busy,
  error,
}: {
  patch: SectionPatch
  section: Section
  onAccept: () => void
  onReject: () => void
  busy?: 'accept' | 'reject' | null
  error?: unknown
}) {
  const proposed = patch.status === 'proposed'
  const stale = proposed && patch.baseVersion !== section.version
  const itemsByKey = new Map(section.items.map((i) => [i.key, i]))
  const contentChanged = patch.newContent != null && patch.newContent !== section.content

  return (
    <div
      className={cx(
        'fade-in overflow-hidden rounded-xl border bg-surface',
        proposed ? 'border-violet/40 shadow-pop' : 'border-line opacity-80',
      )}
    >
      <div className={cx('flex items-start gap-2.5 px-3.5 py-2.5', proposed ? 'bg-violet-soft/60' : 'bg-sunken/60')}>
        <div className={cx('mt-0.5 grid size-6 shrink-0 place-items-center rounded-md', proposed ? 'bg-violet text-white dark:text-[#120d2b]' : 'bg-surface text-muted ring-1 ring-line')}>
          <Icon name="edit" className="size-3.5" />
        </div>
        <div className="min-w-0 flex-1">
          <div className="flex flex-wrap items-center gap-2">
            <span className="text-[11px] font-semibold uppercase tracking-[0.06em] text-violet">Proposed patch</span>
            <span className="font-mono text-[11px] text-faint">#{patch.id} · base v{patch.baseVersion}</span>
            {patch.status === 'accepted' && <Chip tone="teal">Accepted{patch.decidedBy ? ` by ${patch.decidedBy}` : ''}</Chip>}
            {patch.status === 'rejected' && <Chip tone="neutral">Rejected{patch.decidedBy ? ` by ${patch.decidedBy}` : ''}</Chip>}
          </div>
          <div className="mt-0.5 text-[13.5px] font-medium leading-snug">{patch.summary || 'Untitled change'}</div>
        </div>
      </div>

      {proposed && (
        <div className="space-y-3 px-3.5 py-3">
          {patch.newContent != null &&
            (contentChanged ? (
              <WordDiff oldText={section.content} newText={patch.newContent} />
            ) : (
              <div className="text-xs text-muted">Content unchanged.</div>
            ))}

          {patch.itemUpdates.length > 0 && (
            <div>
              <div className="mb-1.5 text-[11px] font-medium uppercase tracking-[0.06em] text-faint">Checklist changes</div>
              <ul className="space-y-2">
                {patch.itemUpdates.map((u) => {
                  const cur = itemsByKey.get(u.key)
                  return (
                    <li key={u.key} className="rounded-lg border border-line px-2.5 py-2">
                      <div className="flex flex-wrap items-center gap-1.5">
                        {cur && <ItemStateChip state={cur.state} />}
                        <Icon name="arrow" className="size-3.5 text-faint" />
                        <ItemStateChip state={u.state} />
                        <span className="ml-1 min-w-0 flex-1 text-[13px] font-medium">{cur?.text ?? u.key}</span>
                      </div>
                      {u.note && <div className="mt-1 text-[12.5px] text-muted">{u.note}</div>}
                      <SourceList sources={u.sources} className="mt-1.5" />
                    </li>
                  )
                })}
              </ul>
            </div>
          )}

          {stale && (
            <div className="flex items-start gap-2 rounded-lg bg-amber-soft px-2.5 py-2 text-[12.5px] text-amber">
              <Icon name="info" className="mt-0.5 size-3.5" />
              The section changed since this patch was proposed (v{patch.baseVersion} → v{section.version}). Accepting will likely be refused; ask the assistant again.
            </div>
          )}
          {error ? (
            <div className="rounded-lg bg-red-soft px-2.5 py-2 text-[12.5px] text-red">
              {(error as { status?: number }).status === 409 ? 'Conflict: the section has changed since this patch was proposed.' : errorText(error)}
            </div>
          ) : null}

          <div className="flex items-center gap-2 pt-0.5">
            <Button variant="teal" size="sm" icon="check" onClick={onAccept} loading={busy === 'accept'} disabled={!!busy}>
              Accept
            </Button>
            <Button variant="secondary" size="sm" icon="x" onClick={onReject} loading={busy === 'reject'} disabled={!!busy}>
              Reject
            </Button>
            <span className="ml-auto text-[11px] text-faint">{relTime(patch.createdAt)}</span>
          </div>
        </div>
      )}
    </div>
  )
}
