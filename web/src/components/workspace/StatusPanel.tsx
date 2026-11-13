import { useState } from 'react'
import type { ScoreStatus } from '../../api/score'
import type { AnnotationSummary, Expectation, Gate } from '../../api/workspace'
import { cx, relTime } from '../../lib'
import { Button, Icon, Spinner } from '../ui'
import { MiniStepper } from './Header'
import { TrendBars } from './SinceStrip'
import type { StepState } from './common'

// WS-06: the section status panel — one glance at what is in the section (points by origin), its quality (AI score
// next to the expert's), what blocks approval, the ONE next step for the acting person, what the AI is doing now and
// the last change. The process stepper is small and secondary here.

export interface NextStep {
  text: string
  /** "1 min" */
  effort: string | null
  cta: string
  tone: 'violet' | 'red' | 'teal' | 'amber'
  why?: string
  run: () => void
}

const stateDot: Record<string, string> = { done: 'bg-teal', partial: 'bg-amber', missing: 'bg-red', decision: 'border border-dashed border-amber bg-amber-soft' }

export function StatusPanel({
  summary,
  expectations,
  score,
  aiDelta,
  trend,
  expert,
  step,
  next,
  onRescore,
  rescoring,
  rescoreError,
  onScoreYourself,
  onGate,
  onExpectation,
}: {
  summary: AnnotationSummary | null
  expectations: Expectation[]
  score: ScoreStatus | null
  aiDelta: number | null
  trend: number[]
  expert: { value: number | null; scored: number; total: number } | null
  step: StepState
  next: NextStep | null
  onRescore: () => void
  rescoring: boolean
  rescoreError: string | null
  onScoreYourself: () => void
  onGate: (g: Gate) => void
  onExpectation: (e: Expectation) => void
}) {
  const [list, setList] = useState(false)
  const total = Math.max(1, expectations.reduce((a, e) => a + e.points, 0))
  const done = expectations.filter((e) => e.state === 'done').reduce((a, e) => a + e.points, 0)
  const partial = expectations.filter((e) => e.state === 'partial').reduce((a, e) => a + e.points, 0)
  const byOrigin = summary?.byOrigin ?? []
  const gates = summary?.gates ?? []
  const blocking = gates.filter((g) => g.blocking && !g.ok)
  const attention = gates.filter((g) => !g.ok && !g.blocking)
  const ai = score?.latest?.overall ?? null
  const activity = summary?.activity
  const busy = !!activity && activity.state !== 'idle'
  const last = summary?.lastChange

  return (
    <div className="border-t border-line">
      <div className="grid gap-px bg-line sm:grid-cols-2 xl:grid-cols-[1.35fr_1fr_1fr_1.25fr]">
        {/* 1. what is in it */}
        <Tile label="Content" hint="points of what the client expects">
          <div className="flex items-baseline gap-2">
            <span className="font-mono text-[26px] font-semibold leading-none tabular-nums text-teal-strong">{Math.round((done / total) * 100)}</span>
            <span className="text-[13px] text-muted">/ 100 done</span>
            {partial > 0 && <span className="text-[12.5px] text-amber">+{Math.round((partial / total) * 100)} partly</span>}
          </div>
          {byOrigin.length > 0 && (
            <div className="mt-2.5 flex h-3 w-full gap-[3px]" role="img" aria-label="Points by origin">
              {byOrigin.map((o) => (
                <div key={o.origin} className="flex h-full overflow-hidden rounded-[3px] bg-red-soft" style={{ flexGrow: o.points, flexBasis: 0 }} title={`${o.label}: ${o.done} done, ${o.partial} partly, ${o.points - o.done - o.partial} open of ${o.points} points`}>
                  <span className="h-full bg-teal" style={{ width: `${(o.done / Math.max(1, o.points)) * 100}%` }} />
                  <span className="h-full bg-amber/80" style={{ width: `${(o.partial / Math.max(1, o.points)) * 100}%` }} />
                </div>
              ))}
            </div>
          )}
          <div className="mt-1.5 flex flex-wrap gap-x-3 gap-y-0.5 text-[11.5px] text-muted">
            {byOrigin.map((o) => (
              <span key={o.origin}>
                {o.label} <span className="font-mono text-fg">{o.done}</span>/{o.points}
              </span>
            ))}
          </div>
          {expectations.length > 0 && (
            <button className="mt-1.5 inline-flex cursor-pointer items-center gap-1 text-[12px] font-medium text-muted hover:text-fg" onClick={() => setList((x) => !x)}>
              <Icon name="chevron" className={cx('size-3 transition', list && 'rotate-90')} />
              {list ? 'Hide' : 'Show'} the {expectations.length} expectations
            </button>
          )}
        </Tile>

        {/* 2. quality */}
        <Tile label="Quality" hint="AI advises · you decide">
          <div className="flex flex-wrap items-center gap-2">
            <div className={cx('flex min-w-[76px] flex-col rounded-lg px-2.5 py-1', 'bg-violet-soft text-violet')} title="Advisory score of the AI judge against the client's criteria">
              <span className="text-[10px] font-semibold uppercase tracking-[0.06em]">AI</span>
              <span className="font-mono text-[22px] font-semibold leading-tight tabular-nums">
                {score?.running ? <Spinner className="my-1 size-4" /> : (ai ?? '–')}
                {!score?.running && aiDelta != null && aiDelta !== 0 && (
                  <span className={cx('ml-1 text-[12px]', aiDelta > 0 ? 'text-teal-strong' : 'text-red')}>
                    {aiDelta > 0 ? '▲' : '▼'}
                    {Math.abs(aiDelta)}
                  </span>
                )}
              </span>
            </div>
            <button
              type="button"
              onClick={onScoreYourself}
              className="flex min-w-[76px] cursor-pointer flex-col rounded-lg bg-teal-soft px-2.5 py-1 text-left text-teal-strong hover:opacity-85"
              title="Your own score by criterion — the final verdict is yours"
            >
              <span className="text-[10px] font-semibold uppercase tracking-[0.06em]">You</span>
              <span className="font-mono text-[22px] font-semibold leading-tight tabular-nums">
                {expert?.value ?? (expert && expert.total > 0 ? <span className="text-[15px]">{expert.scored}/{expert.total}</span> : '–')}
              </span>
            </button>
            {trend.length > 1 && <TrendBars values={trend.slice(-6)} height={24} width={6} />}
          </div>
          <div className="mt-2 flex flex-wrap items-center gap-x-2 gap-y-1 text-[12px]">
            {score?.running ? (
              <span className="text-violet">{activity?.state === 'improving' ? 'AI is improving…' : 'AI is scoring…'}</span>
            ) : score?.latest ? (
              score.stale ? (
                <span className="inline-flex items-center gap-1 rounded-full bg-amber-soft px-2 py-0.5 font-semibold text-amber" title={`Scored v${score.latest.version}; the text is v${score.sectionVersion} now`}>
                  outdated · v{score.latest.version}
                </span>
              ) : (
                <span className="text-muted">scored {relTime(score.latest.createdAt)}</span>
              )
            ) : score ? (
              <span className="text-muted">not scored yet</span>
            ) : null}
            {score && !score.running && (
              <Button size="sm" variant="ghost" icon="refresh" loading={rescoring} onClick={onRescore} className="h-6 px-1.5 text-[12px]">
                Re-score
              </Button>
            )}
            {expert && expert.value == null && expert.total > 0 && <span className="text-muted">your score: {expert.total - expert.scored} criteri{expert.total - expert.scored === 1 ? 'on' : 'a'} to give</span>}
          </div>
          {rescoreError && <div className="mt-1 text-[12px] text-amber">{rescoreError}</div>}
        </Tile>

        {/* 3. what blocks approval */}
        <Tile label="Approval" hint={blocking.length ? 'blocked by' : 'gates'}>
          {blocking.length > 0 ? (
            <>
              <div className="flex items-baseline gap-2">
                <span className="font-mono text-[26px] font-semibold leading-none text-red">{blocking.length}</span>
                <span className="text-[13px] text-red">block approval</span>
              </div>
              <div className="mt-2 flex flex-wrap gap-1.5">
                {blocking.map((g) => (
                  <button key={g.key} onClick={() => onGate(g)} className="inline-flex cursor-pointer items-center gap-1 rounded-full bg-red-soft px-2 py-0.5 text-[12px] font-semibold text-red hover:opacity-85">
                    ✕ {g.label} <span className="font-mono font-medium opacity-85">{g.value}</span>
                  </button>
                ))}
              </div>
            </>
          ) : (
            <div className="flex items-center gap-2 text-[14px] font-semibold text-teal-strong">
              <span className="grid size-6 place-items-center rounded-full bg-teal-soft">
                <Icon name="check" className="size-3.5" strokeWidth={2.6} />
              </span>
              Nothing blocks approval
            </div>
          )}
          {attention.length > 0 && (
            <div className="mt-2 flex flex-wrap gap-x-2.5 gap-y-0.5 text-[12px] text-amber">
              {attention.map((g) => (
                <button key={g.key} onClick={() => onGate(g)} className="cursor-pointer hover:underline" title="Does not block approval">
                  ● {g.value} {g.key === 'tbd' ? 'placeholders' : g.key === 'decisions' ? 'decisions open' : g.label.toLowerCase()}
                </button>
              ))}
            </div>
          )}
        </Tile>

        {/* 4. the one next step */}
        <div className="order-first bg-surface p-3.5 sm:order-none sm:col-span-2 xl:col-span-1">
          <div className={cx('h-full rounded-xl border-2 p-3', next?.tone === 'red' ? 'border-red/60 bg-red-soft/25' : next?.tone === 'teal' ? 'border-teal/60 bg-teal-soft/30' : 'border-violet/60 bg-violet-soft/30')}>
            <div className="text-[10.5px] font-semibold uppercase tracking-[0.06em] text-muted">Your next step</div>
            {next ? (
              <>
                <div className="mt-1 text-[14.5px] font-semibold leading-snug">
                  {next.text}
                  {next.effort && <span className="font-normal text-muted"> · {next.effort}</span>}
                </div>
                {next.why && <div className="mt-0.5 line-clamp-2 text-[12px] text-muted">{next.why}</div>}
                <Button size="sm" variant={next.tone === 'red' ? 'primary' : next.tone === 'teal' ? 'teal' : 'violet'} className="mt-2" onClick={next.run}>
                  {next.cta} <Icon name="arrow" className="size-3.5" />
                </Button>
              </>
            ) : (
              <div className="mt-1 text-[13px] text-muted">Nothing for you right now.</div>
            )}
          </div>
        </div>
      </div>

      {list && (
        <div className="fade-in border-t border-line px-4 py-3 sm:px-5">
          <ExpectationList items={expectations} onOpen={onExpectation} />
        </div>
      )}

      <div className="flex flex-wrap items-center gap-x-5 gap-y-2 border-t border-line px-4 py-2.5 text-[12.5px] sm:px-5">
        <span className={cx('inline-flex min-w-0 items-center gap-1.5', busy ? 'text-violet' : 'text-muted')}>
          {busy ? <Spinner className="size-3.5 shrink-0" /> : <Icon name="sparkle" className="size-3.5 shrink-0" />}
          <span className="whitespace-nowrap font-semibold">{busy ? `AI is ${activity!.state === 'queued' ? 'about to review answers' : activity!.state}` : 'AI idle'}</span>
          {activity?.note && <span className="max-w-[52ch] truncate" title={activity.note}>· {activity.note}</span>}
        </span>
        {last && (
          <span className="inline-flex min-w-0 items-center gap-1.5 text-muted">
            <Icon name={last.actorKind === 'ai' ? 'sparkle' : 'user'} className={cx('size-3.5 shrink-0', last.actorKind === 'ai' ? 'text-violet' : 'text-teal')} />
            <span className="whitespace-nowrap">Last change:</span> <span className="font-semibold text-fg">{last.actorKind === 'ai' ? 'AI' : last.actor}</span>
            {last.why && <span className="max-w-[46ch] truncate" title={last.why}>· {last.why}</span>}
            <span className="shrink-0">· {relTime(last.at)}</span>
          </span>
        )}
        <span className="ml-auto">
          <MiniStepper step={step} />
        </span>
      </div>
    </div>
  )
}

function Tile({ label, hint, children }: { label: string; hint?: string; children: React.ReactNode }) {
  return (
    <div className="min-w-0 bg-surface p-3.5 sm:px-5">
      <div className="mb-1.5 flex items-baseline gap-1.5">
        <span className="text-[10.5px] font-semibold uppercase tracking-[0.06em] text-muted">{label}</span>
        {hint && <span className="truncate text-[11px] text-faint">{hint}</span>}
      </div>
      {children}
    </div>
  )
}

const originOrder = ['client', 'requirement', 'criterion', 'playbook', 'instruction', 'ai']
const originLabel: Record<string, string> = { client: 'Client asks', requirement: 'Requirements', criterion: 'Evaluation criteria', playbook: 'Playbook', instruction: 'Bid manager', ai: 'AI decisions' }

/** Compact list of every expectation (replaces the W4 tiles): state dot, text, points; open ones first. */
function ExpectationList({ items, onOpen }: { items: Expectation[]; onOpen: (e: Expectation) => void }) {
  const groups = originOrder.map((o) => ({ o, list: items.filter((e) => e.origin === o) })).filter((g) => g.list.length)
  const rank: Record<string, number> = { missing: 0, decision: 1, partial: 2, done: 3 }
  return (
    <div className="grid gap-x-6 gap-y-3 md:grid-cols-2">
      {groups.map(({ o, list }) => (
        <div key={o} className="min-w-0">
          <div className="mb-1 text-[11px] font-semibold uppercase tracking-[0.05em] text-muted">{originLabel[o] ?? o}</div>
          <ul className="space-y-0.5">
            {[...list]
              .sort((a, b) => (rank[a.state] ?? 9) - (rank[b.state] ?? 9) || b.points - a.points)
              .slice(0, 12)
              .map((e) => (
                <li key={e.key}>
                  <button className="flex w-full cursor-pointer items-center gap-2 rounded px-1 py-0.5 text-left text-[12.5px] hover:bg-sunken" onClick={() => onOpen(e)} title={`${e.state} · ${e.points} points`}>
                    <span className={cx('size-2.5 shrink-0 rounded-full', stateDot[e.state] ?? 'bg-line')} />
                    <span className={cx('min-w-0 flex-1 truncate', e.state === 'done' && 'text-muted')}>{e.text}</span>
                    <span className="shrink-0 font-mono text-[11px] text-faint">{e.points}</span>
                  </button>
                </li>
              ))}
            {list.length > 12 && <li className="px-1 text-[11.5px] text-faint">+{list.length - 12} more</li>}
          </ul>
        </div>
      ))}
    </div>
  )
}
