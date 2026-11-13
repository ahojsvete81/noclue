import { useEffect, useState } from 'react'
import type { ImproveRound } from '../../api/score'
import type { SectionDetail } from '../../api/types'
import type { AnnotationsView } from '../../api/workspace'
import { cx, errorText, relTime } from '../../lib'
import { usePatchDecision } from '../AnswerReview'
import { Button, Card, Icon, Spinner } from '../ui'
import { MarkdownBlock, MarkdownDiff } from './MarkdownDiff'

// WS-07: the result of "Improve with AI" — live while it runs, then what it did with every finding of the AI judge
// (fixed / question / decision / skipped), the ONE proposed change to accept, and the stop rule as a calm card.

const outcomeStyle: Record<string, { label: string; cls: string; icon: string }> = {
  fixed: { label: 'fixed', cls: 'bg-violet-soft text-violet', icon: '✓' },
  question: { label: 'question for you', cls: 'bg-amber-soft text-amber', icon: '?' },
  decision: { label: 'decision', cls: 'bg-amber-soft text-amber', icon: '◆' },
  skipped: { label: 'skipped', cls: 'bg-sunken text-muted', icon: '–' },
}

export interface StopNotice {
  message: string
  openPoints: string[]
  at: number
}

export function ImproveCard({
  round,
  notice,
  error,
  d,
  ann,
  onChanged,
  onDismiss,
  onQuestions,
}: {
  round: ImproveRound | null
  /** the stop rule answered right away (200, no round started) */
  notice: StopNotice | null
  /** 409 etc. from POST /improve */
  error: unknown
  d: SectionDetail
  ann: AnnotationsView | null
  onChanged: () => Promise<void>
  onDismiss: () => void
  onQuestions: () => void
}) {
  if (error) return <ErrorNote error={error} onDismiss={onDismiss} />
  if (notice && (!round || round.status !== 'running')) return <StopCard message={notice.message} openPoints={notice.openPoints} onDismiss={onDismiss} />
  if (!round) return null
  if (round.status === 'running') return <Running round={round} />
  if (round.status === 'stopped') return <StopCard message={round.message ?? 'AI cannot improve this much further.'} openPoints={round.openPoints} onDismiss={onDismiss} />
  if (round.status === 'failed')
    return (
      <Card className="flex items-start gap-2.5 border-amber/40 bg-amber-soft/30 px-4 py-3 text-[13px]">
        <Icon name="info" className="mt-0.5 size-4 text-amber" />
        <div className="min-w-0 flex-1">
          <div className="font-semibold">Improve with AI did not finish</div>
          <div className="text-muted">{round.message ?? 'The round failed; nothing was changed.'}</div>
        </div>
        <DismissButton onClick={onDismiss} />
      </Card>
    )
  return <Done round={round} d={d} ann={ann} onChanged={onChanged} onDismiss={onDismiss} onQuestions={onQuestions} />
}

function DismissButton({ onClick }: { onClick: () => void }) {
  return (
    <button className="cursor-pointer rounded p-1 text-muted hover:bg-sunken hover:text-fg" aria-label="Hide" onClick={onClick}>
      <Icon name="x" className="size-4" />
    </button>
  )
}

function ErrorNote({ error, onDismiss }: { error: unknown; onDismiss: () => void }) {
  return (
    <Card className="flex items-start gap-2.5 border-amber/40 bg-amber-soft/30 px-4 py-3 text-[13px]">
      <Icon name="info" className="mt-0.5 size-4 text-amber" />
      <div className="min-w-0 flex-1 text-fg/90">{errorText(error)}</div>
      <DismissButton onClick={onDismiss} />
    </Card>
  )
}

function useElapsed(since: string) {
  const [now, setNow] = useState(Date.now())
  useEffect(() => {
    const t = setInterval(() => setNow(Date.now()), 1000)
    return () => clearInterval(t)
  }, [])
  const s = Math.max(0, Math.round((now - new Date(since).getTime()) / 1000))
  return `${Math.floor(s / 60)}:${String(s % 60).padStart(2, '0')}`
}

function Running({ round }: { round: ImproveRound }) {
  const elapsed = useElapsed(round.createdAt)
  const steps = ['Score against the client criteria', 'Fix what sources allow', 'Ask you only what you know', 'Check figures, placeholders, length']
  const secs = (Date.now() - new Date(round.createdAt).getTime()) / 1000
  const at = secs < 10 ? 0 : secs < 25 ? 1 : secs < 45 ? 2 : 3
  return (
    <Card className="border-violet/40 bg-violet-soft/25 px-4 py-3">
      <div className="flex flex-wrap items-center gap-3">
        <span className="relative grid size-8 place-items-center rounded-full bg-violet text-white dark:text-[#120d2b]">
          <Icon name="sparkle" className="size-4" />
          <span className="live-dot absolute -right-0.5 -top-0.5 size-2.5 rounded-full bg-violet ring-2 ring-surface" />
        </span>
        <div className="min-w-0 flex-1">
          <div className="text-[14px] font-semibold text-violet">AI is improving the section</div>
          <div className="text-[12.5px] text-muted">Nothing changes until you accept · asked by {round.author}</div>
        </div>
        <span className="font-mono text-[13px] text-violet">{elapsed}</span>
      </div>
      <ol className="mt-3 flex flex-wrap gap-x-4 gap-y-1.5 text-[12.5px]">
        {steps.map((s, i) => (
          <li key={s} className={cx('inline-flex items-center gap-1.5', i < at ? 'text-fg' : i === at ? 'font-semibold text-violet' : 'text-faint')}>
            {i < at ? <Icon name="check" className="size-3.5 text-teal" strokeWidth={2.6} /> : i === at ? <Spinner className="size-3.5" /> : <span className="size-3.5 rounded-full border border-line" />}
            {s}
          </li>
        ))}
      </ol>
    </Card>
  )
}

function StopCard({ message, openPoints, onDismiss }: { message: string; openPoints: string[]; onDismiss: () => void }) {
  // the server's message carries the open points after the dash; show the head line calmly, the points as a list
  const head = message.split(' — ')[0] ?? message
  return (
    <Card className="border-line bg-sunken/50 px-4 py-3">
      <div className="flex items-start gap-3">
        <span className="grid size-8 shrink-0 place-items-center rounded-full bg-teal-soft text-teal-strong">
          <Icon name="check" className="size-4" strokeWidth={2.4} />
        </span>
        <div className="min-w-0 flex-1">
          <div className="text-[14px] font-semibold">{head}</div>
          <div className="text-[12.5px] text-muted">That is the AI’s limit, not an error: what is left needs you.</div>
          {openPoints.length > 0 && (
            <ul className="mt-2 space-y-1 text-[13px]">
              {openPoints.map((p, i) => (
                <li key={i} className="flex gap-2">
                  <span className="mt-[3px] size-3.5 shrink-0 rounded border border-amber/70 bg-amber-soft" />
                  <span className="min-w-0">{p}</span>
                </li>
              ))}
            </ul>
          )}
        </div>
        <DismissButton onClick={onDismiss} />
      </div>
    </Card>
  )
}

function Done({ round, d, ann, onChanged, onDismiss, onQuestions }: { round: ImproveRound; d: SectionDetail; ann: AnnotationsView | null; onChanged: () => Promise<void>; onDismiss: () => void; onQuestions: () => void }) {
  const [filter, setFilter] = useState<string | null>(null)
  const { busy, err, decide } = usePatchDecision(onChanged)
  const patch = round.patchId != null ? d.patches.find((p) => p.id === round.patchId) : undefined
  const waiting = patch?.status === 'proposed'
  const counts = (['fixed', 'question', 'decision', 'skipped'] as const).map((k) => ({ k, n: round.outcomes.filter((o) => o.outcome === k).length })).filter((x) => x.n > 0)
  const changedParas = waiting && ann ? ann.paragraphs.filter((p) => p.proposal?.patchId === patch!.id) : []
  const addedParas = waiting && ann ? ann.ghosts.filter((g) => g.patchId === patch!.id) : []
  const [all, setAll] = useState(false)
  const shown = all ? changedParas : changedParas.slice(0, 2)
  const list = filter ? round.outcomes.filter((o) => o.outcome === filter) : []
  const openQs = round.questionIds.filter((id) => d.section.questions.some((q) => q.id === id && q.status === 'open')).length

  return (
    <Card className={cx('overflow-hidden', waiting ? 'border-violet/45 shadow-pop' : '')}>
      <div className={cx('flex flex-wrap items-center gap-x-3 gap-y-2 px-4 py-3', waiting ? 'bg-violet-soft/40' : 'bg-sunken/40')}>
        <span className="grid size-8 place-items-center rounded-full bg-violet text-white dark:text-[#120d2b]">
          <Icon name="sparkle" className="size-4" />
        </span>
        <div className="min-w-0 flex-1">
          <div className="text-[14px] font-semibold">
            Improve with AI <span className="font-normal text-muted">· {relTime(round.finishedAt ?? round.createdAt)}</span>
          </div>
          <div className="text-[12.5px] text-muted">
            AI score before <span className="font-mono font-semibold text-violet">{round.scoreBefore ?? '–'}</span>
            {round.scoreAfter != null && (
              <>
                {' '}
                → after <span className="font-mono font-semibold text-violet">{round.scoreAfter}</span>
              </>
            )}
            {waiting && ' · after you accept, the AI scores again'}
          </div>
        </div>
        <div className="flex flex-wrap gap-1.5">
          {counts.map(({ k, n }) => (
            <button
              key={k}
              onClick={() => setFilter((f) => (f === k ? null : k))}
              className={cx('inline-flex cursor-pointer items-center gap-1 rounded-full px-2.5 py-1 text-[12.5px] font-semibold transition hover:opacity-85', outcomeStyle[k]!.cls, filter === k && 'ring-2 ring-line-strong')}
            >
              <span aria-hidden>{outcomeStyle[k]!.icon}</span>
              {n} {outcomeStyle[k]!.label}
            </button>
          ))}
        </div>
        <DismissButton onClick={onDismiss} />
      </div>
      {filter && (
        <ul className="fade-in space-y-1.5 border-t border-line px-4 py-2.5 text-[12.5px]">
          {list.map((o, i) => (
            <li key={i} className="flex gap-2">
              <span className={cx('mt-px shrink-0 rounded px-1.5 text-[11px] font-semibold', outcomeStyle[o.outcome]?.cls)}>{o.kind}</span>
              <span className="min-w-0">
                <span className="text-fg/90">{o.text}</span>
                {o.what && <span className="text-muted"> → {o.what}</span>}
              </span>
            </li>
          ))}
        </ul>
      )}
      <div className="space-y-3 border-t border-line px-4 py-3">
        {waiting ? (
          <>
            <div className="text-[13px]">
              <span className="font-semibold text-violet">Change #{patch!.id}</span> <span className="text-fg/85">{patch!.summary.split(' — ')[0]}</span>
            </div>
            {shown.map((p) => (
              <div key={p.index} className="rounded-lg border-l-4 border-violet bg-surface px-3 py-2 shadow-card">
                {p.heading && <div className="mb-1 text-[11.5px] font-semibold text-muted">{p.heading}</div>}
                {p.proposal!.change === 'removed' || p.proposal!.after == null ? <MarkdownBlock text={p.text} tone="removed" /> : <MarkdownDiff before={p.text} after={p.proposal!.after} onlyChanged className="whitespace-pre-wrap break-words text-[13px] leading-[1.6]" />}
              </div>
            ))}
            {changedParas.length > shown.length && (
              <button className="cursor-pointer text-[12.5px] font-medium text-violet hover:underline" onClick={() => setAll(true)}>
                + {changedParas.length - shown.length} more changed paragraph{changedParas.length - shown.length === 1 ? '' : 's'} (violet in the text)
              </button>
            )}
            {addedParas.length > 0 && <div className="text-[12.5px] text-violet">+ {addedParas.length} new paragraph{addedParas.length === 1 ? '' : 's'} (dashed violet in the text)</div>}
            {!ann && <div className="text-[12.5px] text-muted">The changed paragraphs are marked violet in the text.</div>}
            <div className="flex flex-wrap items-center gap-2">
              <Button variant="teal" icon="check" loading={busy?.kind === 'accept'} disabled={!!busy} onClick={() => decide(patch!, 'accept')}>
                Accept change #{patch!.id}
              </Button>
              <Button variant="ghost" loading={busy?.kind === 'reject'} disabled={!!busy} onClick={() => decide(patch!, 'reject')}>
                Reject
              </Button>
              {err && <span className="text-[12.5px] text-red">{errorText(err.e)}</span>}
            </div>
          </>
        ) : patch ? (
          <div className="text-[13px] text-muted">
            Change #{patch.id} was {patch.status}
            {patch.decidedBy ? ` by ${patch.decidedBy}` : ''}.
          </div>
        ) : (
          <div className="text-[13px] text-muted">{round.message ?? 'No text change this round.'}</div>
        )}
        {(openQs > 0 || round.decisions.length > 0) && (
          <div className="flex flex-wrap items-center gap-x-3 gap-y-1 text-[12.5px]">
            {openQs > 0 && (
              <button className="cursor-pointer font-semibold text-amber hover:underline" onClick={onQuestions}>
                ? {openQs} question{openQs === 1 ? '' : 's'} for you — answer them on the right
              </button>
            )}
            {round.decisions.length > 0 && <span className="text-amber">◆ {round.decisions.length} decision{round.decisions.length === 1 ? '' : 's'} for the bid manager (dashed in the text)</span>}
          </div>
        )}
      </div>
    </Card>
  )
}
