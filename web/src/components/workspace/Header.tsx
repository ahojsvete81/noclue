import { useMutation } from '@tanstack/react-query'
import { useState, type ReactNode } from 'react'
import { Link } from 'react-router-dom'
import type { SectionDetail } from '../../api/types'
import { GatesBlockedError, type Gate } from '../../api/workspace'
import { cx, daysLeft, errorText, humanize } from '../../lib'
import { usePersona } from '../../persona'
import { Button, Card, Icon, inputCls, Mono, SectionStatusChip } from '../ui'
import { STEPS, type StepState } from './common'
import type { WorkspaceSource } from './source'

export function WorkspaceHeader({
  d,
  src,
  projectName,
  deadline,
  drafting,
  gates,
  reviewAvailable,
  onChanged,
  onReanalyze,
  reanalyzing,
  improve,
  children,
}: {
  d: SectionDetail
  src: WorkspaceSource
  projectName: string | undefined
  deadline: string | null | undefined
  drafting: boolean
  gates: Gate[] | null
  reviewAvailable: boolean
  onChanged: () => Promise<void>
  onReanalyze: () => void
  reanalyzing: boolean
  /** the Improve with AI control (W5/W6) */
  improve?: ReactNode
  /** status panel, agent strip, notices */
  children?: ReactNode
}) {
  const s = d.section
  const days = daysLeft(deadline)
  return (
    <Card>
      <div className="flex flex-wrap items-start gap-x-5 gap-y-3 px-4 pt-4 sm:px-5">
        <div className="min-w-0 flex-1 basis-[320px]">
          <div className="flex items-center gap-1 text-xs text-muted">
            <Link to="/" className="hover:text-fg">
              Projects
            </Link>
            <Icon name="chevron" className="size-3 text-faint" />
            <Link to={`/projects/${s.projectId}`} className="truncate hover:text-fg">
              {projectName ?? `Project #${s.projectId}`}
            </Link>
            <Icon name="chevron" className="size-3 text-faint" />
            <span>Section {s.number}</span>
          </div>
          <div className="mt-1 flex flex-wrap items-center gap-2.5">
            <h1 className="text-[22px] font-semibold tracking-[-0.02em] sm:text-[24px]">{s.title}</h1>
            <SectionStatusChip status={drafting ? 'drafting' : s.status} />
          </div>
          <div className="mt-1 flex flex-wrap items-center gap-x-2 gap-y-1 text-[13px] text-muted">
            <span>
              Owner: <strong className="font-semibold text-fg">{d.owner?.name ?? 'unassigned'}</strong>
              {d.owner && <> ({d.owner.roleTitle || humanize(d.owner.role)})</>}
            </span>
            {days != null && (
              <>
                <span className="text-faint">·</span>
                <span className={cx(days <= 3 && 'font-medium text-amber')}>{days < 0 ? `${-days} days overdue` : days === 0 ? 'due today' : `due in ${days} day${days > 1 ? 's' : ''}`}</span>
              </>
            )}
            <span className="text-faint">·</span>
            <Mono className="text-xs">v{s.version}</Mono>
          </div>
        </div>
        <div className="flex flex-wrap items-center gap-2">
          <Button icon="refresh" size="md" variant="ghost" loading={reanalyzing} disabled={drafting} onClick={onReanalyze} title="Draft the section again from the RFP and knowledge base">
            {drafting ? 'Drafting…' : 'Re-analyze'}
          </Button>
          {improve}
          <ApproveControl d={d} src={src} gates={gates} reviewAvailable={reviewAvailable} drafting={drafting} onChanged={onChanged} />
        </div>
      </div>
      {children}
    </Card>
  )
}

export function GateChip({ g }: { g: Gate }) {
  const tone = g.ok ? 'bg-teal-soft text-teal-strong' : g.blocking ? 'bg-red-soft text-red' : 'bg-amber-soft text-amber'
  return (
    <span
      title={g.ok ? 'Gate met' : g.blocking ? 'Blocks approval (override needs a comment)' : 'Attention — does not block approval'}
      className={cx('inline-flex items-center gap-1.5 rounded-full px-2.5 py-1 text-[12.5px] font-semibold', tone)}
    >
      <span aria-hidden>{g.ok ? '✓' : g.blocking ? '✕' : '●'}</span>
      {g.label}
      {g.value && <span className="font-mono text-[11.5px] font-medium opacity-85">{g.value}</span>}
    </span>
  )
}

/** The process steps, small: secondary to the status panel. */
export function MiniStepper({ step }: { step: StepState }) {
  const cur = Math.min(step.current, STEPS.length - 1)
  return (
    <ol className="flex items-center gap-1" aria-label="Section progress" title={STEPS.map((l, i) => `${i + 1}. ${l}: ${step.hints[i]}`).join('\n')}>
      {STEPS.map((label, i) => {
        const done = i < step.current
        const now = i === step.current
        const bad = now && step.failed
        return (
          <li key={label} className="flex items-center gap-1" aria-current={now ? 'step' : undefined}>
            <span
              className={cx(
                'grid size-4 place-items-center rounded-full text-[9.5px] font-bold',
                done && 'bg-teal text-white dark:text-[#06201c]',
                now && !bad && 'bg-violet text-white ring-2 ring-violet-soft dark:text-[#120d2b]',
                bad && 'bg-red text-white',
                !done && !now && 'bg-sunken text-muted ring-1 ring-line',
              )}
            >
              {done ? '✓' : i + 1}
            </span>
            {i < STEPS.length - 1 && <span className={cx('h-px w-2.5', done ? 'bg-teal' : 'bg-line')} />}
          </li>
        )
      })}
      <li className="ml-1 text-[12px] font-semibold text-fg">{step.current >= STEPS.length ? 'Approved' : STEPS[cur]}</li>
    </ol>
  )
}

// ---------------------------------------------------------------- approve with gates

function ApproveControl({
  d,
  src,
  gates,
  reviewAvailable,
  drafting,
  onChanged,
}: {
  d: SectionDetail
  src: WorkspaceSource
  gates: Gate[] | null
  reviewAvailable: boolean
  drafting: boolean
  onChanged: () => Promise<void>
}) {
  const { persona } = usePersona()
  const s = d.section
  const [blocked, setBlocked] = useState<{ message: string; gates: Gate[] } | null>(null)
  const [comment, setComment] = useState('')
  const failing = (gates ?? []).filter((g) => !g.ok && g.blocking)

  const approve = useMutation({
    mutationFn: async (override: boolean) => {
      if (!reviewAvailable) return src.approveLegacy(s.id, persona.name)
      return src.putReview(s.id, override ? { author: persona.name, verdict: 'approve', override: true, comment: comment.trim() } : { author: persona.name, verdict: 'approve' })
    },
    onSuccess: async () => {
      setBlocked(null)
      setComment('')
      await onChanged()
    },
    onError: (e) => {
      if (e instanceof GatesBlockedError) setBlocked({ message: e.message, gates: e.gates.length ? e.gates : failing })
    },
  })

  const click = () => {
    if (!reviewAvailable) {
      if (s.readinessPct < 100 && !confirm(`Readiness is ${s.readinessPct}%. Approve the section anyway?`)) return
      approve.mutate(false)
      return
    }
    // gates known to block: show them right away; the server stays the authority (409 opens the same panel)
    if (failing.length) setBlocked({ message: 'These gates block the approval.', gates: failing })
    else approve.mutate(false)
  }

  const approved = s.status === 'approved'
  return (
    <div className="relative">
      <Button
        variant="teal"
        icon={approved ? 'check' : failing.length ? undefined : 'check'}
        loading={approve.isPending && !blocked}
        disabled={approved || drafting}
        onClick={click}
        title={failing.length ? `${failing.length} gate${failing.length > 1 ? 's' : ''} open` : undefined}
      >
        {failing.length > 0 && !approved && (
          <span className="grid size-[18px] place-items-center rounded-full bg-white/25 font-mono text-[11px]" aria-hidden>
            {failing.length}
          </span>
        )}
        {approved ? 'Approved' : 'Approve'}
      </Button>
      {approve.error && !(approve.error instanceof GatesBlockedError) && (
        <div className="absolute right-0 top-full z-20 mt-2 w-72 rounded-lg border border-red/30 bg-red-soft px-3 py-2 text-[12.5px] text-red shadow-pop">{errorText(approve.error)}</div>
      )}
      {blocked && (
        <div className="fade-in absolute right-0 top-full z-30 mt-2 w-[min(380px,calc(100vw-32px))] rounded-xl border border-line bg-surface p-4 shadow-pop">
          <div className="flex items-start gap-2">
            <Icon name="error" className="mt-0.5 size-4 text-red" />
            <div className="min-w-0 flex-1">
              <div className="text-[13.5px] font-semibold">{blocked.gates.length} gate{blocked.gates.length === 1 ? '' : 's'} block the approval</div>
              <div className="text-[12.5px] text-muted">{blocked.message}</div>
            </div>
            <button className="cursor-pointer text-muted hover:text-fg" aria-label="Close" onClick={() => setBlocked(null)}>
              <Icon name="x" className="size-4" />
            </button>
          </div>
          <div className="mt-3 flex flex-wrap gap-1.5">
            {blocked.gates.map((g) => (
              <GateChip key={g.key} g={g} />
            ))}
          </div>
          <label className="mt-3 block">
            <span className="mb-1 block text-xs font-medium text-muted">Approve anyway — why? (recorded with the override)</span>
            <textarea rows={2} className={cx(inputCls, 'resize-none')} placeholder="e.g. the client accepted the open MUST in the Q&A round" value={comment} onChange={(e) => setComment(e.target.value)} />
          </label>
          <div className="mt-2 flex justify-end gap-2">
            <Button size="sm" variant="ghost" onClick={() => setBlocked(null)}>
              Cancel
            </Button>
            <Button size="sm" variant="teal" icon="check" disabled={!comment.trim()} loading={approve.isPending} onClick={() => approve.mutate(true)}>
              Approve with override
            </Button>
          </div>
        </div>
      )}
    </div>
  )
}
