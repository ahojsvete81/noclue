import { Link } from 'react-router-dom'
import type { SectionDetail } from '../../api/types'
import type { ChangeEvent, ChangesView as Changes, ParagraphChange } from '../../api/workspace'
import { cx, formatDate, initials } from '../../lib'
import { usePatchDecision } from '../AnswerReview'
import { PatchCard } from '../PatchCard'
import { Button, Card, Empty, Icon, Skeleton } from '../ui'
import { actorBorder, actorChip, actorTint, Cap, ReasonChip } from './common'
import { isTable, MarkdownBlock, MarkdownDiff } from './MarkdownDiff'
import { plain } from './paragraphs'

export type SinceMode = 'visit' | 'day' | 'all'

function when(iso: string) {
  const d = new Date(iso)
  if (isNaN(d.getTime())) return iso
  const today = new Date()
  const y = new Date(today)
  y.setDate(today.getDate() - 1)
  const hm = d.toLocaleTimeString('en-GB', { hour: '2-digit', minute: '2-digit' })
  if (d.toDateString() === today.toDateString()) return `today ${hm}`
  if (d.toDateString() === y.toDateString()) return `yesterday ${hm}`
  return `${formatDate(iso)} ${hm}`
}

/** "What changed since your last visit": who did what, score by round, timeline with reasons, paragraph diffs. */
export function ChangesView({
  d,
  changes,
  loading,
  mode,
  onMode,
  backHref,
  onChanged,
}: {
  d: SectionDetail
  changes: Changes | null | undefined
  loading: boolean
  mode: SinceMode
  onMode: (m: SinceMode) => void
  backHref: string
  onChanged: () => Promise<void>
}) {
  const { busy, err, decide } = usePatchDecision(onChanged)
  const proposed = d.patches.filter((p) => p.status === 'proposed').sort((a, b) => b.id - a.id)

  return (
    <div className="space-y-5">
      <div className="flex flex-wrap items-center gap-x-4 gap-y-2">
        <Link to={backHref} className="inline-flex h-9 items-center gap-1.5 rounded-lg border border-line bg-surface px-3 text-[13.5px] font-medium shadow-card hover:bg-sunken">
          <Icon name="back" className="size-4" /> Back to the section
        </Link>
        <h1 className="text-[22px] font-semibold tracking-[-0.02em]">What changed {mode === 'visit' ? 'since your last visit' : mode === 'day' ? 'in the last 24 hours' : 'since the start'}</h1>
        <span className="text-[13.5px] text-muted">
          {d.section.number} {d.section.title}
          {changes && <> · {changes.since && mode !== 'all' ? when(changes.since) : 'start'} → now</>}
        </span>
        <span className="ml-auto inline-flex items-center gap-0.5 rounded-lg bg-sunken p-0.5 text-[12.5px]">
          {(
            [
              ['visit', 'Last visit'],
              ['day', '24 h'],
              ['all', 'Everything'],
            ] as const
          ).map(([k, label]) => (
            <button key={k} onClick={() => onMode(k)} className={cx('cursor-pointer rounded-md px-2.5 py-1 font-medium transition', mode === k ? 'bg-surface text-fg shadow-card' : 'text-muted hover:text-fg')}>
              {label}
            </button>
          ))}
        </span>
      </div>

      {loading && !changes ? (
        <div className="grid gap-5 md:grid-cols-3">
          <Skeleton className="h-32" />
          <Skeleton className="h-32" />
          <Skeleton className="h-32" />
        </div>
      ) : !changes ? (
        <Card>
          <Empty icon="info" title="The history is not available on this server yet">
            Who changed what and why comes with the section history (W1). The section text and the proposals still work.
          </Empty>
        </Card>
      ) : (
        <>
          <div className="grid gap-4 md:grid-cols-3">
            <SideCard tone="ai" label="AI did" count={changes.ai.changes} unit="change" summary={changes.ai.summary} />
            <SideCard tone="person" label="People did" count={changes.people.changes} unit="change" summary={changes.people.summary} />
            <Card className="border-t-4 border-t-ink px-5 py-4">
              <Cap>Score by round</Cap>
              {changes.scoreTrend.length === 0 ? (
                <div className="mt-3 text-[13px] text-muted">No AI score yet — it comes with the judge round.</div>
              ) : (
                <RoundBars points={changes.scoreTrend} />
              )}
            </Card>
          </div>

          <div className="grid items-start gap-5 lg:grid-cols-[minmax(0,5fr)_minmax(0,7fr)]">
            <Card className="px-5 py-4">
              <Cap>Timeline — every change has a reason</Cap>
              {changes.timeline.length === 0 ? (
                <div className="mt-3 text-[13px] text-muted">Nothing happened in this period.</div>
              ) : (
                <ol className="mt-3.5">
                  {changes.timeline.map((e, i) => (
                    <TimelineRow key={i} e={e} last={i === changes.timeline.length - 1} />
                  ))}
                </ol>
              )}
            </Card>

            <div className="space-y-5">
              {proposed.length > 0 && (
                <Card className="border-violet/40">
                  <div className="border-b border-line px-5 py-3">
                    <Cap className="text-violet">Waiting for your decision · {proposed.length}</Cap>
                    <div className="text-[12.5px] text-muted">Proposed, not applied yet — accept to change the text</div>
                  </div>
                  <div className="space-y-3 p-4">
                    {proposed.map((p) => (
                      <PatchCard
                        key={p.id}
                        patch={p}
                        section={d.section}
                        busy={busy?.id === p.id ? busy.kind : null}
                        error={err?.id === p.id ? err.e : null}
                        onAccept={() => decide(p, 'accept')}
                        onReject={() => decide(p, 'reject')}
                      />
                    ))}
                  </div>
                </Card>
              )}
              <Card className="px-5 py-4">
                <Cap>Changed paragraphs · {changes.paragraphs.length}</Cap>
                {changes.paragraphs.length === 0 ? (
                  <div className="mt-3 text-[13px] text-muted">The text did not change in this period.</div>
                ) : (
                  <div className="mt-3 space-y-3">
                    {changes.paragraphs.map((p, i) => (
                      <ParagraphDiff key={`${p.index}-${i}`} c={p} />
                    ))}
                  </div>
                )}
                <div className="mt-3 text-[12px] text-faint">Applied changes are already in the text. Rejecting one with a reason comes with paragraph collaboration (F3).</div>
              </Card>
            </div>
          </div>
        </>
      )}
      {changes && (
        <div className="flex justify-center">
          <Link to={backHref}>
            <Button icon="back">Back to the section</Button>
          </Link>
        </div>
      )}
    </div>
  )
}

function SideCard({ tone, label, count, unit, summary }: { tone: 'ai' | 'person'; label: string; count: number; unit: string; summary: string[] }) {
  return (
    <Card className={cx('border-t-4 px-5 py-4', tone === 'ai' ? 'border-t-violet' : 'border-t-teal')}>
      <Cap className={tone === 'ai' ? 'text-violet' : 'text-teal-strong'}>{label}</Cap>
      <div className={cx('mt-1 text-[28px] font-semibold tracking-[-0.02em]', tone === 'ai' ? 'text-violet' : 'text-teal-strong')}>
        {count} {unit}
        {count === 1 ? '' : 's'}
      </div>
      {summary.length > 0 ? <div className="mt-1 text-[13px] leading-relaxed text-muted">{summary.join(' · ')}</div> : <div className="mt-1 text-[13px] text-faint">nothing</div>}
    </Card>
  )
}

function RoundBars({ points }: { points: { at: string; score: number }[] }) {
  const list = points.slice(-6)
  const max = Math.max(...list.map((p) => p.score), 1)
  return (
    <div className="mt-2 flex h-[100px] items-end gap-3" role="img" aria-label={`AI score per round: ${list.map((p) => Math.round(p.score)).join(', ')}`}>
      {list.map((p, i) => {
        const last = i === list.length - 1
        return (
          <div key={i} className="flex flex-col items-center gap-1" title={when(p.at)}>
            <span className={cx('font-mono text-[12px]', last ? 'font-semibold text-violet' : 'text-muted')}>{Math.round(p.score)}</span>
            <span className="w-8 rounded bg-violet" style={{ height: Math.max(6, (p.score / max) * 60), opacity: last ? 1 : 0.25 + (0.55 * i) / list.length }} />
            <span className={cx('text-[11px]', last ? 'font-semibold' : 'text-muted')}>{last ? 'now' : i === 0 && points.length <= 6 ? 'draft' : `round ${i}`}</span>
          </div>
        )
      })}
    </div>
  )
}

function TimelineRow({ e, last }: { e: ChangeEvent; last: boolean }) {
  const ai = e.actorKind === 'ai'
  const whyCls = e.kind === 'patch-rejected' ? 'bg-red-soft text-red' : e.kind === 'check' ? 'bg-amber-soft text-amber' : actorChip(e.actorKind)
  return (
    <li className="flex gap-3.5">
      <div className="flex flex-col items-center">
        <span className={cx('grid size-7 shrink-0 place-items-center rounded-full text-[10.5px] font-bold text-white', ai ? 'bg-violet dark:text-[#120d2b]' : 'bg-teal dark:text-[#06201c]')}>
          {ai ? 'AI' : initials(e.actor) || '?'}
        </span>
        {!last && <span className="min-h-4 w-0.5 flex-1 bg-line" />}
      </div>
      <div className="min-w-0 pb-4">
        <div className="text-[12px] text-muted" title={e.at}>
          {when(e.at)} · {ai ? 'AI' : e.actor}
        </div>
        <div className="text-[14px] font-semibold leading-snug">{e.what}</div>
        {e.why && <div className={cx('mt-1 inline-block rounded-md px-2 py-0.5 text-[12.5px]', whyCls)}>because: {e.why}</div>}
      </div>
    </li>
  )
}

function ParagraphDiff({ c }: { c: ParagraphChange }) {
  return (
    <div className={cx('space-y-2 rounded-lg border-l-4 px-4 py-3', actorBorder(c.actorKind), actorTint(c.actorKind))}>
      <div className="flex flex-wrap items-center gap-2">
        {c.heading && <span className="text-[13px] font-semibold">{c.heading}</span>}
        <ReasonChip actorKind={c.actorKind} actor={c.actor} why={c.why ?? (c.kind === 'added' ? 'new paragraph' : c.kind === 'removed' ? 'removed' : null)} />
        <span className={cx('text-[11px] font-semibold uppercase tracking-[0.05em]', c.kind === 'removed' ? 'text-red' : 'text-muted')}>{c.kind === 'added' ? 'new' : c.kind}</span>
        {c.revisionId != null && <span className="ml-auto font-mono text-[11px] text-faint">revision #{c.revisionId}</span>}
      </div>
      {c.kind === 'changed' && c.before != null && c.after != null ? (
        <MarkdownDiff before={c.before} after={c.after} className="whitespace-pre-wrap break-words text-[14px] leading-[1.6]" />
      ) : c.kind === 'added' ? (
        isTable(c.after) ? <MarkdownBlock text={c.after ?? ''} tone="added" /> : <div className="whitespace-pre-wrap break-words rounded-md bg-teal-soft px-2 py-1.5 text-[14px] leading-[1.6] text-teal-strong">{plain(c.after ?? '')}</div>
      ) : (
        isTable(c.before) ? <MarkdownBlock text={c.before ?? ''} tone="removed" /> : <div className="whitespace-pre-wrap break-words rounded-md bg-red-soft px-2 py-1.5 text-[14px] leading-[1.6] text-red line-through decoration-red/50">{plain(c.before ?? '')}</div>
      )}
    </div>
  )
}
