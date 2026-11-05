import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useEffect, useLayoutEffect, useMemo, useRef, useState } from 'react'
import Markdown from 'react-markdown'
import { Link, useParams, useSearchParams } from 'react-router-dom'
import remarkGfm from 'remark-gfm'
import { api } from '../api/client'
import type { ChatMessage, Playbook, SectionDetail, SectionPatch, SectionQuestion } from '../api/types'
import { FileDrop, FileList } from '../components/FileDrop'
import { PatchCard } from '../components/PatchCard'
import { DecisionBadge, PlaybookBody, RoutingSummary, usePlaybook } from '../components/Playbook'
import { SourceList } from '../components/Sources'
import {
  Avatar,
  Button,
  Card,
  CardHeader,
  Empty,
  ErrorBox,
  FillModeTag,
  Icon,
  inputCls,
  ItemStateChip,
  Mono,
  ReadinessBar,
  ReadinessLegend,
  SectionStatusChip,
  Skeleton,
} from '../components/ui'
import { breakdown, cx, errorText, formatDate, humanize, relTime } from '../lib'
import { usePersona } from '../persona'

export default function SectionWorkspace() {
  const id = Number(useParams().id)
  const qc = useQueryClient()
  const { persona } = usePersona()
  const [kickedAt, setKickedAt] = useState(0)

  const q = useQuery({
    queryKey: ['section', id],
    queryFn: () => api.section(id),
    enabled: Number.isFinite(id),
    refetchInterval: (query) => {
      const d = query.state.data as SectionDetail | undefined
      if (d?.section.status === 'drafting' || d?.section.status === 'pending' && Date.now() - kickedAt < 120_000) return 2000
      if (Date.now() - kickedAt < 20_000) return 1500
      return false
    },
  })
  const d = q.data
  const playbookQ = usePlaybook(d?.section.configKey)
  const playbook = playbookQ.data ?? null
  const [notice, setNotice] = useState<string | null>(null)
  const projectQ = useQuery({
    queryKey: ['project', d?.section.projectId],
    queryFn: () => api.project(d!.section.projectId),
    enabled: !!d,
    staleTime: 30_000,
  })

  const refresh = async () => {
    await qc.invalidateQueries({ queryKey: ['section', id] })
    if (d) qc.invalidateQueries({ queryKey: ['project', d.section.projectId] })
    qc.invalidateQueries({ queryKey: ['tasks'] })
  }

  const reanalyze = useMutation({
    mutationFn: () => api.analyzeSection(id),
    onSuccess: (r) => {
      setNotice(r && r.started === false ? `Not started: ${r.reason ?? 'an analysis is already running'}` : null)
      setKickedAt(Date.now())
      refresh()
    },
  })
  const approveSection = useMutation({ mutationFn: () => api.approveSection(id, persona.name), onSuccess: refresh })

  if (q.isLoading)
    return (
      <div className="space-y-4">
        <Skeleton className="h-[132px]" />
        <div className="grid gap-5 lg:grid-cols-[minmax(0,7fr)_minmax(0,5fr)]">
          <Skeleton className="h-[540px]" />
          <Skeleton className="h-[540px]" />
        </div>
      </div>
    )
  if (q.error || !d)
    return (
      <Card>
        <Empty icon="error" title="Could not load the section">
          {errorText(q.error) || 'Not found.'}
        </Empty>
      </Card>
    )

  const s = d.section
  const b = breakdown(s.items)
  const openQ = s.questions.filter((x) => x.status === 'open')
  const drafting = s.status === 'drafting' || reanalyze.isPending

  return (
    <div className="space-y-5">
      {/* ---------- Header ---------- */}
      <Card className="overflow-hidden">
        <div className="flex flex-wrap items-start gap-4 px-5 pt-4">
          <div className="min-w-0 flex-1 basis-[300px]">
            <div className="flex items-center gap-1 text-xs text-muted">
              <Link to="/" className="hover:text-fg">
                Projects
              </Link>
              <Icon name="chevron" className="size-3 text-faint" />
              <Link to={`/projects/${s.projectId}`} className="truncate hover:text-fg">
                {projectQ.data?.project.name ?? `Project #${s.projectId}`}
              </Link>
            </div>
            <div className="mt-1 flex flex-wrap items-center gap-2.5">
              <span className="grid h-8 min-w-8 place-items-center rounded-lg bg-sunken px-2 font-mono text-[14px] font-semibold text-muted">{s.number}</span>
              <h1 className="text-[24px] font-semibold tracking-[-0.02em]">{s.title}</h1>
              <SectionStatusChip status={drafting ? 'drafting' : s.status} />
            </div>
            <div className="mt-1 flex flex-wrap items-center gap-x-3 gap-y-1 text-[13px] text-muted">
              <FillModeTag mode={s.fillMode} />
              <span className="text-faint">·</span>
              <span>{d.config.content}</span>
              <span className="text-faint">·</span>
              <Mono className="text-xs">v{s.version}</Mono>
              <span className="text-xs">updated {relTime(s.updatedAt)}</span>
            </div>
          </div>
          <div className="flex flex-wrap items-center gap-2">
            <Button icon="refresh" loading={reanalyze.isPending} disabled={drafting} onClick={() => reanalyze.mutate()}>
              {drafting ? 'Drafting…' : 'Re-analyze section'}
            </Button>
            <Button
              variant="teal"
              icon="check"
              loading={approveSection.isPending}
              disabled={s.status === 'approved' || drafting}
              onClick={() => {
                if (s.readinessPct < 100 && !confirm(`Readiness is ${s.readinessPct}%. Approve the section anyway?`)) return
                approveSection.mutate()
              }}
            >
              {s.status === 'approved' ? 'Approved' : 'Approve section'}
            </Button>
          </div>
        </div>
        <div className="mt-4 flex flex-wrap items-center gap-x-6 gap-y-2 border-t border-line bg-sunken/40 px-5 py-3.5">
          <div className="min-w-[280px] flex-1">
            <ReadinessBar b={b} pct={s.readinessPct} size="lg" live={drafting} />
          </div>
          <ReadinessLegend />
          {openQ.length > 0 && (
            <a href="#questions" className="inline-flex items-center gap-1.5 rounded-full bg-amber-soft px-2.5 py-1 text-xs font-medium text-amber hover:opacity-90">
              <Icon name="question" className="size-3.5" />
              {openQ.length} open question{openQ.length > 1 ? 's' : ''}
            </a>
          )}
        </div>
        <ErrorBox error={reanalyze.error || approveSection.error} className="mx-5 mb-4" />
        {notice && (
          <div className="mx-5 mb-4 flex items-start gap-2 rounded-lg border border-amber/30 bg-amber-soft px-3 py-2 text-[13px] text-amber">
            <Icon name="info" className="mt-0.5 size-4" />
            {notice}
          </div>
        )}
      </Card>

      <div className="grid grid-cols-1 items-start gap-5 lg:grid-cols-[minmax(0,7fr)_minmax(0,5fr)]">
        {/* ---------- Left ---------- */}
        <div className="space-y-5">
          <ContentCard d={d} onSaved={refresh} drafting={drafting} playbook={playbook} playbookLoading={playbookQ.isLoading} />
          <QuestionsCard d={d} onChanged={refresh} />
          <ChecklistCard d={d} onChanged={refresh} decisionItems={playbook?.decisionItems ?? []} />
        </div>

        {/* ---------- Right ---------- */}
        <div className="space-y-5">
          <OwnerCard d={d} onChanged={refresh} />
          <ChatCard d={d} onChanged={refresh} />
          <MaterialsCard d={d} onChanged={refresh} />
        </div>
      </div>
    </div>
  )
}

// ---------------------------------------------------------------- Content

function ContentCard({
  d,
  onSaved,
  drafting,
  playbook,
  playbookLoading,
}: {
  d: SectionDetail
  onSaved: () => Promise<void>
  drafting: boolean
  playbook: Playbook | null
  playbookLoading: boolean
}) {
  const { persona } = usePersona()
  const [params] = useSearchParams()
  const [tab, setTab] = useState<'content' | 'playbook'>(params.get('view') === 'playbook' ? 'playbook' : 'content')
  const [editing, setEditing] = useState(false)
  const [text, setText] = useState(d.section.content)

  const save = useMutation({
    mutationFn: () => api.saveContent(d.section.id, text, persona.name),
    onSuccess: async () => {
      await onSaved()
      setEditing(false)
    },
  })

  return (
    <Card>
      <CardHeader
        title={
          <span className="inline-flex items-center gap-0.5 rounded-lg bg-sunken p-0.5 text-[12.5px]">
            {(
              [
                ['content', 'Content'],
                ['playbook', 'Playbook'],
              ] as const
            ).map(([k, label]) => (
              <button
                key={k}
                onClick={() => setTab(k)}
                disabled={editing}
                className={cx(
                  'inline-flex cursor-pointer items-center gap-1.5 rounded-md px-2.5 py-1 font-medium transition disabled:cursor-not-allowed',
                  tab === k ? 'bg-surface text-fg shadow-card' : 'text-muted hover:text-fg',
                )}
              >
                <Icon name={k === 'content' ? 'file' : 'book'} className="size-3.5" />
                {label}
                {k === 'playbook' && playbook && <span className="font-mono text-[10.5px] text-faint">v{playbook.version}</span>}
              </button>
            ))}
          </span>
        }
        sub={
          tab === 'playbook'
            ? 'How the agent approaches this section and who it routes questions to'
            : editing
              ? 'Markdown · saving creates a new version'
              : `Version ${d.section.version}`
        }
        right={
          tab === 'playbook' ? (
            <Link to={`/knowledge?tab=playbooks&key=${encodeURIComponent(d.section.configKey)}`} className="inline-flex h-7 items-center gap-1 rounded-lg px-2.5 text-[12.5px] font-medium text-muted hover:bg-sunken hover:text-fg">
              Open in Knowledge <Icon name="arrow" className="size-3.5" />
            </Link>
          ) : editing ? (
            <div className="flex gap-2">
              <Button size="sm" variant="ghost" onClick={() => setEditing(false)} disabled={save.isPending}>
                Cancel
              </Button>
              <Button size="sm" variant="primary" icon="check" loading={save.isPending} onClick={() => save.mutate()} disabled={text === d.section.content}>
                Save
              </Button>
            </div>
          ) : (
            <Button
              size="sm"
              icon="edit"
              disabled={drafting}
              onClick={() => {
                setText(d.section.content)
                setEditing(true)
              }}
            >
              Edit
            </Button>
          )
        }
      />
      <div className="px-5 py-4">
        <ErrorBox error={save.error} className="mb-3" />
        {tab === 'playbook' ? (
          playbookLoading ? (
            <div className="space-y-2.5">
              <Skeleton className="h-24 w-full" />
              <Skeleton className="h-4 w-4/5" />
              <Skeleton className="h-4 w-3/5" />
            </div>
          ) : playbook ? (
            <div className="space-y-5">
              <RoutingSummary pb={playbook} checklist={d.config.checklist} />
              <div className="border-t border-line pt-4">
                <PlaybookBody pb={playbook} />
              </div>
            </div>
          ) : (
            <Empty icon="book" title="No playbook for this section">
              The agent drafts it from the section configuration only. Write one in Knowledge → Playbooks.
            </Empty>
          )
        ) : editing ? (
          <textarea
            className={cx(inputCls, 'min-h-[420px] resize-y font-mono text-[12.5px] leading-[1.6]')}
            value={text}
            onChange={(e) => setText(e.target.value)}
            autoFocus
          />
        ) : drafting && !d.section.content ? (
          <div className="space-y-2.5">
            <Skeleton className="h-5 w-2/5" />
            <Skeleton className="h-4 w-full" />
            <Skeleton className="h-4 w-11/12" />
            <Skeleton className="h-4 w-4/5" />
            <div className="pt-1 text-xs text-violet">The agent is drafting this section…</div>
          </div>
        ) : d.section.content.trim() ? (
          <div className={cx('md transition-opacity', drafting && 'opacity-60')}>
            <Markdown remarkPlugins={[remarkGfm]}>{d.section.content}</Markdown>
          </div>
        ) : (
          <Empty icon="sparkle" title="No draft yet">
            Run the analysis on the project board, press “Re-analyze section”, or write the content yourself with Edit.
          </Empty>
        )}
      </div>
    </Card>
  )
}

// ---------------------------------------------------------------- Questions

/** Questions without an assignee go to the section owner (Playbooks/README.md). */
const assigneeOf = (q: SectionQuestion, d: SectionDetail) => q.assigneeExpertId ?? d.section.ownerExpertId ?? null

function QuestionsCard({ d, onChanged }: { d: SectionDetail; onChanged: () => Promise<void> }) {
  const { persona } = usePersona()
  const [mineOnly, setMineOnly] = useState(false)
  const [showAnswered, setShowAnswered] = useState(false)
  const isMine = (q: SectionQuestion) => persona.expertId != null && assigneeOf(q, d) === persona.expertId
  const allOpen = d.section.questions.filter((q) => q.status === 'open')
  const mineCount = allOpen.filter(isMine).length
  const open = (mineOnly ? allOpen.filter(isMine) : allOpen).sort((x, y) => Number(isMine(y)) - Number(isMine(x)))
  const answered = d.section.questions.filter((q) => q.status !== 'open')
  if (d.section.questions.length === 0) return null

  return (
    <Card id="questions" className={cx('scroll-mt-20', allOpen.length > 0 && 'border-amber/40')}>
      <CardHeader
        title={
          <span className="flex items-center gap-2">
            Questions for the experts
            {allOpen.length > 0 && <span className="rounded-full bg-amber-soft px-2 py-px font-mono text-[11.5px] text-amber">{allOpen.length} open</span>}
          </span>
        }
        icon="question"
        sub="Each answer becomes an expert source and raises readiness"
        right={
          persona.expertId != null && allOpen.length > 0 ? (
            <label className={cx('flex cursor-pointer items-center gap-1.5 rounded-lg px-2 py-1 text-[12.5px] transition', mineOnly ? 'bg-violet-soft text-violet' : 'text-muted hover:bg-sunken')}>
              <input type="checkbox" checked={mineOnly} onChange={(e) => setMineOnly(e.target.checked)} className="accent-[var(--violet)]" />
              Assigned to me
              <span className="font-mono text-[11px]">{mineCount}</span>
            </label>
          ) : undefined
        }
      />
      <div className="divide-y divide-line">
        {allOpen.length === 0 && <div className="px-4 py-3 text-[13px] text-muted">All questions answered.</div>}
        {allOpen.length > 0 && open.length === 0 && (
          <div className="px-4 py-3 text-[13px] text-muted">No open questions are assigned to {persona.name}.</div>
        )}
        {open.map((q) => (
          <QuestionRow key={q.id} q={q} d={d} mine={isMine(q)} onChanged={onChanged} />
        ))}
      </div>
      {answered.length > 0 && (
        <div className="border-t border-line px-4 py-2.5">
          <button className="flex cursor-pointer items-center gap-1 text-xs font-medium text-muted hover:text-fg" onClick={() => setShowAnswered((x) => !x)}>
            <Icon name="chevron" className={cx('size-3.5 transition', showAnswered && 'rotate-90')} />
            {answered.length} answered
          </button>
          {showAnswered && (
            <ul className="mt-2 space-y-2">
              {answered.map((q) => (
                <li key={q.id} className="fade-in rounded-lg bg-sunken/60 px-3 py-2 text-[13px]">
                  <div className="text-muted">{q.text}</div>
                  <div className="mt-0.5 flex gap-1.5">
                    <Icon name="check" className="mt-0.5 size-3.5 text-teal" />
                    <span>{q.answer}</span>
                  </div>
                </li>
              ))}
            </ul>
          )}
        </div>
      )}
    </Card>
  )
}

function QuestionRow({ q, d, mine, onChanged }: { q: SectionQuestion; d: SectionDetail; mine: boolean; onChanged: () => Promise<void> }) {
  const { persona, expertById } = usePersona()
  const [answer, setAnswer] = useState('')
  const item = q.itemKey ? d.section.items.find((i) => i.key === q.itemKey) : undefined
  const assigneeId = assigneeOf(q, d)
  const assignee = expertById(assigneeId)
  const byOwner = q.assigneeExpertId == null
  const m = useMutation({
    mutationFn: () => api.answerQuestion(d.section.id, q.id, answer.trim(), persona.name),
    onSuccess: async () => {
      setAnswer('')
      await onChanged()
    },
  })
  return (
    <div className={cx('relative px-4 py-3 transition-colors', mine && 'bg-violet-soft/35')}>
      {mine && <span className="absolute inset-y-0 left-0 w-[3px] bg-violet" />}
      <div className="flex items-start gap-2.5">
        <div className="mt-0.5 grid size-6 shrink-0 place-items-center rounded-full bg-amber-soft text-amber">
          <Icon name="question" className="size-3.5" />
        </div>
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
                <span className={cx('font-medium', mine ? 'text-violet' : 'text-fg/80')}>
                  {mine ? 'You' : (assignee?.name ?? `Expert #${assigneeId}`)}
                </span>
                <span className="truncate text-faint">{byOwner ? '· section owner' : q.assigneeReason ? `· ${q.assigneeReason}` : ''}</span>
              </span>
            )}
          </div>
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
        </div>
      </div>
    </div>
  )
}

// ---------------------------------------------------------------- Checklist

function ChecklistCard({ d, onChanged, decisionItems }: { d: SectionDetail; onChanged: () => Promise<void>; decisionItems: string[] }) {
  const decisions = new Set(decisionItems)
  const { persona } = usePersona()
  const [busyKey, setBusyKey] = useState<string | null>(null)
  const [err, setErr] = useState<unknown>(null)
  const approve = async (key: string) => {
    setBusyKey(key)
    setErr(null)
    try {
      await api.approveItem(d.section.id, key, persona.name)
      await onChanged()
    } catch (e) {
      setErr(e)
    } finally {
      setBusyKey(null)
    }
  }
  const items = d.section.items

  return (
    <Card>
      <CardHeader title="Checklist" icon="tasks" sub={`${items.length} items · weight drives readiness`} />
      <ErrorBox error={err} className="mx-4 mt-3" />
      {items.length === 0 ? (
        <Empty title="No checklist items" />
      ) : (
        <ul className="divide-y divide-line">
          {items.map((i) => (
            <li key={i.key} className={cx('flex gap-3 px-4 py-3 transition-colors', i.state === 'missing' && 'bg-amber-soft/25')}>
              <div className="pt-px">
                <ItemStateChip state={i.state} />
              </div>
              <div className="min-w-0 flex-1">
                <div className="flex items-start gap-2">
                  <span className="flex flex-1 flex-wrap items-center gap-x-2 gap-y-1 text-[13.5px] font-medium">
                    {i.text}
                    {decisions.has(i.key) && <DecisionBadge />}
                  </span>
                  <span className="font-mono text-[11px] text-faint" title="Weight">
                    ×{i.weight}
                  </span>
                </div>
                {i.note && <div className="mt-0.5 text-[12.5px] text-muted">{i.note}</div>}
                <SourceList sources={i.sources} className="mt-1.5" />
              </div>
              {i.state === 'drafted' && (
                <div className="pt-px">
                  <Button size="sm" variant="secondary" icon="check" loading={busyKey === i.key} disabled={!!busyKey} onClick={() => approve(i.key)}>
                    Approve
                  </Button>
                </div>
              )}
            </li>
          ))}
        </ul>
      )}
    </Card>
  )
}

// ---------------------------------------------------------------- Owner

function OwnerCard({ d, onChanged }: { d: SectionDetail; onChanged: () => Promise<void> }) {
  const { experts } = usePersona()
  const owner = d.owner
  const assign = useMutation({ mutationFn: (expertId: number) => api.assign(d.section.id, expertId), onSuccess: onChanged })
  const sorted = useMemo(() => {
    const role = d.config.ownerRole
    return [...experts].sort((a, b) => Number(b.role === role) - Number(a.role === role) || a.name.localeCompare(b.name))
  }, [experts, d.config.ownerRole])

  return (
    <Card>
      <CardHeader title="Owner" icon="user" sub={`Role ${humanize(d.config.ownerRole || 'any')}`} />
      <div className="space-y-3 p-4">
        {owner ? (
          <div className="flex items-start gap-3">
            <Avatar name={owner.name} tone="teal" className="size-10 text-[13px]" />
            <div className="min-w-0 flex-1">
              <div className="font-semibold">{owner.name}</div>
              <div className="text-[12.5px] text-muted">
                {owner.roleTitle || humanize(owner.role)} · {owner.team} · {owner.location}
              </div>
              <div className="mt-1.5 flex items-center gap-2 text-[11.5px] text-muted">
                <span>Allocation</span>
                <div className="h-1.5 w-24 overflow-hidden rounded-full bg-track">
                  <div className={cx('h-full rounded-full', owner.allocationPct > 80 ? 'bg-amber' : 'bg-teal')} style={{ width: `${owner.allocationPct}%` }} />
                </div>
                <Mono>{owner.allocationPct}%</Mono>
                {owner.availableFrom && <span>· free from {formatDate(owner.availableFrom)}</span>}
              </div>
            </div>
          </div>
        ) : (
          <div className="flex items-center gap-2 rounded-lg bg-amber-soft px-3 py-2 text-[13px] text-amber">
            <Icon name="user" />
            No owner assigned yet.
          </div>
        )}
        {d.section.ownerReason && (
          <div className="rounded-lg bg-sunken/70 px-3 py-2 text-[12.5px] text-muted">
            <span className="font-medium text-fg/80">Why: </span>
            {d.section.ownerReason}
          </div>
        )}
        {d.backups.length > 0 && (
          <div>
            <div className="mb-1 text-[11px] font-medium uppercase tracking-[0.06em] text-faint">Backups</div>
            <div className="flex flex-wrap gap-1.5">
              {d.backups.map((b) => (
                <button
                  key={b.id}
                  onClick={() => assign.mutate(b.id)}
                  disabled={assign.isPending}
                  title={`Make ${b.name} the owner`}
                  className="inline-flex cursor-pointer items-center gap-1.5 rounded-full border border-line bg-surface py-0.5 pl-0.5 pr-2.5 text-[12.5px] transition hover:border-line-strong hover:bg-sunken"
                >
                  <Avatar name={b.name} className="size-5 text-[9px]" />
                  {b.name}
                </button>
              ))}
            </div>
          </div>
        )}
        <div className="flex items-center gap-2">
          <select
            className={cx(inputCls, 'h-9 py-0')}
            value={d.section.ownerExpertId ?? ''}
            disabled={assign.isPending}
            onChange={(e) => e.target.value && assign.mutate(Number(e.target.value))}
          >
            <option value="">Reassign to…</option>
            {sorted.map((e) => (
              <option key={e.id} value={e.id}>
                {e.name} — {e.roleTitle || e.role}
                {e.role === d.config.ownerRole ? ' ★' : ''}
              </option>
            ))}
          </select>
          {assign.isPending && <span className="text-xs text-muted">Saving…</span>}
        </div>
        <ErrorBox error={assign.error} />
      </div>
    </Card>
  )
}

// ---------------------------------------------------------------- Chat

type Entry = { type: 'msg'; m: ChatMessage; at: string } | { type: 'patch'; p: SectionPatch; at: string }

const suggestions = [
  'Fill the missing checklist items from the uploaded materials',
  'Which RFP passages back this section?',
  'Tighten the wording and keep it under one page',
]

function ChatCard({ d, onChanged }: { d: SectionDetail; onChanged: () => Promise<void> }) {
  const { persona } = usePersona()
  const [text, setText] = useState('')
  const [pending, setPending] = useState<string | null>(null)
  const [elapsed, setElapsed] = useState(0)
  const [patchBusy, setPatchBusy] = useState<{ id: number; kind: 'accept' | 'reject' } | null>(null)
  const [patchErr, setPatchErr] = useState<{ id: number; e: unknown } | null>(null)
  const box = useRef<HTMLDivElement>(null)

  const chat = useMutation({
    mutationFn: (message: string) => api.chat(d.section.id, message, persona.name),
    onMutate: (message) => {
      setPending(message)
      setText('')
    },
    onSuccess: async () => {
      await onChanged()
    },
    onError: (_e, message) => setText(message),
    onSettled: () => setPending(null),
  })

  useEffect(() => {
    if (!chat.isPending) return
    const start = Date.now()
    setElapsed(0)
    const t = setInterval(() => setElapsed(Math.floor((Date.now() - start) / 1000)), 500)
    return () => clearInterval(t)
  }, [chat.isPending])

  const patchById = useMemo(() => new Map(d.patches.map((p) => [p.id, p])), [d.patches])
  const timeline = useMemo(() => {
    const referenced = new Set(d.messages.map((m) => m.patchId).filter((x): x is number => x != null))
    const entries: Entry[] = d.messages.map((m) => ({ type: 'msg', m, at: m.createdAt }))
    for (const p of d.patches) if (!referenced.has(p.id)) entries.push({ type: 'patch', p, at: p.createdAt })
    return entries.sort((a, b) => a.at.localeCompare(b.at))
  }, [d.messages, d.patches])

  useLayoutEffect(() => {
    const el = box.current
    if (el) el.scrollTop = el.scrollHeight
  }, [timeline.length, pending])

  const decide = async (p: SectionPatch, kind: 'accept' | 'reject') => {
    setPatchBusy({ id: p.id, kind })
    setPatchErr(null)
    try {
      if (kind === 'accept') await api.acceptPatch(p.id, persona.name)
      else await api.rejectPatch(p.id, persona.name)
      await onChanged()
    } catch (e) {
      setPatchErr({ id: p.id, e })
    } finally {
      setPatchBusy(null)
    }
  }

  const renderPatch = (p: SectionPatch) => (
    <PatchCard
      key={`p${p.id}`}
      patch={p}
      section={d.section}
      busy={patchBusy?.id === p.id ? patchBusy.kind : null}
      error={patchErr?.id === p.id ? patchErr.e : null}
      onAccept={() => decide(p, 'accept')}
      onReject={() => decide(p, 'reject')}
    />
  )

  const proposedCount = d.patches.filter((p) => p.status === 'proposed').length
  const send = () => text.trim() && !chat.isPending && chat.mutate(text.trim())

  return (
    <Card className="flex flex-col">
      <CardHeader
        title={
          <span className="flex items-center gap-2">
            Assistant
            {proposedCount > 0 && <span className="rounded-full bg-violet-soft px-2 py-px font-mono text-[11.5px] text-violet">{proposedCount} to review</span>}
          </span>
        }
        icon="sparkle"
        sub="Proposes patches with sources — nothing changes until you accept"
      />
      <div ref={box} className="scroll-thin max-h-[min(560px,60vh)] min-h-[220px] space-y-3 overflow-y-auto px-4 py-4">
        {timeline.length === 0 && !pending && (
          <div className="flex flex-col items-center gap-3 py-6 text-center">
            <div className="grid size-10 place-items-center rounded-full bg-violet-soft text-violet">
              <Icon name="sparkle" className="size-5" />
            </div>
            <div className="text-[13px] text-muted">Ask the assistant to draft, fix or source this section.</div>
            <div className="flex flex-col gap-1.5">
              {suggestions.map((s) => (
                <button
                  key={s}
                  onClick={() => chat.mutate(s)}
                  className="cursor-pointer rounded-full border border-line bg-surface px-3 py-1 text-[12.5px] text-fg/85 transition hover:border-violet/50 hover:bg-violet-soft/50"
                >
                  {s}
                </button>
              ))}
            </div>
          </div>
        )}
        {timeline.map((e) =>
          e.type === 'patch' ? (
            renderPatch(e.p)
          ) : (
            <div key={`m${e.m.id}`} className="space-y-2">
              <Bubble m={e.m} />
              {e.m.patchId != null && patchById.get(e.m.patchId) && renderPatch(patchById.get(e.m.patchId)!)}
            </div>
          ),
        )}
        {pending && (
          <>
            <Bubble m={{ id: -1, sectionId: d.section.id, role: 'user', author: persona.name, content: pending, patchId: null, createdAt: new Date().toISOString() }} />
            <div className="fade-in flex items-center gap-2.5">
              <div className="grid size-7 place-items-center rounded-full bg-violet-soft text-violet">
                <Icon name="sparkle" className="size-3.5" />
              </div>
              <div className="flex items-center gap-2 rounded-2xl rounded-tl-sm border border-violet/30 bg-violet-soft/50 px-3.5 py-2 text-[13px] text-violet">
                <span className="flex gap-0.5 text-base leading-none">
                  <span className="thinking-dot">•</span>
                  <span className="thinking-dot">•</span>
                  <span className="thinking-dot">•</span>
                </span>
                {elapsed < 8 ? 'Thinking' : elapsed < 20 ? 'Reading the RFP and knowledge base' : 'Preparing a patch'}
                <Mono className="text-[11px] text-violet/70">{elapsed}s</Mono>
              </div>
            </div>
          </>
        )}
      </div>
      <div className="border-t border-line p-3">
        <ErrorBox error={chat.error} className="mb-2" />
        <div className="flex items-end gap-2">
          <textarea
            rows={2}
            className={cx(inputCls, 'resize-none')}
            placeholder="Ask the assistant… (Enter to send, Shift+Enter for a new line)"
            value={text}
            disabled={chat.isPending}
            onChange={(e) => setText(e.target.value)}
            onKeyDown={(e) => {
              if (e.key === 'Enter' && !e.shiftKey) {
                e.preventDefault()
                send()
              }
            }}
          />
          <Button variant="violet" icon="send" className="h-[58px]" onClick={send} disabled={!text.trim()} loading={chat.isPending}>
            Send
          </Button>
        </div>
      </div>
    </Card>
  )
}

function Bubble({ m }: { m: ChatMessage }) {
  const mine = m.role === 'user'
  return (
    <div className={cx('fade-in flex gap-2.5', mine && 'flex-row-reverse')}>
      {mine ? (
        <Avatar name={m.author || 'You'} />
      ) : (
        <div className="grid size-7 shrink-0 place-items-center rounded-full bg-violet-soft text-violet">
          <Icon name="sparkle" className="size-3.5" />
        </div>
      )}
      <div className={cx('min-w-0 max-w-[85%]', mine && 'text-right')}>
        <div className="mb-0.5 text-[11px] text-faint">
          {mine ? m.author : 'Assistant'} · {relTime(m.createdAt)}
        </div>
        <div
          className={cx(
            'inline-block rounded-2xl px-3.5 py-2 text-left text-[13px]',
            mine ? 'rounded-tr-sm bg-ink text-ink-fg' : 'rounded-tl-sm border border-line bg-sunken/70',
          )}
        >
          {mine ? (
            <span className="whitespace-pre-wrap">{m.content}</span>
          ) : (
            <div className="md text-[13px]">
              <Markdown remarkPlugins={[remarkGfm]}>{m.content}</Markdown>
            </div>
          )}
        </div>
      </div>
    </div>
  )
}

// ---------------------------------------------------------------- Materials

function MaterialsCard({ d, onChanged }: { d: SectionDetail; onChanged: () => Promise<void> }) {
  const { persona } = usePersona()
  const [busy, setBusy] = useState(false)
  const [err, setErr] = useState<unknown>(null)
  const del = useMutation({ mutationFn: (fileId: number) => api.deleteFile(d.section.projectId, fileId), onSuccess: onChanged })

  const onFiles = async (files: File[]) => {
    setBusy(true)
    setErr(null)
    try {
      for (const f of files) await api.uploadMaterial(d.section.id, f, persona.name)
      await onChanged()
    } catch (e) {
      setErr(e)
    } finally {
      setBusy(false)
    }
  }

  return (
    <Card>
      <CardHeader title="Section materials" icon="upload" sub="Past plans, CVs, price sheets — used by Re-analyze and the assistant" />
      <div className="space-y-2 p-4">
        <FileDrop compact onFiles={onFiles} busy={busy} label="Drop material for this section" hint="PDF, DOCX, XLSX, CSV, TXT or MD" />
        <ErrorBox error={err || del.error} />
        {d.materials.length === 0 ? (
          <div className="px-1 text-[12.5px] text-faint">No materials yet.</div>
        ) : (
          <FileList files={d.materials} onDelete={(f) => del.mutate(f.id)} deletingId={del.isPending ? del.variables : null} />
        )}
      </div>
    </Card>
  )
}
