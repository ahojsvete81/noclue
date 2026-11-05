import { useMutation } from '@tanstack/react-query'
import { useEffect, useState } from 'react'
import { api } from '../api/client'
import type { Section, SectionDetail, SectionPatch, SectionQuestion } from '../api/types'
import { cx, relTime } from '../lib'
import { usePersona } from '../persona'
import { focusPatch, PatchCard } from './PatchCard'
import { Avatar, Button, Card, CardHeader, Chip, ErrorBox, Icon, inputCls, Spinner } from './ui'

// ---------------------------------------------------------------- helpers

export const agentBusy = (s: Section) => s.agentState === 'queued' || s.agentState === 'working'
export const pendingAnswers = (s: Section) => s.questions.filter((q) => q.status !== 'open' && q.agentVerdict === 'pending')
export const proposedAnswerPatches = (d: SectionDetail) => d.patches.filter((p) => p.origin === 'answers' && p.status === 'proposed')

/** Questions without an assignee go to the section owner (Playbooks/README.md). */
export const assigneeOf = (q: SectionQuestion, d: SectionDetail) => q.assigneeExpertId ?? d.section.ownerExpertId ?? null

function useNow(active: boolean) {
  const [now, setNow] = useState(() => Date.now())
  useEffect(() => {
    if (!active) return
    const t = setInterval(() => setNow(Date.now()), 1000)
    return () => clearInterval(t)
  }, [active])
  return now
}

function elapsed(since: string | null | undefined, now: number) {
  if (!since) return ''
  const s = Math.max(0, Math.floor((now - new Date(since).getTime()) / 1000))
  return s < 60 ? `${s}s` : `${Math.floor(s / 60)}m ${String(s % 60).padStart(2, '0')}s`
}

/** Is the agent done with this answer? (used answers stay "live" while their patch is still proposed) */
function isFinal(q: SectionQuestion, patches: SectionPatch[]) {
  if (q.status === 'open') return false
  const v = q.agentVerdict
  if (v == null) return true // answered before answer review existed
  if (v === 'pending') return false
  if (v === 'used') return patches.find((p) => p.id === q.patchId)?.status !== 'proposed'
  return true
}

interface Thread {
  q: SectionQuestion
  children: Thread[]
}

function buildThreads(questions: SectionQuestion[]): Thread[] {
  const ids = new Set(questions.map((q) => q.id))
  const byParent = new Map<string, SectionQuestion[]>()
  for (const q of questions) {
    if (q.followUpOf && ids.has(q.followUpOf)) {
      byParent.set(q.followUpOf, [...(byParent.get(q.followUpOf) ?? []), q])
    }
  }
  const make = (q: SectionQuestion, depth = 0): Thread => ({
    q,
    children: depth > 6 ? [] : (byParent.get(q.id) ?? []).map((c) => make(c, depth + 1)),
  })
  return questions.filter((q) => !q.followUpOf || !ids.has(q.followUpOf)).map((q) => make(q))
}

const flatten = (t: Thread): SectionQuestion[] => [t.q, ...t.children.flatMap(flatten)]

// ---------------------------------------------------------------- agent strip (under the readiness bar)

export function AgentStrip({ d, onReview, reviewing }: { d: SectionDetail; onReview: () => void; reviewing: boolean }) {
  const s = d.section
  const busy = agentBusy(s)
  const now = useNow(busy)
  const pending = pendingAnswers(s).length
  const proposals = proposedAnswerPatches(d)

  if (!busy && !s.agentNote && pending === 0 && proposals.length === 0) return null

  return (
    <div className="space-y-2 border-t border-line px-5 py-3">
      {busy ? (
        <div className="fade-in flex flex-wrap items-center gap-3 rounded-lg border border-violet/35 bg-violet-soft/60 px-3 py-2.5">
          <span className="relative grid size-7 place-items-center rounded-full bg-violet text-white dark:text-[#120d2b]">
            <Icon name="sparkle" className="size-4" />
            <span className="live-dot absolute -right-0.5 -top-0.5 size-2.5 rounded-full bg-violet ring-2 ring-surface" />
          </span>
          <div className="min-w-0 flex-1">
            <div className="text-[13px] font-semibold text-violet">
              {s.agentState === 'queued' ? 'Agent queued' : 'Agent is working'}
            </div>
            <div className="text-[12.5px] text-fg/85">
              {s.agentNote || (s.agentState === 'queued' ? 'Waiting a few seconds for more answers' : 'Reviewing answers')}
            </div>
          </div>
          <span className="flex items-center gap-1.5 font-mono text-[12px] text-violet">
            <Spinner className="size-3.5" />
            {elapsed(s.agentUpdatedAt, now)}
          </span>
        </div>
      ) : (
        s.agentNote && (
          <div className="flex items-center gap-2 text-[12.5px] text-muted">
            <Icon name="sparkle" className="size-3.5 text-violet" />
            <span>
              <span className="font-medium text-fg/85">Agent:</span> {s.agentNote}
              {s.agentUpdatedAt && <span className="text-faint"> · {relTime(s.agentUpdatedAt)}</span>}
            </span>
          </div>
        )
      )}

      {pending > 0 && (
        <div className="flex flex-wrap items-center gap-2 text-[12.5px] text-amber">
          <Icon name="info" className="size-3.5" />
          <span className="flex-1">
            {pending} answer{pending > 1 ? 's' : ''} waiting for the agent — readiness updates when you accept its proposal
          </span>
          {!busy && (
            <Button size="sm" variant="violet" icon="sparkle" loading={reviewing} onClick={onReview}>
              Incorporate answers now
            </Button>
          )}
        </div>
      )}
      {proposals.length > 0 && (
        <button className="flex cursor-pointer items-center gap-2 text-[12.5px] text-teal-strong hover:underline" onClick={() => focusPatch(proposals[0]!.id)}>
          <Icon name="check" className="size-3.5" />
          The agent proposed a change from {proposals[0]!.questionIds?.length ?? 0} answer{proposals[0]!.questionIds?.length === 1 ? '' : 's'} — accept it to update
          readiness
          <Icon name="arrow" className="size-3.5" />
        </button>
      )}
    </div>
  )
}

// ---------------------------------------------------------------- questions with lifecycle

export function QuestionsCard({ d, onChanged, onReview, reviewing }: { d: SectionDetail; onChanged: () => Promise<void>; onReview: () => void; reviewing: boolean }) {
  const { persona } = usePersona()
  const [mineOnly, setMineOnly] = useState(false)
  const [showHistory, setShowHistory] = useState(false)
  const qs = d.section.questions
  if (qs.length === 0) return null

  const isMine = (q: SectionQuestion) => persona.expertId != null && assigneeOf(q, d) === persona.expertId
  const threads = buildThreads(qs)
  const active = threads.filter((t) => flatten(t).some((q) => !isFinal(q, d.patches)))
  const history = threads.filter((t) => !active.includes(t))
  const hasMineOpen = (t: Thread) => flatten(t).some((q) => q.status === 'open' && isMine(q))
  const shown = (mineOnly ? active.filter(hasMineOpen) : active).sort((a, b) => Number(hasMineOpen(b)) - Number(hasMineOpen(a)))
  const openCount = qs.filter((q) => q.status === 'open').length
  const mineCount = qs.filter((q) => q.status === 'open' && isMine(q)).length
  const pending = pendingAnswers(d.section).length

  return (
    <Card id="questions" className={cx('scroll-mt-20', openCount > 0 && 'border-amber/40')}>
      <CardHeader
        title={
          <span className="flex flex-wrap items-center gap-2">
            Questions for the experts
            {openCount > 0 && <span className="rounded-full bg-amber-soft px-2 py-px font-mono text-[11.5px] text-amber">{openCount} open</span>}
            {pending > 0 && <span className="rounded-full bg-violet-soft px-2 py-px font-mono text-[11.5px] text-violet">{pending} with the agent</span>}
          </span>
        }
        icon="question"
        sub="The agent reviews each answer and proposes one change — or asks a follow-up"
        right={
          <div className="flex items-center gap-2">
            {pending > 0 && !agentBusy(d.section) && (
              <Button size="sm" variant="ghost" icon="sparkle" loading={reviewing} onClick={onReview}>
                Incorporate now
              </Button>
            )}
            {persona.expertId != null && openCount > 0 && (
              <label className={cx('flex cursor-pointer items-center gap-1.5 rounded-lg px-2 py-1 text-[12.5px] transition', mineOnly ? 'bg-violet-soft text-violet' : 'text-muted hover:bg-sunken')}>
                <input type="checkbox" checked={mineOnly} onChange={(e) => setMineOnly(e.target.checked)} className="accent-[var(--violet)]" />
                Assigned to me
                <span className="font-mono text-[11px]">{mineCount}</span>
              </label>
            )}
          </div>
        }
      />
      <div className="divide-y divide-line">
        {active.length === 0 && <div className="px-4 py-3 text-[13px] text-muted">All questions are settled.</div>}
        {active.length > 0 && shown.length === 0 && <div className="px-4 py-3 text-[13px] text-muted">No open questions are assigned to {persona.name}.</div>}
        {shown.map((t) => (
          <QuestionNode key={t.q.id} t={t} d={d} depth={0} isMine={isMine} onChanged={onChanged} />
        ))}
      </div>
      {history.length > 0 && (
        <div className="border-t border-line px-4 py-2.5">
          <button className="flex cursor-pointer items-center gap-1 text-xs font-medium text-muted hover:text-fg" onClick={() => setShowHistory((x) => !x)}>
            <Icon name="chevron" className={cx('size-3.5 transition', showHistory && 'rotate-90')} />
            History · {history.reduce((a, t) => a + flatten(t).length, 0)} settled
          </button>
          {showHistory && (
            <ul className="mt-2 space-y-1.5">
              {history.flatMap(flatten).map((q) => (
                <HistoryRow key={q.id} q={q} d={d} />
              ))}
            </ul>
          )}
        </div>
      )}
    </Card>
  )
}

function VerdictChip({ q, d }: { q: SectionQuestion; d: SectionDetail }) {
  const v = q.agentVerdict
  if (v === 'pending')
    return (
      <Chip tone="violet">
        <Spinner className="-ml-0.5 size-3" />
        {agentBusy(d.section) ? 'Agent reviewing…' : 'Waiting for the agent'}
      </Chip>
    )
  if (v === 'used') {
    const p = d.patches.find((x) => x.id === q.patchId)
    const label = p?.status === 'accepted' ? `Used in change #${q.patchId} · accepted` : p?.status === 'proposed' || !p ? `Used in proposed change #${q.patchId ?? '?'}` : `Change #${q.patchId} ${p.status}`
    return (
      <button
        type="button"
        onClick={() => q.patchId != null && focusPatch(q.patchId)}
        className="inline-flex h-[22px] cursor-pointer items-center gap-1.5 rounded-full border border-teal/30 bg-teal-soft px-2 text-[11.5px] font-medium text-teal-strong transition hover:border-teal"
      >
        <Icon name="check" className="size-3" strokeWidth={2.4} />
        {label}
        {p?.status === 'proposed' && <Icon name="arrow" className="size-3" />}
      </button>
    )
  }
  if (v === 'insufficient')
    return (
      <Chip tone="amber">
        <Icon name="question" className="-ml-0.5 size-3" />
        Not enough — follow-up asked
      </Chip>
    )
  if (v === 'conflict')
    return (
      <Chip tone="amber">
        <Icon name="error" className="-ml-0.5 size-3" />
        Conflicts — follow-up asked
      </Chip>
    )
  return (
    <Chip tone="teal">
      <Icon name="check" className="-ml-0.5 size-3" /> Answered
    </Chip>
  )
}

function QuestionNode({
  t,
  d,
  depth,
  isMine,
  onChanged,
}: {
  t: Thread
  d: SectionDetail
  depth: number
  isMine: (q: SectionQuestion) => boolean
  onChanged: () => Promise<void>
}) {
  const { persona, expertById } = usePersona()
  const q = t.q
  const [answer, setAnswer] = useState('')
  const item = q.itemKey ? d.section.items.find((i) => i.key === q.itemKey) : undefined
  const assigneeId = assigneeOf(q, d)
  const assignee = expertById(assigneeId)
  const byOwner = q.assigneeExpertId == null
  const mine = q.status === 'open' && isMine(q)
  const followUp = depth > 0
  const m = useMutation({
    mutationFn: () => api.answerQuestion(d.section.id, q.id, answer.trim(), persona.name),
    onSuccess: async () => {
      setAnswer('')
      await onChanged()
    },
  })

  return (
    <div className={cx('relative', depth === 0 ? 'px-4 py-3' : 'mt-3', mine && depth === 0 && 'bg-violet-soft/35')}>
      {mine && depth === 0 && <span className="absolute inset-y-0 left-0 w-[3px] bg-violet" />}
      <div className={cx(followUp && cx('rounded-lg border bg-surface px-3 py-2.5', mine ? 'border-violet/40 bg-violet-soft/30' : 'border-line'))}>
        {followUp && (
          <div className="mb-1 flex items-center gap-1.5 text-[11px] font-semibold uppercase tracking-[0.06em] text-violet">
            <Icon name="sparkle" className="size-3" />
            Follow-up from the agent
          </div>
        )}
        <div className="flex items-start gap-2.5">
          {!followUp && (
            <div
              className={cx(
                'mt-0.5 grid size-6 shrink-0 place-items-center rounded-full',
                q.status === 'open' || q.agentVerdict === 'insufficient' || q.agentVerdict === 'conflict'
                  ? 'bg-amber-soft text-amber'
                  : q.agentVerdict === 'pending'
                    ? 'bg-violet-soft text-violet'
                    : 'bg-teal-soft text-teal',
              )}
            >
              <Icon name={q.status === 'open' ? 'question' : q.agentVerdict === 'pending' ? 'sparkle' : q.agentVerdict === 'insufficient' || q.agentVerdict === 'conflict' ? 'info' : 'check'} className="size-3.5" />
            </div>
          )}
          <div className="min-w-0 flex-1">
            <div className="text-[13.5px] font-medium">{q.text}</div>
            <div className="mt-1 flex flex-wrap items-center gap-x-3 gap-y-1 text-xs text-muted">
              {item && (
                <span>
                  Fills <span className="font-medium text-fg/80">{item.text}</span>
                </span>
              )}
              {assigneeId != null && (
                <span className="inline-flex min-w-0 items-center gap-1.5" title={q.assigneeReason ?? (byOwner ? 'Goes to the section owner' : undefined)}>
                  <Avatar name={assignee?.name ?? '?'} tone={mine ? 'violet' : 'neutral'} className="size-5 text-[9px]" />
                  <span className={cx('font-medium', mine ? 'text-violet' : 'text-fg/80')}>{mine ? 'You' : (assignee?.name ?? `Expert #${assigneeId}`)}</span>
                  <span className="truncate text-faint">{byOwner ? '· section owner' : q.assigneeReason ? `· ${q.assigneeReason}` : ''}</span>
                </span>
              )}
            </div>

            {q.status === 'open' ? (
              <>
                <form
                  className="mt-2 flex items-end gap-2"
                  onSubmit={(e) => {
                    e.preventDefault()
                    if (answer.trim()) m.mutate()
                  }}
                >
                  <textarea
                    rows={answer.length > 80 ? 3 : 1}
                    className={cx(inputCls, 'min-h-9 resize-y py-1.5')}
                    placeholder={`Answer as ${persona.name}…`}
                    value={answer}
                    onChange={(e) => setAnswer(e.target.value)}
                    onKeyDown={(e) => {
                      if (e.key === 'Enter' && (e.ctrlKey || e.metaKey) && answer.trim()) m.mutate()
                    }}
                  />
                  <Button type="submit" variant="primary" loading={m.isPending} disabled={!answer.trim()}>
                    Answer
                  </Button>
                </form>
                <ErrorBox error={m.error} className="mt-2" />
              </>
            ) : (
              <div className="fade-in mt-2 space-y-1.5">
                <div className="flex items-start gap-2 rounded-lg bg-sunken/70 px-2.5 py-2 text-[13px]">
                  <Avatar name={q.answeredBy || '?'} className="size-5 text-[9px]" />
                  <div className="min-w-0 flex-1">
                    <div className="text-[11.5px] text-muted">
                      <span className="font-medium text-fg/85">{q.answeredBy || 'Expert'}</span>
                      {q.answeredAt && <> · {relTime(q.answeredAt)}</>}
                    </div>
                    <div className="whitespace-pre-wrap break-words">{q.answer}</div>
                  </div>
                </div>
                <div className="flex flex-wrap items-start gap-2">
                  <VerdictChip q={q} d={d} />
                  {q.agentNote && <span className="min-w-0 flex-1 pt-0.5 text-[12.5px] text-muted">{q.agentNote}</span>}
                </div>
              </div>
            )}

            {t.children.length > 0 && (
              <div className="border-l-2 border-violet/30 pl-3">
                {t.children.map((c) => (
                  <QuestionNode key={c.q.id} t={c} d={d} depth={depth + 1} isMine={isMine} onChanged={onChanged} />
                ))}
              </div>
            )}
          </div>
        </div>
      </div>
    </div>
  )
}

function HistoryRow({ q, d }: { q: SectionQuestion; d: SectionDetail }) {
  return (
    <li className="rounded-lg bg-sunken/60 px-3 py-2 text-[12.5px]">
      <div className="flex flex-wrap items-center gap-2">
        {q.followUpOf && <span className="text-[10.5px] font-semibold uppercase tracking-[0.05em] text-violet">Follow-up</span>}
        <span className="min-w-0 flex-1 text-muted">{q.text}</span>
        <VerdictChip q={q} d={d} />
      </div>
      <div className="mt-0.5 flex gap-1.5">
        <span className="font-medium">{q.answeredBy || 'Expert'}:</span>
        <span className="min-w-0 break-words text-fg/85">{q.answer}</span>
      </div>
      {q.agentNote && <div className="mt-0.5 text-muted">Agent: {q.agentNote}</div>}
    </li>
  )
}

// ---------------------------------------------------------------- proposals made from answers

export function usePatchDecision(onChanged: () => Promise<void>) {
  const { persona } = usePersona()
  const [busy, setBusy] = useState<{ id: number; kind: 'accept' | 'reject' } | null>(null)
  const [err, setErr] = useState<{ id: number; e: unknown } | null>(null)
  const decide = async (p: SectionPatch, kind: 'accept' | 'reject') => {
    setBusy({ id: p.id, kind })
    setErr(null)
    try {
      if (kind === 'accept') await api.acceptPatch(p.id, persona.name)
      else await api.rejectPatch(p.id, persona.name)
      await onChanged()
    } catch (e) {
      setErr({ id: p.id, e })
    } finally {
      setBusy(null)
    }
  }
  return { busy, err, decide }
}

export function AnswerProposalsCard({ d, onChanged }: { d: SectionDetail; onChanged: () => Promise<void> }) {
  const { busy, err, decide } = usePatchDecision(onChanged)
  const list = d.patches.filter((p) => p.origin === 'answers').sort((a, b) => b.id - a.id)
  if (list.length === 0 && !agentBusy(d.section)) return null
  const proposed = list.filter((p) => p.status === 'proposed')
  const past = list.filter((p) => p.status !== 'proposed')

  return (
    <Card className={cx(proposed.length > 0 && 'border-teal/40')}>
      <CardHeader
        title={
          <span className="flex items-center gap-2">
            Changes from expert answers
            {proposed.length > 0 && <span className="rounded-full bg-teal-soft px-2 py-px font-mono text-[11.5px] text-teal-strong">{proposed.length} to review</span>}
          </span>
        }
        icon="sparkle"
        sub="The agent weaves answers into the text; readiness moves only when you accept"
      />
      <div className="space-y-3 p-4">
        {proposed.length === 0 && agentBusy(d.section) && (
          <div className="flex items-center gap-2 rounded-lg border border-dashed border-violet/40 px-3 py-3 text-[13px] text-violet">
            <Spinner className="size-4" />
            {d.section.agentNote || 'The agent is preparing a proposal…'}
          </div>
        )}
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
        {past.map((p) => (
          <PatchCard key={p.id} patch={p} section={d.section} onAccept={() => {}} onReject={() => {}} />
        ))}
      </div>
    </Card>
  )
}
