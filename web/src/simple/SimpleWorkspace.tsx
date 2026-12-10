import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useMemo, useRef, useState } from 'react'
import { Link, useParams } from 'react-router-dom'
import { api } from '../api/client'
import { getSectionScore, scoreSection } from '../api/score'
import type { Section, SectionPatch } from '../api/types'
import { workspaceApi } from '../api/workspace'
import { Button, ErrorBox, Icon, inputCls, Skeleton } from '../components/ui'
import { MarkdownDiff } from '../components/workspace/MarkdownDiff'
import { cx } from '../lib'
import { usePersona } from '../persona'
import { computeHighlightSummary, findingKindLabel, PROPOSAL_LANGUAGES } from './highlights'
import { SimpleDocument } from './SimpleDocument'
import { SimpleQuestions } from './SimpleQuestions'

const tbdCount = (content: string) => (content.match(/\[TBD\b/gi) ?? []).length

export function SimpleWorkspace() {
  const { projectId: rawId } = useParams()
  const projectId = Number(rawId)
  const qc = useQueryClient()
  const { persona, setPersona, experts, expertById } = usePersona()
  const rfpInputRef = useRef<HTMLInputElement>(null)

  const [selectedId, setSelectedId] = useState<number | null>(null)
  const [editing, setEditing] = useState(false)
  const [draftText, setDraftText] = useState('')
  const [highlightEnabled, setHighlightEnabled] = useState(true)
  const [focusedQuestionId, setFocusedQuestionId] = useState<string | null>(null)
  const [showPatchDiff, setShowPatchDiff] = useState(false)
  const [showIssuesList, setShowIssuesList] = useState(true)

  const projectQ = useQuery({
    queryKey: ['simple-project', projectId],
    queryFn: () => api.project(projectId),
    enabled: Number.isFinite(projectId),
    refetchInterval: (q) => {
      const data = q.state.data
      if (!data) return false
      if (data.project.status === 'analyzing') return 2500
      if (data.sections.some((s) => s.status === 'drafting' || s.agentState === 'working' || s.agentState === 'queued')) return 2500
      return false
    },
  })

  const includedSections = useMemo(
    () => (projectQ.data?.sections ?? []).filter((s) => s.included !== false),
    [projectQ.data?.sections],
  )

  const activeSectionId = useMemo(() => {
    if (selectedId && includedSections.some((s) => s.id === selectedId)) return selectedId
    return includedSections[0]?.id ?? null
  }, [selectedId, includedSections])

  const sectionQ = useQuery({
    queryKey: ['simple-section', activeSectionId],
    queryFn: () => api.section(activeSectionId!),
    enabled: activeSectionId != null,
    refetchInterval: (q) => {
      const s = q.state.data?.section
      if (!s) return false
      if (projectQ.data?.project.status === 'analyzing' || s.status === 'drafting' || s.agentState === 'working' || s.agentState === 'queued') {
        return 2500
      }
      return false
    },
  })

  const annQ = useQuery({
    queryKey: ['simple-annotations', activeSectionId, sectionQ.data?.section.version],
    queryFn: () => workspaceApi.annotations(activeSectionId!),
    enabled: activeSectionId != null && !!sectionQ.data?.section.content,
  })

  const scoreQ = useQuery({
    queryKey: ['simple-score', activeSectionId, sectionQ.data?.section.version],
    queryFn: () => getSectionScore(activeSectionId!),
    enabled: activeSectionId != null && !!sectionQ.data?.section.content,
    refetchInterval: (q) => (q.state.data?.running ? 2500 : false),
  })

  const isAnalyzing = projectQ.data?.project.status === 'analyzing'

  const eventsQ = useQuery({
    queryKey: ['simple-events', projectId],
    queryFn: () => api.events(projectId, 0),
    enabled: Number.isFinite(projectId) && isAnalyzing,
    refetchInterval: isAnalyzing ? 2500 : false,
  })

  const selectSection = (id: number) => {
    setSelectedId(id)
    setEditing(false)
    setFocusedQuestionId(null)
    setShowPatchDiff(false)
  }

  const refreshAll = async () => {
    await Promise.all([
      qc.invalidateQueries({ queryKey: ['simple-project', projectId] }),
      activeSectionId != null ? qc.invalidateQueries({ queryKey: ['simple-section', activeSectionId] }) : Promise.resolve(),
      activeSectionId != null ? qc.invalidateQueries({ queryKey: ['simple-annotations', activeSectionId] }) : Promise.resolve(),
      activeSectionId != null ? qc.invalidateQueries({ queryKey: ['simple-score', activeSectionId] }) : Promise.resolve(),
    ])
  }

  const saveContent = useMutation({
    mutationFn: (content: string) => api.saveContent(activeSectionId!, content, persona.name, true),
    onSuccess: async () => {
      setEditing(false)
      await refreshAll()
    },
  })

  const setLanguage = useMutation({
    mutationFn: (language: string | null) => api.setProjectLanguage(projectId, language),
    onSuccess: () => void qc.invalidateQueries({ queryKey: ['simple-project', projectId] }),
  })

  const assignExpert = useMutation({
    mutationFn: (expertId: number) => api.assign(activeSectionId!, expertId),
    onSuccess: () => void refreshAll(),
  })

  const regenerateSection = useMutation({
    mutationFn: () => api.analyzeSection(activeSectionId!),
    onSuccess: () => void refreshAll(),
  })

  const regenerateAll = useMutation({
    mutationFn: () => api.analyzeProject(projectId),
    onSuccess: () => void refreshAll(),
  })

  const triggerScore = useMutation({
    mutationFn: () => scoreSection(activeSectionId!, persona.name),
    onSuccess: () => void qc.invalidateQueries({ queryKey: ['simple-score', activeSectionId] }),
  })

  const acceptPatch = useMutation({
    mutationFn: (patchId: number) => api.acceptPatch(patchId, persona.name),
    onSuccess: () => void refreshAll(),
  })

  const rejectPatch = useMutation({
    mutationFn: (patchId: number) => api.rejectPatch(patchId, persona.name),
    onSuccess: () => void refreshAll(),
  })

  const uploadRfp = useMutation({
    mutationFn: (file: File) => api.uploadRfp(projectId, file, persona.name),
    onSuccess: () => void qc.invalidateQueries({ queryKey: ['simple-project', projectId] }),
  })

  const deleteRfp = useMutation({
    mutationFn: (fileId: number) => api.deleteFile(projectId, fileId),
    onSuccess: () => void qc.invalidateQueries({ queryKey: ['simple-project', projectId] }),
  })

  const detail = sectionQ.data
  const section = detail?.section
  const findings = useMemo(() => scoreQ.data?.latest?.findings ?? [], [scoreQ.data?.latest?.findings])
  const proposedPatch: SectionPatch | undefined = useMemo(
    () => detail?.patches.find((p) => p.status === 'proposed'),
    [detail?.patches],
  )
  const highlightSummary = useMemo(
    () => (section ? computeHighlightSummary(section.content, annQ.data ?? null, findings) : null),
    [section, annQ.data, findings],
  )

  if (projectQ.isLoading) {
    return (
      <div className="space-y-4 py-6">
        <Skeleton className="h-10 w-1/3" />
        <Skeleton className="h-[540px] w-full" />
      </div>
    )
  }

  if (projectQ.error || !projectQ.data) {
    return (
      <div className="mx-auto max-w-xl space-y-4 py-10">
        <ErrorBox error={projectQ.error ?? new Error('Project not found.')} />
        <Link to="/simple" className="text-sm text-teal-strong underline">
          ← Back to proposals
        </Link>
      </div>
    )
  }

  const { project, files } = projectQ.data
  const rfpFiles = files.filter((f) => f.kind === 'rfp')
  const latestEvent = eventsQ.data?.[eventsQ.data.length - 1]
  const owner = section ? expertById(section.ownerExpertId) ?? detail?.owner ?? null : null
  const canEdit = !!owner && persona.expertId === owner.id
  const switchToOwner = owner ? () => setPersona({ name: owner.name, expertId: owner.id }) : undefined
  const sectionDrafting = section?.status === 'drafting' || (isAnalyzing && !section?.content)

  const totalIssuesForBanner =
    (highlightSummary?.unanchoredFindings.length ?? 0) + (highlightSummary?.missingGhosts.length ?? 0)

  return (
    <div className="space-y-4">
      <div className="flex flex-wrap items-center justify-between gap-3 rounded-2xl border border-line bg-surface px-4 py-3 shadow-card">
        <div className="min-w-0">
          <div className="flex items-center gap-2.5">
            <h1 className="truncate text-[17px] font-semibold tracking-[-0.01em]">{project.name}</h1>
            <span className="hidden text-[13px] text-muted sm:inline">· {project.customer}</span>
          </div>
          {isAnalyzing && (
            <div className="mt-1 flex items-center gap-2 text-[12px] text-violet">
              <span className="size-2 shrink-0 animate-pulse rounded-full bg-violet" />
              <span className="truncate">{latestEvent?.message ?? 'AI is drafting sections from the uploaded documents…'}</span>
            </div>
          )}
          {project.error && <div className="mt-1 text-[12px] text-red">{project.error}</div>}
        </div>

        <div className="flex flex-wrap items-center gap-2">
          <label className="inline-flex items-center gap-1.5 text-[12px] text-muted">
            <span>Proposal language:</span>
            <select
              aria-label="Proposal language"
              value={project.language ?? ''}
              disabled={isAnalyzing || setLanguage.isPending}
              onChange={(e) => setLanguage.mutate(e.target.value || null)}
              className="h-8 cursor-pointer rounded-lg border border-line bg-sunken/70 px-2 text-[12.5px] font-medium text-fg focus:border-teal"
            >
              <option value="">Auto (from RFP)</option>
              {PROPOSAL_LANGUAGES.map((l) => (
                <option key={l.value} value={l.value}>
                  {l.label}
                </option>
              ))}
            </select>
          </label>
          <Button
            size="sm"
            icon="sparkle"
            disabled={isAnalyzing || regenerateAll.isPending || rfpFiles.length === 0}
            loading={isAnalyzing || regenerateAll.isPending}
            onClick={() => regenerateAll.mutate()}
          >
            {isAnalyzing ? 'Generating…' : 'Regenerate all'}
          </Button>
          <a
            href={api.exportDocxUrl(project.id)}
            className="inline-flex h-8 items-center gap-1.5 rounded-lg border border-line bg-surface px-3 text-[12.5px] font-medium text-fg shadow-card transition hover:border-line-strong hover:bg-sunken/60"
          >
            <Icon name="download" className="size-3.5" />
            Export DOCX
          </a>
        </div>
      </div>

      <ErrorBox error={regenerateAll.error || uploadRfp.error || deleteRfp.error || setLanguage.error} />

      <div className="grid items-start gap-4 lg:grid-cols-[260px_minmax(0,1fr)_330px]">
        <aside className="space-y-4">
          <div className="overflow-hidden rounded-2xl border border-line bg-surface shadow-card">
            <div className="border-b border-line px-3.5 py-2.5 text-[12px] font-semibold uppercase tracking-[0.04em] text-muted">
              Sections ({includedSections.length})
            </div>
            <nav className="divide-y divide-line">
              {includedSections.map((s) => (
                <SectionNavItem
                  key={s.id}
                  section={s}
                  expertName={expertById(s.ownerExpertId)?.name ?? null}
                  isMine={s.ownerExpertId != null && persona.expertId === s.ownerExpertId}
                  active={s.id === activeSectionId}
                  onClick={() => selectSection(s.id)}
                />
              ))}
            </nav>
          </div>

          <div className="rounded-2xl border border-line bg-surface p-3.5 shadow-card">
            <div className="mb-2 flex items-center justify-between gap-2">
              <span className="text-[12px] font-semibold uppercase tracking-[0.04em] text-muted">Source files ({rfpFiles.length})</span>
              <button
                type="button"
                onClick={() => rfpInputRef.current?.click()}
                disabled={uploadRfp.isPending}
                className="cursor-pointer text-[12px] font-medium text-teal-strong hover:underline disabled:opacity-50"
              >
                {uploadRfp.isPending ? 'Uploading…' : '+ Add'}
              </button>
              <input
                ref={rfpInputRef}
                type="file"
                className="hidden"
                accept=".pdf,.docx,.xlsx,.xlsm,.csv,.txt,.md"
                onChange={(e) => {
                  const f = e.target.files?.[0]
                  if (f) uploadRfp.mutate(f)
                  e.target.value = ''
                }}
              />
            </div>
            {rfpFiles.length === 0 ? (
              <p className="text-[12px] text-muted">No source documents uploaded yet.</p>
            ) : (
              <ul className="space-y-1.5">
                {rfpFiles.map((f) => (
                  <li key={f.id} className="group flex items-center justify-between gap-2 text-[12.5px]">
                    <span className="flex min-w-0 items-center gap-1.5 text-fg">
                      <Icon name="file" className="size-3.5 shrink-0 text-muted" />
                      <span className="truncate" title={f.fileName}>
                        {f.fileName}
                      </span>
                    </span>
                    <button
                      type="button"
                      onClick={() => deleteRfp.mutate(f.id)}
                      className="cursor-pointer rounded px-1 text-[11px] text-faint opacity-0 transition hover:text-red group-hover:opacity-100"
                      title="Delete file"
                    >
                      ✕
                    </button>
                  </li>
                ))}
              </ul>
            )}
          </div>
        </aside>

        <section className="min-w-0 rounded-2xl border border-line bg-surface shadow-card">
          {!section ? (
            <div className="p-8 text-center text-sm text-muted">Select a section on the left.</div>
          ) : (
            <>
              <div className="flex flex-wrap items-center justify-between gap-3 border-b border-line px-5 py-3.5">
                <div className="min-w-0 space-y-1">
                  <div className="flex flex-wrap items-center gap-2">
                    <h2 className="text-[16px] font-semibold text-fg">
                      {section.number && section.number !== '–' ? `${section.number} ` : ''}
                      {section.title}
                    </h2>
                    {scoreQ.data?.latest?.overall != null && (
                      <span
                        title="AI quality score against RFP evaluation criteria"
                        className={cx(
                          'rounded-full px-2 py-0.5 font-mono text-[11.5px] font-semibold',
                          scoreQ.data.latest.overall >= 75
                            ? 'bg-teal-soft text-teal-strong'
                            : scoreQ.data.latest.overall >= 50
                              ? 'bg-yellow-100 text-yellow-900 dark:bg-yellow-500/25 dark:text-yellow-200'
                              : 'bg-red-soft text-red',
                        )}
                      >
                        Quality {scoreQ.data.latest.overall} %
                      </span>
                    )}
                    {highlightSummary && highlightSummary.inlineCount > 0 && (
                      <span className="rounded-full bg-yellow-200/80 px-2 py-0.5 text-[11.5px] font-medium text-yellow-950 dark:bg-yellow-500/25 dark:text-yellow-100">
                        {highlightSummary.inlineCount} highlighted
                      </span>
                    )}
                  </div>

                  <div className="flex flex-wrap items-center gap-2 text-[12.5px] text-muted">
                    <span>Expert:</span>
                    <select
                      aria-label="Assigned expert"
                      value={section.ownerExpertId ?? ''}
                      disabled={assignExpert.isPending}
                      onChange={(e) => {
                        const id = Number(e.target.value)
                        if (id) assignExpert.mutate(id)
                      }}
                      className="h-7 cursor-pointer rounded-md border border-line bg-sunken/70 px-2 text-[12.5px] font-medium text-fg focus:border-teal"
                    >
                      <option value="">— unassigned —</option>
                      {experts.map((ex) => (
                        <option key={ex.id} value={ex.id}>
                          {ex.name} ({ex.roleTitle || ex.role})
                        </option>
                      ))}
                    </select>
                    {owner && !canEdit && (
                      <>
                        <span className="rounded-full bg-sunken px-2 py-0.5 text-[11px] font-medium text-muted">
                          Read-only
                        </span>
                        <button
                          type="button"
                          onClick={switchToOwner}
                          className="cursor-pointer text-[11.5px] font-medium text-teal-strong hover:underline"
                        >
                          Switch to {owner.name} to edit
                        </button>
                      </>
                    )}
                    {!owner && (
                      <span className="rounded-full bg-amber-soft px-2 py-0.5 text-[11px] font-medium text-amber">
                        Assign an expert to edit
                      </span>
                    )}
                  </div>
                </div>

                <div className="flex flex-wrap items-center gap-2">
                  {!(editing && canEdit) && (
                    <>
                      <label className="inline-flex cursor-pointer items-center gap-1.5 rounded-lg border border-line px-2.5 py-1 text-[12px] text-muted hover:text-fg">
                        <input
                          type="checkbox"
                          checked={highlightEnabled}
                          onChange={(e) => setHighlightEnabled(e.target.checked)}
                          className="accent-yellow-500"
                        />
                        Highlights
                      </label>
                      <Button
                        size="sm"
                        variant="ghost"
                        disabled={sectionDrafting || !section.content || scoreQ.data?.running || triggerScore.isPending}
                        loading={scoreQ.data?.running || triggerScore.isPending}
                        onClick={() => triggerScore.mutate()}
                        title="Score quality of this section"
                      >
                        Score
                      </Button>
                      <Button
                        size="sm"
                        variant="ghost"
                        icon="sparkle"
                        disabled={!canEdit || sectionDrafting || regenerateSection.isPending}
                        loading={regenerateSection.isPending}
                        title={canEdit ? 'Regenerate this section' : `Only ${owner?.name ?? 'the assigned expert'} can regenerate this section`}
                        onClick={() => regenerateSection.mutate()}
                      >
                        Regenerate
                      </Button>
                      <Button
                        size="sm"
                        variant="secondary"
                        icon="edit"
                        disabled={!canEdit || sectionDrafting}
                        title={canEdit ? 'Edit full section markdown' : `Only ${owner?.name ?? 'the assigned expert'} can edit this section`}
                        onClick={() => {
                          setDraftText(section.content)
                          setEditing(true)
                        }}
                      >
                        Edit markdown
                      </Button>
                    </>
                  )}
                  {editing && canEdit && (
                    <>
                      <Button size="sm" variant="ghost" disabled={saveContent.isPending} onClick={() => setEditing(false)}>
                        Cancel
                      </Button>
                      <Button
                        size="sm"
                        variant="primary"
                        icon="check"
                        loading={saveContent.isPending}
                        disabled={draftText === section.content}
                        onClick={() => saveContent.mutate(draftText)}
                      >
                        Save as {persona.name}
                      </Button>
                    </>
                  )}
                </div>
              </div>

              <div className="space-y-4 p-5">
                <ErrorBox error={saveContent.error || assignExpert.error || regenerateSection.error || acceptPatch.error || rejectPatch.error} />

                {proposedPatch && !editing && (
                  <div className="rounded-xl border border-violet/40 bg-violet-soft/50 p-3.5 text-[13px]">
                    <div className="flex flex-wrap items-center justify-between gap-2">
                      <div>
                        <span className="font-semibold text-violet">AI proposed an update:</span>{' '}
                        <span className="text-fg">{proposedPatch.summary}</span>
                      </div>
                      <div className="flex items-center gap-2">
                        {proposedPatch.newContent && (
                          <button
                            type="button"
                            onClick={() => setShowPatchDiff((v) => !v)}
                            className="cursor-pointer text-[12px] font-medium text-violet underline"
                          >
                            {showPatchDiff ? 'Hide diff' : 'Show diff'}
                          </button>
                        )}
                        <Button
                          size="sm"
                          variant="ghost"
                          disabled={!canEdit || rejectPatch.isPending || acceptPatch.isPending}
                          title={canEdit ? 'Dismiss proposal' : `Only ${owner?.name ?? 'the assigned expert'} can decide`}
                          onClick={() => rejectPatch.mutate(proposedPatch.id)}
                        >
                          Dismiss
                        </Button>
                        <Button
                          size="sm"
                          variant="primary"
                          disabled={!canEdit}
                          loading={acceptPatch.isPending}
                          title={canEdit ? 'Accept proposal' : `Only ${owner?.name ?? 'the assigned expert'} can decide`}
                          onClick={() => acceptPatch.mutate(proposedPatch.id)}
                        >
                          Accept
                        </Button>
                      </div>
                    </div>
                    {showPatchDiff && proposedPatch.newContent && (
                      <div className="mt-3 max-h-72 overflow-y-auto rounded-lg border border-line bg-surface p-3 text-[12.5px]">
                        <MarkdownDiff before={section.content} after={proposedPatch.newContent} onlyChanged />
                      </div>
                    )}
                  </div>
                )}

                {!editing && highlightEnabled && highlightSummary && totalIssuesForBanner > 0 && (
                  <div className="rounded-xl border border-yellow-300 bg-yellow-50/80 px-4 py-3 text-[12.5px] text-yellow-950 dark:border-yellow-500/40 dark:bg-yellow-500/10 dark:text-yellow-100">
                    <button
                      type="button"
                      onClick={() => setShowIssuesList((v) => !v)}
                      className="flex w-full cursor-pointer items-center justify-between gap-2 text-left font-semibold"
                    >
                      <span>Missing or weak points in this section ({totalIssuesForBanner})</span>
                      <Icon name="chevron" className={cx('size-3.5 transition-transform', showIssuesList ? '-rotate-90' : 'rotate-90')} />
                    </button>
                    {showIssuesList && (
                      <ul className="mt-2 space-y-1.5">
                        {highlightSummary.missingGhosts.map((g) => (
                          <li key={g.key} className="flex items-start justify-between gap-2">
                            <span>• Missing: {g.text}</span>
                            {g.questionId && (
                              <button
                                type="button"
                                onClick={() => setFocusedQuestionId(g.questionId)}
                                className="shrink-0 cursor-pointer font-semibold underline"
                              >
                                Question →
                              </button>
                            )}
                          </li>
                        ))}
                        {highlightSummary.unanchoredFindings.map((f, idx) => (
                          <li key={idx}>
                            • <strong>{findingKindLabel(f.kind)}:</strong> {f.text}
                          </li>
                        ))}
                      </ul>
                    )}
                  </div>
                )}

                {editing && canEdit ? (
                  <div className="space-y-2">
                    <p className="text-[12px] text-muted">
                      Editing full section markdown as <strong>{persona.name}</strong>.
                    </p>
                    <textarea
                      value={draftText}
                      onChange={(e) => setDraftText(e.target.value)}
                      className={cx(inputCls, 'min-h-[520px] resize-y font-mono text-[13px] leading-relaxed')}
                      autoFocus
                    />
                  </div>
                ) : sectionDrafting && !section.content ? (
                  <div className="space-y-3 py-6">
                    <Skeleton className="h-5 w-1/3" />
                    <Skeleton className="h-4 w-full" />
                    <Skeleton className="h-4 w-5/6" />
                    <Skeleton className="h-4 w-4/5" />
                    <p className="pt-2 text-[12.5px] text-violet">AI is drafting this section…</p>
                  </div>
                ) : !section.content.trim() ? (
                  <div className="rounded-xl border border-dashed border-line py-12 text-center">
                    <p className="text-[14px] font-medium text-fg">This section has no content yet.</p>
                    <p className="mt-1 text-[12.5px] text-muted">Run generation or write it manually via “Edit markdown”.</p>
                  </div>
                ) : (
                  <SimpleDocument
                    content={section.content}
                    ann={annQ.data ?? null}
                    findings={findings}
                    highlightEnabled={highlightEnabled}
                    canEdit={canEdit}
                    ownerName={owner?.name ?? null}
                    onSwitchToOwner={switchToOwner}
                    saving={saveContent.isPending}
                    onSaveContent={async (newContent) => {
                      await saveContent.mutateAsync(newContent)
                    }}
                    onSelectQuestion={(qid) => setFocusedQuestionId(qid)}
                  />
                )}
              </div>
            </>
          )}
        </section>

        <aside className="rounded-2xl border border-line bg-surface p-4 shadow-card">
          {section ? (
            <SimpleQuestions
              section={section}
              materials={detail?.materials ?? []}
              author={persona.name}
              activeExpertId={persona.expertId}
              canEditSection={canEdit}
              ownerName={owner?.name ?? null}
              expertNameById={(id) => expertById(id)?.name ?? null}
              focusedQuestionId={focusedQuestionId}
              onChanged={refreshAll}
            />
          ) : (
            <p className="text-[12.5px] text-muted">Select a section to see its questions.</p>
          )}
        </aside>
      </div>
    </div>
  )
}

function SectionNavItem({
  section,
  expertName,
  isMine,
  active,
  onClick,
}: {
  section: Section
  expertName: string | null
  isMine: boolean
  active: boolean
  onClick: () => void
}) {
  const openQ = section.questions.filter((q) => q.status === 'open').length
  const tbds = tbdCount(section.content)
  const drafting = section.status === 'drafting'

  return (
    <button
      type="button"
      onClick={onClick}
      className={cx(
        'flex w-full cursor-pointer items-start justify-between gap-2 px-3.5 py-2.5 text-left transition',
        active ? 'bg-sunken/90 text-fg' : 'text-fg hover:bg-sunken/40',
      )}
    >
      <div className="min-w-0">
        <div className={cx('truncate text-[13px]', active ? 'font-semibold' : 'font-medium')}>
          {section.number && section.number !== '–' ? `${section.number} ` : ''}
          {section.title}
        </div>
        <div className="mt-0.5 flex items-center gap-1.5 truncate text-[11.5px] text-muted">
          <span className="truncate">{expertName ?? 'Unassigned'}</span>
          {isMine && (
            <span className="shrink-0 rounded bg-teal-soft px-1.5 py-0.2 text-[10px] font-semibold text-teal-strong">
              You
            </span>
          )}
        </div>
      </div>

      <div className="flex shrink-0 items-center gap-1 pt-0.5">
        {drafting ? (
          <span className="size-2 animate-pulse rounded-full bg-violet" title="Drafting" />
        ) : tbds > 0 || openQ > 0 ? (
          <>
            {tbds > 0 && (
              <span
                title={`${tbds}× [TBD]`}
                className="rounded-full bg-yellow-200 px-1.5 py-0.5 font-mono text-[10px] font-semibold text-yellow-950 dark:bg-yellow-500/30 dark:text-yellow-100"
              >
                {tbds}
              </span>
            )}
            {openQ > 0 && (
              <span
                title={`${openQ} open questions`}
                className="rounded-full bg-sunken px-1.5 py-0.5 font-mono text-[10px] font-medium text-muted"
              >
                ?{openQ}
              </span>
            )}
          </>
        ) : section.content ? (
          <span className="size-2 rounded-full bg-teal" title="No obvious gaps" />
        ) : null}
      </div>
    </button>
  )
}
