import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useMemo, useState } from 'react'
import { Link, useNavigate, useParams } from 'react-router-dom'
import { api } from '../api/client'
import { outlineApi } from '../api/outline'
import type { ProjectDetail, Section } from '../api/types'
import { FileDrop, FileList } from '../components/FileDrop'
import { OutlinePanel } from '../components/OutlinePanel'
import { TracePanel, useAgentEvents } from '../components/TracePanel'
import {
  Avatar,
  Button,
  Card,
  CardHeader,
  Chip,
  Empty,
  ErrorBox,
  FillModeTag,
  Icon,
  Mono,
  ProjectStatusChip,
  ReadinessBar,
  ReadinessLegend,
  SectionStatusChip,
  Skeleton,
} from '../components/ui'
import { breakdown, cx, daysLeft, errorText, formatDate, meanBreakdown, relTime } from '../lib'
import { usePersona } from '../persona'

export default function ProjectBoard() {
  const id = Number(useParams().id)
  const qc = useQueryClient()
  const nav = useNavigate()
  const { persona } = usePersona()
  const [kickedAt, setKickedAt] = useState(0)
  const [notice, setNotice] = useState<string | null>(null)

  const q = useQuery({
    queryKey: ['project', id],
    queryFn: () => api.project(id),
    enabled: Number.isFinite(id),
    refetchInterval: (query) => {
      const d = query.state.data as ProjectDetail | undefined
      if (d?.project.status === 'analyzing') return 2000
      if (Date.now() - kickedAt < 15_000) return 1000
      if (d?.sections.some((s) => s.status === 'drafting')) return 2000
      if (d?.sections.some((s) => s.agentState === 'queued' || s.agentState === 'working')) return 2000
      return 15_000
    },
  })

  // same cache entry as the OutlinePanel: the PPTX export appears once a part is delivered as slides
  const outline = useQuery({ queryKey: ['outline', id], queryFn: () => outlineApi.get(id), enabled: Number.isFinite(id) })
  const hasSlides = !!outline.data?.sections.some((s) => s.included && s.outputForm === 'slides')

  const analyzing = q.data?.project.status === 'analyzing'
  const live = analyzing || Date.now() - kickedAt < 15_000 || !!q.data?.sections.some((s) => s.status === 'drafting')
  const trace = useAgentEvents(id, live)

  const analyze = useMutation({
    mutationFn: () => api.analyzeProject(id),
    onSuccess: (r) => {
      setNotice(r && r.started === false ? `Analysis not started: ${r.reason ?? 'it is already running'}` : null)
      setKickedAt(Date.now())
      trace.refresh()
      qc.invalidateQueries({ queryKey: ['project', id] })
    },
  })

  const [uploading, setUploading] = useState(false)
  const [uploadErr, setUploadErr] = useState<unknown>(null)
  const onFiles = async (files: File[]) => {
    setUploading(true)
    setUploadErr(null)
    try {
      for (const f of files) await api.uploadRfp(id, f, persona.name)
    } catch (e) {
      setUploadErr(e)
    } finally {
      setUploading(false)
      qc.invalidateQueries({ queryKey: ['project', id] })
      trace.refresh()
    }
  }

  const delFile = useMutation({
    mutationFn: (fileId: number) => api.deleteFile(id, fileId),
    onSettled: () => qc.invalidateQueries({ queryKey: ['project', id] }),
  })

  const delProject = useMutation({
    mutationFn: () => api.deleteProject(id),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: ['projects'] })
      nav('/')
    },
  })

  const d = q.data
  // Only the parts of this proposal's outline; excluded sections keep their work but are not shown here.
  const sections = useMemo(() => [...(d?.sections ?? [])].filter((s) => s.included !== false).sort((a, b) => a.order - b.order), [d?.sections])
  const overall = useMemo(() => meanBreakdown(sections.map((s) => breakdown(s.items))), [sections])
  const overallPct = sections.length ? Math.round(sections.reduce((a, s) => a + s.readinessPct, 0) / sections.length) : 0

  if (q.isLoading)
    return (
      <div className="space-y-4">
        <Skeleton className="h-[148px]" />
        <div className="grid gap-4 lg:grid-cols-[5fr_7fr]">
          <Skeleton className="h-[360px]" />
          <Skeleton className="h-[360px]" />
        </div>
        <Skeleton className="h-[420px]" />
      </div>
    )
  if (q.error || !d)
    return (
      <Card>
        <Empty icon="error" title="Could not load the project">
          {errorText(q.error) || 'Not found.'}{' '}
          <Link to="/" className="text-violet underline">
            Back to projects
          </Link>
        </Empty>
      </Card>
    )

  const p = d.project
  const dl = daysLeft(p.deadline)
  const approved = sections.filter((s) => s.status === 'approved').length
  const needsExpert = sections.filter((s) => s.status === 'needs_expert').length
  const openQ = sections.reduce((a, s) => a + s.questions.filter((x) => x.status === 'open').length, 0)
  const rfps = d.files.filter((f) => f.kind === 'rfp')

  return (
    <div className="space-y-5">
      {/* ---------- Project header ---------- */}
      <Card className="overflow-hidden">
        <div className="flex flex-wrap items-start gap-4 px-5 pt-4">
          <div className="min-w-0 flex-1 basis-[300px]">
            <Link to="/" className="inline-flex items-center gap-1 text-xs text-muted hover:text-fg">
              <Icon name="back" className="size-3.5" />
              Projects
            </Link>
            <div className="mt-1 flex flex-wrap items-center gap-2.5">
              <h1 className="text-[24px] font-semibold tracking-[-0.02em]">{p.name}</h1>
              <ProjectStatusChip status={p.status} />
            </div>
            <div className="mt-1 flex flex-wrap items-center gap-x-3 gap-y-1 text-[13px] text-muted">
              <span>{p.customer || 'No customer'}</span>
              <span className="text-faint">·</span>
              <span>Owner {p.ownerName || '—'}</span>
              {p.analyzedAt && (
                <>
                  <span className="text-faint">·</span>
                  <span>Analyzed {relTime(p.analyzedAt)}</span>
                </>
              )}
            </div>
          </div>

          <div className="flex flex-wrap items-center gap-4">
            <div className="text-right">
              <div className="flex items-center justify-end gap-1.5 text-xs text-faint">
                <Icon name="calendar" className="size-3.5" />
                Deadline
              </div>
              <div className="text-[15px] font-semibold">{formatDate(p.deadline)}</div>
              {dl !== null && (
                <div className={cx('font-mono text-xs', dl < 0 ? 'text-red' : dl <= 7 ? 'text-amber' : 'text-muted')}>
                  {dl < 0 ? `${-dl} days overdue` : dl === 0 ? 'due today' : `${dl} days left`}
                </div>
              )}
            </div>
            <div className="h-10 w-px bg-line" />
            <div className="flex flex-wrap items-center gap-2">
              <a href={api.exportDocxUrl(id)} className="inline-flex h-9 items-center gap-1.5 rounded-lg border border-line bg-surface px-3.5 text-[13.5px] font-medium shadow-card transition hover:border-line-strong hover:bg-sunken">
                <Icon name="download" />
                Download DOCX
              </a>
              {hasSlides && (
                <a href={api.exportPptxUrl(id)} className="inline-flex h-9 items-center gap-1.5 rounded-lg border border-line bg-surface px-3.5 text-[13.5px] font-medium shadow-card transition hover:border-line-strong hover:bg-sunken">
                  <Icon name="download" />
                  Download PPTX
                </a>
              )}
              <Button
                variant="violet"
                icon={analyzing ? undefined : 'sparkle'}
                loading={analyze.isPending || analyzing}
                onClick={() => {
                  if (p.analyzedAt && !confirm('Re-running the analysis resets all sections and tasks. Continue?')) return
                  if (!p.analyzedAt && p.outlineStatus === 'proposed' && !confirm('The outline is not confirmed yet. Draft the proposed outline anyway?')) return
                  analyze.mutate()
                }}
                title={rfps.length === 0 ? 'Upload the RFP first' : undefined}
              >
                {analyzing ? 'Analyzing…' : p.analyzedAt ? 'Re-analyze' : 'Analyze'}
              </Button>
            </div>
          </div>
        </div>

        <div className="mt-4 grid grid-cols-1 gap-4 border-t border-line bg-sunken/40 px-5 py-4 lg:grid-cols-[1fr_auto]">
          <div>
            <div className="mb-2 flex items-center justify-between">
              <span className="text-xs font-medium uppercase tracking-[0.06em] text-muted">Overall readiness</span>
              <ReadinessLegend />
            </div>
            <ReadinessBar b={overall} pct={overallPct} size="lg" live={live} />
          </div>
          <div className="grid grid-cols-2 gap-2 sm:grid-cols-4 lg:w-[440px]">
            <Stat label="Approved" value={`${approved}/${sections.length}`} tone="teal" />
            <Stat label="Need expert" value={needsExpert} tone="amber" />
            <Stat label="Questions" value={openQ} tone="amber" />
            <Stat label="Items done" value={`${overall.counts.sourced + overall.counts.approved}/${overall.total}`} />
          </div>
        </div>
        {notice && (
          <div className="px-5 pb-4">
            <div className="flex items-start gap-2 rounded-lg border border-amber/30 bg-amber-soft px-3 py-2 text-[13px] text-amber">
              <Icon name="info" className="mt-0.5 size-4" />
              <span className="flex-1">{notice}</span>
              <button className="cursor-pointer text-amber/70 hover:text-amber" onClick={() => setNotice(null)} aria-label="Dismiss">
                <Icon name="x" className="size-3.5" />
              </button>
            </div>
          </div>
        )}
        {(p.status === 'failed' || analyze.error) && (
          <div className="px-5 pb-4">
            <ErrorBox error={analyze.error ?? `Analysis failed: ${p.error ?? 'unknown error'}`} />
          </div>
        )}
      </Card>

      {/* ---------- RFP + trace ---------- */}
      <div className="grid grid-cols-1 gap-5 lg:grid-cols-[minmax(0,5fr)_minmax(0,7fr)]">
        <Card className="flex flex-col">
          <CardHeader title="Customer RFP" icon="file" sub={rfps.length ? `${rfps.length} file${rfps.length > 1 ? 's' : ''} · text extracted` : 'Nothing uploaded yet'} />
          <div className="flex flex-1 flex-col gap-3 p-4">
            <FileDrop onFiles={onFiles} busy={uploading} />
            <ErrorBox error={uploadErr || delFile.error} />
            {rfps.length === 0 ? (
              <p className="px-1 text-[13px] text-muted">The agent reads the RFP, assigns an expert to each section, drafts the content and rates every checklist item.</p>
            ) : (
              <FileList files={rfps} onDelete={(f) => delFile.mutate(f.id)} deletingId={delFile.isPending ? delFile.variables : null} />
            )}
            <div className="mt-auto flex items-center justify-between pt-2">
              <span className="text-xs text-faint">
                Acting as <span className="text-muted">{persona.name}</span>
              </span>
              <Button
                size="sm"
                variant="danger"
                icon="trash"
                loading={delProject.isPending}
                onClick={() => confirm(`Delete project "${p.name}" and everything under it?`) && delProject.mutate()}
              >
                Delete project
              </Button>
            </div>
          </div>
        </Card>

        <TracePanel events={trace.events} fresh={trace.fresh} live={live} error={trace.error} sections={sections} className="h-[400px]" />
      </div>

      {/* ---------- Outline: which parts this proposal has ---------- */}
      <OutlinePanel
        projectId={id}
        hasRfp={rfps.length > 0}
        analyzed={!!p.analyzedAt}
        author={persona.name}
        onChanged={() => {
          qc.invalidateQueries({ queryKey: ['project', id] })
          trace.refresh()
        }}
      />

      {/* ---------- Sections ---------- */}
      <SectionTable sections={sections} live={live} />
    </div>
  )
}

function Stat({ label, value, tone }: { label: string; value: React.ReactNode; tone?: 'teal' | 'amber' }) {
  return (
    <div className="rounded-lg border border-line bg-surface px-3 py-2">
      <div className="truncate text-[11px] text-muted">{label}</div>
      <div className={cx('font-mono text-[17px] font-semibold tabular-nums', tone === 'teal' && 'text-teal-strong', tone === 'amber' && value !== 0 && 'text-amber')}>{value}</div>
    </div>
  )
}

function SectionTable({ sections, live }: { sections: Section[]; live: boolean }) {
  const { expertById } = usePersona()
  const nav = useNavigate()
  return (
    <Card className="overflow-hidden">
      <CardHeader title="Sections" icon="grid" sub="Click a section to open its workspace" right={<ReadinessLegend className="hidden md:flex" />} />
      {sections.length === 0 ? (
        <Empty title="No sections" icon="grid">
          The project has no sections yet.
        </Empty>
      ) : (
        <div className="overflow-x-auto">
          <table className="w-full min-w-[1060px] text-left">
            <thead>
              <tr className="border-b border-line text-[11px] font-medium uppercase tracking-[0.06em] text-faint">
                <th className="w-12 py-2.5 pl-4 font-medium">#</th>
                <th className="py-2.5 font-medium">Section</th>
                <th className="w-[120px] py-2.5 font-medium">Fill mode</th>
                <th className="w-[230px] py-2.5 font-medium">Readiness</th>
                <th className="w-[120px] py-2.5 font-medium">Items</th>
                <th className="w-[230px] py-2.5 font-medium">Owner</th>
                <th className="w-[140px] py-2.5 font-medium">Status</th>
                <th className="w-[60px] py-2.5 pr-4 text-right font-medium">Q</th>
              </tr>
            </thead>
            <tbody>
              {sections.map((s) => {
                const b = breakdown(s.items)
                const owner = expertById(s.ownerExpertId)
                const openQ = s.questions.filter((x) => x.status === 'open').length
                const busyAgent = s.agentState === 'queued' || s.agentState === 'working'
                const helpers = [...new Set(s.questions.map((x) => x.assigneeExpertId).filter((x): x is number => x != null && x !== s.ownerExpertId))]
                return (
                  <tr
                    key={s.id}
                    onClick={() => nav(`/sections/${s.id}`)}
                    className={cx('group cursor-pointer border-b border-line transition last:border-0 hover:bg-sunken/60', (s.status === 'drafting' || busyAgent) && 'bg-violet-soft/30')}
                  >
                    <td className="py-3 pl-4">
                      <Mono className="text-[13px] text-muted">{s.number}</Mono>
                    </td>
                    <td className="py-3 pr-3">
                      <Link to={`/sections/${s.id}`} className="font-medium group-hover:text-violet" onClick={(e) => e.stopPropagation()}>
                        {s.title}
                      </Link>
                    </td>
                    <td className="py-3">
                      <FillModeTag mode={s.fillMode} />
                    </td>
                    <td className="py-3 pr-5">
                      <ReadinessBar b={b} pct={s.readinessPct} size="sm" live={(live && s.status === 'drafting') || busyAgent} />
                    </td>
                    <td className="py-3">
                      <ItemCounts c={b.counts} />
                    </td>
                    <td className="py-3 pr-3">
                      {owner || s.ownerExpertId ? (
                        <div className="flex items-center gap-2">
                          <Avatar name={owner?.name ?? '?'} />
                          <div className="min-w-0">
                            <div className="flex items-center gap-1.5">
                              <span className="truncate text-[13px] font-medium">{owner?.name ?? `Expert #${s.ownerExpertId}`}</span>
                              {helpers.length > 0 && (
                                <span
                                  className="shrink-0 rounded-full bg-violet-soft px-1.5 py-px font-mono text-[11px] font-semibold text-violet"
                                  title={`Also answering questions: ${helpers.map((h) => expertById(h)?.name ?? `Expert #${h}`).join(', ')}`}
                                >
                                  +{helpers.length}
                                </span>
                              )}
                            </div>
                            {s.ownerReason && (
                              <div className="line-clamp-1 text-[11.5px] text-muted" title={s.ownerReason}>
                                {s.ownerReason}
                              </div>
                            )}
                          </div>
                        </div>
                      ) : (
                        <span className="text-[12.5px] text-faint">Not assigned</span>
                      )}
                    </td>
                    <td className="py-3">
                      <div className="flex items-center gap-2">
                        <SectionStatusChip status={s.status} />
                        {(s.agentState === 'queued' || s.agentState === 'working') && (
                          <Chip tone="violet" dot pulse title={s.agentNote ?? 'Agent is reviewing answers'}>
                            Agent
                          </Chip>
                        )}
                      </div>
                    </td>
                    <td className="py-3 pr-4 text-right">
                      {openQ > 0 ? (
                        <span className="inline-flex items-center gap-1 rounded-full bg-amber-soft px-2 py-0.5 font-mono text-[12px] font-semibold text-amber">
                          <Icon name="question" className="size-3.5" />
                          {openQ}
                        </span>
                      ) : (
                        <span className="font-mono text-[12px] text-faint">0</span>
                      )}
                    </td>
                  </tr>
                )
              })}
            </tbody>
          </table>
        </div>
      )}
    </Card>
  )
}

function ItemCounts({ c }: { c: Record<string, number> }) {
  const done = (c.sourced ?? 0) + (c.approved ?? 0)
  return (
    <div className="flex items-center gap-2 font-mono text-[12px] tabular-nums">
      <span className="inline-flex items-center gap-1" title="Sourced or approved">
        <span className="size-2 rounded-sm bg-teal" />
        {done}
      </span>
      <span className="inline-flex items-center gap-1" title="Drafted">
        <span className="seg-drafted size-2 rounded-sm" />
        {c.drafted ?? 0}
      </span>
      <span className="inline-flex items-center gap-1 text-muted" title="Missing">
        <span className="size-2 rounded-sm border border-line-strong bg-track" />
        {c.missing ?? 0}
      </span>
    </div>
  )
}
