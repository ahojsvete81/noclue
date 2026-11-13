import type { ReactNode } from 'react'
import type { SectionDetail, SectionQuestion } from '../../api/types'
import type { ActorKind, ChangesView, CriterionView, Gate, SectionReviewView } from '../../api/workspace'
import { cx } from '../../lib'
import type { Persona } from '../../persona'
import { assigneeOf } from '../AnswerReview'
import { Icon } from '../ui'

// ---------- colour language: violet = AI, teal = people, amber = attention, red = missing / blocking

export const actorBar = (k: ActorKind | string) => (k === 'ai' ? 'bg-violet' : 'bg-teal')
export const actorBorder = (k: ActorKind | string) => (k === 'ai' ? 'border-violet' : 'border-teal')
export const actorTint = (k: ActorKind | string) => (k === 'ai' ? 'bg-violet-soft/45' : 'bg-teal-soft/45')
export const actorChip = (k: ActorKind | string) => (k === 'ai' ? 'bg-violet-soft text-violet' : 'bg-teal-soft text-teal-strong')

export function ReasonChip({ actorKind, actor, why, onClick, className, title }: { actorKind: ActorKind | string; actor: string; why?: string | null; onClick?: () => void; className?: string; title?: string }) {
  const body = (
    <>
      {actorKind === 'ai' ? <Icon name="sparkle" className="size-3" /> : <Icon name="user" className="size-3" />}
      <span className="truncate">
        {actorKind === 'ai' ? 'AI' : actor}
        {why ? ` · ${why}` : ''}
      </span>
    </>
  )
  const cls = cx('inline-flex max-w-full items-center gap-1 rounded-full px-2 py-0.5 text-[11.5px] font-semibold', actorChip(actorKind), className)
  return onClick ? (
    <button type="button" title={title} onClick={onClick} className={cx(cls, 'cursor-pointer hover:opacity-85')}>
      {body}
    </button>
  ) : (
    <span title={title} className={cls}>
      {body}
    </span>
  )
}

/** Number badge of a question among "things only you know" (1, 2, 3 …). */
export function QNum({ n, small }: { n: number; small?: boolean }) {
  return (
    <span className={cx('inline-grid shrink-0 place-items-center rounded-full bg-violet font-mono font-bold text-white dark:text-[#120d2b]', small ? 'size-[15px] text-[9.5px]' : 'mt-px size-[18px] text-[11px]')}>
      {n + 1}
    </span>
  )
}

export function Cap({ children, className }: { children: ReactNode; className?: string }) {
  return <span className={cx('text-[11px] font-semibold uppercase tracking-[0.06em] text-muted', className)}>{children}</span>
}

/** Scrolls to an element and flashes it. */
export function flashTo(elementId: string, cls = 'q-flash') {
  const el = document.getElementById(elementId)
  if (!el) return false
  el.scrollIntoView({ behavior: 'smooth', block: 'center' })
  el.classList.remove(cls)
  void el.offsetWidth
  el.classList.add(cls)
  setTimeout(() => el.classList.remove(cls), 1800)
  return true
}

// ---------- scores (1–5 per criterion → 0–100 for the badges)

function weighted(list: { w: number | null; v: number }[]) {
  if (!list.length) return null
  const anyW = list.some((x) => x.w != null && x.w > 0)
  let sum = 0
  let ws = 0
  for (const x of list) {
    const w = anyW ? Math.max(0, x.w ?? 0) : 1
    sum += w * x.v
    ws += w
  }
  return ws > 0 ? sum / ws : null
}

/** AI section score 0–100: the judge's latest section score, else the weighted criterion scores (1–5 → ×20). */
export function aiTotal(criteria: CriterionView[], changes: ChangesView | null): number | null {
  const t = changes?.scoreTrend ?? []
  if (t.length) return Math.round(t[t.length - 1]!.score)
  const scored = criteria.filter((c) => c.aiScore != null)
  const m = weighted(scored.map((c) => ({ w: c.weightPct, v: c.aiScore! })))
  return m == null ? null : Math.round(m * 20)
}

/** Score at the start of the period: the last point at or before `since`, else the first one. */
export function trendBase(changes: ChangesView | null): number | null {
  const t = changes?.scoreTrend ?? []
  if (t.length < 2) return null
  const since = changes?.since ? new Date(changes.since).getTime() : NaN
  const before = Number.isFinite(since) ? t.filter((p) => new Date(p.at).getTime() <= since) : []
  return (before.length ? before[before.length - 1]! : t[0]!).score
}

export function trendDelta(changes: ChangesView | null): number | null {
  const t = changes?.scoreTrend ?? []
  const base = trendBase(changes)
  return base == null ? null : Math.round(t[t.length - 1]!.score - base)
}

/** Expert's own score per criterion: the review first, then what the expectations view carries. */
export function expertScores(criteria: CriterionView[], review: SectionReviewView | null | undefined, local: Record<string, number | null> = {}): Record<string, number> {
  const out: Record<string, number> = {}
  for (const c of criteria) if (c.expertScore != null) out[c.id] = c.expertScore
  for (const s of review?.scores ?? []) if (s.score >= 1) out[s.criterionId] = s.score
  for (const [k, v] of Object.entries(local)) {
    if (v == null) delete out[k]
    else out[k] = v
  }
  return out
}

export function expertTotal(criteria: CriterionView[], scores: Record<string, number>): { value: number | null; scored: number; total: number } {
  const scored = criteria.filter((c) => scores[c.id] != null)
  const m = scored.length === criteria.length ? weighted(scored.map((c) => ({ w: c.weightPct, v: scores[c.id]! }))) : null
  return { value: m == null ? null : Math.round(m * 20), scored: scored.length, total: criteria.length }
}

// ---------- questions for the acting persona

/** Open questions the acting persona should answer: assignee = their expert id; the bid owner sees all. Top first. */
export function questionsFor(d: SectionDetail, persona: Persona): SectionQuestion[] {
  const open = d.section.questions.filter((q) => q.status === 'open')
  const mine = persona.expertId == null ? open : open.filter((q) => assigneeOf(q, d) === persona.expertId)
  return mine
    .map((q, i) => ({ q, i }))
    .sort((a, b) => (b.q.points ?? 0) - (a.q.points ?? 0) || a.i - b.i)
    .map((x) => x.q)
}

// ---------- stepper

export const STEPS = ['Brief', 'Draft', 'Fill gaps', 'Score', 'Approve'] as const

export interface StepState {
  /** index of the current step; STEPS.length when approved */
  current: number
  failed: boolean
  hints: string[]
}

export function deriveStep(d: SectionDetail, drafting: boolean, gates: Gate[] | null, criteria: CriterionView[], scores: Record<string, number>): StepState {
  const s = d.section
  const open = s.questions.filter((q) => q.status === 'open').length
  const failing = (gates ?? []).filter((g) => !g.ok && g.blocking)
  const missingItems = s.items.filter((i) => i.state === 'missing').length
  const unscored = criteria.filter((c) => scores[c.id] == null).length
  const hints = [
    'RFP read, section planned',
    drafting ? 'The agent is drafting' : 'First draft by the agent',
    [open && `${open} open question${open > 1 ? 's' : ''}`, failing.length && `${failing.length} gate${failing.length > 1 ? 's' : ''} open`, !gates && missingItems && `${missingItems} missing item${missingItems > 1 ? 's' : ''}`]
      .filter(Boolean)
      .join(' · ') || 'Nothing missing',
    criteria.length ? (unscored ? `${unscored} of ${criteria.length} criteria not scored by you` : 'All criteria scored') : 'No evaluation criteria mapped',
    s.status === 'approved' ? 'Approved' : 'Your verdict',
  ]
  const failed = s.status === 'failed'
  let current: number
  if (s.status === 'approved') current = STEPS.length
  else if (s.status === 'pending' && !s.content.trim()) current = 0
  else if (drafting || !s.content.trim()) current = 1
  else if (open > 0 || failing.length > 0 || (!gates && missingItems > 0)) current = 2
  else if (criteria.length > 0 && unscored > 0) current = 3
  else current = 4
  return { current, failed, hints }
}
