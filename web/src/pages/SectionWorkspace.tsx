import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useMemo, useState } from 'react'
import { useNavigate, useParams, useSearchParams } from 'react-router-dom'
import { api } from '../api/client'
import type { SectionDetail } from '../api/types'
import type { Expectation, ReviewRequest } from '../api/workspace'
import { agentBusy, AgentStrip, AnswerProposalsCard, QuestionsCard, usePatchDecision } from '../components/AnswerReview'
import { PatchCard } from '../components/PatchCard'
import { usePlaybook } from '../components/Playbook'
import { Card, Empty, ErrorBox, Icon, ReadinessBar, ReadinessLegend, Skeleton } from '../components/ui'
import { aiTotal, deriveStep, expertScores, expertTotal, flashTo, questionsFor, trendDelta } from '../components/workspace/common'
import { ChangesView, type SinceMode } from '../components/workspace/ChangesView'
import { ContentView } from '../components/workspace/ContentView'
import { CriteriaScore } from '../components/workspace/CriteriaScore'
import { ExpectationTiles } from '../components/workspace/ExpectationTiles'
import { createFixtureSource, fixtureExperts } from '../components/workspace/fixture'
import { WorkspaceHeader } from '../components/workspace/Header'
import { OnlyYouKnow } from '../components/workspace/OnlyYouKnow'
import { ChatCard, ChecklistCard, MaterialsCard, OwnerCard, SecondaryTabs, type SecondaryTab } from '../components/workspace/Secondary'
import { SinceStrip } from '../components/workspace/SinceStrip'
import { EPOCH, realSource } from '../components/workspace/source'
import { breakdown, errorText } from '../lib'
import { usePersona } from '../persona'

export default function SectionWorkspace() {
  const id = Number(useParams().id)
  const qc = useQueryClient()
  const navigate = useNavigate()
  const [params] = useSearchParams()
  const { persona, expertById } = usePersona()
  // DEV ONLY: ?fixture=1 renders every panel from contract-shaped sample data (components/workspace/fixture.ts)
  const fixture = import.meta.env.DEV && params.get('fixture') === '1'
  const src = useMemo(() => (fixture ? createFixtureSource(id) : realSource), [fixture, id])
  const pre = fixture ? 'fx' : 'ws'
  const sectionKey = fixture ? ['fx', 'section', id] : ['section', id]
  const view = params.get('view') === 'changes' ? 'changes' : 'main'
  const [kickedAt, setKickedAt] = useState(0)
  const [notice, setNotice] = useState<string | null>(null)
  const [sinceMode, setSinceMode] = useState<SinceMode>('visit')
  const [dayAgo, setDayAgo] = useState(() => new Date(Date.now() - 86400_000).toISOString())
  const [tab, setTab] = useState<SecondaryTab | null>((params.get('tab') as SecondaryTab | null) ?? null)
  const [focusPara, setFocusPara] = useState<{ index: number; nonce: number } | null>(null)
  const [focusQ, setFocusQ] = useState<{ id: string; nonce: number } | null>(null)
  const [prefill, setPrefill] = useState<{ text: string; nonce: number } | null>(null)
  const [localScores, setLocalScores] = useState<Record<string, number | null>>({})

  const q = useQuery({
    queryKey: sectionKey,
    queryFn: () => src.section(id),
    enabled: Number.isFinite(id),
    refetchInterval: (query) => {
      if (fixture) return false
      const d = query.state.data as SectionDetail | undefined
      if (d && agentBusy(d.section)) return 1500
      if (d?.section.status === 'drafting' || (d?.section.status === 'pending' && Date.now() - kickedAt < 120_000)) return 2000
      if (Date.now() - kickedAt < 20_000) return 1500
      return 5000
    },
  })
  const d = q.data
  const playbookQ = usePlaybook(d?.section.configKey)
  const projectQ = useQuery({ queryKey: [pre, 'project', d?.section.projectId], queryFn: () => src.project(d!.section.projectId), enabled: !!d, staleTime: 30_000 })

  // ---- new backends (W1/W2): every query answers null when its route is missing → the panel hides
  const expectationsQ = useQuery({
    queryKey: [pre, 'expectations', id, d?.section.updatedAt],
    queryFn: () => src.expectations(id),
    enabled: !!d,
    placeholderData: keepPreviousData,
    retry: false,
  })
  const reviewQ = useQuery({
    queryKey: [pre, 'review', id],
    queryFn: async () => {
      const r = await src.review(id)
      return r === undefined ? { available: false as const, review: null } : { available: true as const, review: r }
    },
    enabled: Number.isFinite(id),
    retry: false,
  })
  const visitQ = useQuery({
    queryKey: [pre, 'visit', id, persona.name],
    // POST /visit once per page open; this browser session keeps the first previousVisitAt per section and viewer,
    // so a reload does not empty the "since your last visit" strip
    queryFn: async () => {
      const r = await src.visit(id, persona.name)
      if (!r || src.fixture) return r
      const key = `noclue.visit.${id}.${persona.name}`
      try {
        const kept = sessionStorage.getItem(key)
        if (kept != null) return { previousVisitAt: kept || null }
        sessionStorage.setItem(key, r.previousVisitAt ?? '')
      } catch {
        /* storage blocked */
      }
      return r
    },
    enabled: Number.isFinite(id),
    staleTime: Infinity,
    gcTime: Infinity,
    refetchOnWindowFocus: false,
    retry: false,
  })
  const mode: SinceMode = view === 'changes' ? sinceMode : 'visit'
  const previousVisit = visitQ.data?.previousVisitAt ?? null
  const since = mode === 'visit' ? (previousVisit ?? EPOCH) : mode === 'day' ? dayAgo : EPOCH
  const changesQ = useQuery({
    queryKey: [pre, 'changes', id, since, d?.section.version],
    queryFn: () => src.changes(id, { since, viewer: persona.name }),
    enabled: !!d && visitQ.isFetched,
    placeholderData: keepPreviousData,
    retry: false,
  })

  const refresh = async () => {
    await qc.invalidateQueries({ queryKey: sectionKey })
    if (fixture) {
      qc.invalidateQueries({ queryKey: ['fx'] })
      return
    }
    if (d) qc.invalidateQueries({ queryKey: ['project', d.section.projectId] })
    qc.invalidateQueries({ queryKey: ['tasks'] })
    qc.invalidateQueries({ queryKey: ['ws', 'review', id] })
    qc.invalidateQueries({ queryKey: ['ws', 'expectations', id] })
  }

  const reanalyze = useMutation({
    mutationFn: () => api.analyzeSection(id),
    onSuccess: (r) => {
      setNotice(r && r.started === false ? `Not started: ${r.reason ?? 'an analysis is already running'}` : null)
      setKickedAt(Date.now())
      refresh()
    },
  })
  const reviewAnswers = useMutation({
    mutationFn: () => api.reviewAnswers(id),
    onSuccess: () => {
      setKickedAt(Date.now())
      refresh()
    },
  })

  const exp = expectationsQ.data ?? null
  const criteria = exp?.criteria ?? []
  const reviewAvailable = reviewQ.data?.available === true
  const scores = expertScores(criteria, reviewQ.data?.review, localScores)
  const score = useMutation({
    // clicking your current score again clears it (score: null)
    mutationFn: ({ cid, n }: { cid: string; n: number | null }) => {
      const all: Record<string, number | null> = { ...scores, [cid]: n }
      const req: ReviewRequest = { author: persona.name, scores: Object.entries(all).map(([criterionId, s]) => ({ criterionId, score: s })) }
      return src.putReview(id, req)
    },
    onMutate: ({ cid, n }) => setLocalScores((s) => ({ ...s, [cid]: n })),
    onSuccess: (r) => qc.setQueryData([pre, 'review', id], { available: true, review: r }),
    onError: (_e, { cid }) =>
      setLocalScores((s) => {
        const { [cid]: _drop, ...rest } = s
        return rest
      }),
  })

  const myQuestions = useMemo(() => (d ? questionsFor(d, persona) : []), [d, persona])
  const questionRank = useMemo(() => new Map(myQuestions.map((x, i) => [x.id, i])), [myQuestions])

  if (q.isLoading)
    return (
      <div className="space-y-4">
        <Skeleton className="h-[170px]" />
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
  const drafting = s.status === 'drafting' || reanalyze.isPending
  const changes = changesQ.data ?? null
  const gates = exp?.gates ?? null
  const step = deriveStep(d, drafting, exp ? gates : null, criteria, scores)
  const expert = criteria.length ? expertTotal(criteria, scores) : null
  const proposed = d.patches.filter((p) => p.status === 'proposed')
  const openAll = s.questions.filter((x) => x.status === 'open').length
  const expertName = (eid: number | null | undefined) => expertById(eid)?.name ?? (fixture ? fixtureExperts.find((e) => e.id === eid)?.name : undefined) ?? (eid != null ? `Expert #${eid}` : undefined)

  const href = (patch: Record<string, string | null>) => {
    const p = new URLSearchParams(params)
    for (const [k, v] of Object.entries(patch)) {
      if (v == null) p.delete(k)
      else p.set(k, v)
    }
    const qs = p.toString()
    return `/sections/${id}${qs ? `?${qs}` : ''}`
  }
  const activeTab: SecondaryTab = tab ?? (proposed.length ? 'proposals' : openAll ? 'questions' : 'assistant')
  const openTab = (t: SecondaryTab) => {
    setTab(t)
    setTimeout(() => flashTo('secondary', 'none'), 30)
  }

  const onExpectation = (e: Expectation) => {
    if (e.paragraph != null) return setFocusPara({ index: e.paragraph, nonce: Date.now() })
    if (e.questionId && questionRank.has(e.questionId)) return setFocusQ({ id: e.questionId, nonce: Date.now() })
    switch (e.action) {
      case 'answer':
        return openTab('questions')
      case 'upload':
        return openTab('materials')
      case 'decide':
        return openTab('checklist')
      case 'kb':
        return navigate('/knowledge')
      case 'ai':
        setPrefill({ text: `Close this gap in the section: ${e.text}`, nonce: Date.now() })
        return openTab('assistant')
    }
  }

  if (view === 'changes')
    return (
      <ChangesView
        d={d}
        changes={changes}
        loading={changesQ.isLoading || visitQ.isLoading}
        mode={sinceMode}
        onMode={(m) => {
          if (m === 'day') setDayAgo(new Date(Date.now() - 86400_000).toISOString())
          setSinceMode(m)
        }}
        backHref={href({ view: null })}
        onChanged={refresh}
      />
    )

  return (
    <div className="space-y-4">
      {fixture && (
        <div className="flex items-center gap-2 rounded-lg border border-amber/40 bg-amber-soft px-3 py-2 text-[12.5px] text-amber">
          <Icon name="info" className="size-4" />
          Dev fixture — fictional sample data in the shape of the workspace contract; answers and scores stay in this tab.
        </div>
      )}
      <WorkspaceHeader
        d={d}
        src={src}
        projectName={projectQ.data?.name}
        deadline={projectQ.data?.deadline}
        step={step}
        drafting={drafting}
        ai={aiTotal(criteria, changes)}
        aiSoon={!!exp}
        aiDelta={trendDelta(changes)}
        expert={expert}
        gates={gates}
        reviewAvailable={reviewAvailable}
        onChanged={async () => {
          await refresh()
          qc.invalidateQueries({ queryKey: [pre, 'review', id] })
        }}
        onReanalyze={() => reanalyze.mutate()}
        reanalyzing={reanalyze.isPending}
      >
        {!exp && (
          <div className="flex flex-wrap items-center gap-x-6 gap-y-2 border-t border-line bg-sunken/40 px-5 py-3 last:rounded-b-xl">
            <div className="min-w-[240px] flex-1">
              <ReadinessBar b={breakdown(s.items)} pct={s.readinessPct} size="md" live={drafting || agentBusy(s)} />
            </div>
            <ReadinessLegend />
          </div>
        )}
        <AgentStrip d={d} onReview={() => reviewAnswers.mutate()} reviewing={reviewAnswers.isPending} />
        <ErrorBox error={reanalyze.error || reviewAnswers.error} className="mx-5 mb-4" />
        {notice && (
          <div className="mx-5 mb-4 flex items-start gap-2 rounded-lg border border-amber/30 bg-amber-soft px-3 py-2 text-[13px] text-amber">
            <Icon name="info" className="mt-0.5 size-4" />
            {notice}
          </div>
        )}
      </WorkspaceHeader>

      {changes && <SinceStrip changes={changes} firstVisit={visitQ.data != null && previousVisit == null} changesHref={href({ view: 'changes' })} />}

      <div className="grid grid-cols-1 items-start gap-5 lg:grid-cols-[minmax(0,7fr)_minmax(0,5fr)]">
        <div className="min-w-0 space-y-5">
          <ContentView
            key={s.id}
            d={d}
            drafting={drafting}
            onSaved={refresh}
            playbook={playbookQ.data ?? null}
            playbookLoading={playbookQ.isLoading}
            changes={changes}
            expectations={exp?.expectations ?? null}
            questionRank={questionRank}
            focus={focusPara}
          />
          <SecondaryTabs
            tab={activeTab}
            onTab={setTab}
            tabs={[
              { key: 'proposals', label: 'Proposals', icon: 'sparkle', badge: proposed.length, tone: 'violet' },
              { key: 'questions', label: 'All questions', icon: 'question', badge: openAll, tone: 'amber' },
              { key: 'assistant', label: 'Assistant', icon: 'chat' },
              { key: 'checklist', label: 'Checklist', icon: 'tasks', badge: s.items.filter((i) => i.state === 'missing').length, tone: 'amber' },
              { key: 'materials', label: 'Materials', icon: 'upload', badge: d.materials.length },
              { key: 'owner', label: 'Owner', icon: 'user' },
            ]}
          >
            {activeTab === 'proposals' && <ProposalsPanel d={d} onChanged={refresh} />}
            {activeTab === 'questions' &&
              (s.questions.length ? (
                <QuestionsCard d={d} onChanged={refresh} onReview={() => reviewAnswers.mutate()} reviewing={reviewAnswers.isPending} />
              ) : (
                <Card>
                  <Empty icon="question" title="No questions in this section" />
                </Card>
              ))}
            {activeTab === 'assistant' && <ChatCard d={d} onChanged={refresh} prefill={prefill} />}
            {activeTab === 'checklist' && <ChecklistCard d={d} onChanged={refresh} decisionItems={playbookQ.data?.decisionItems ?? []} />}
            {activeTab === 'materials' && <MaterialsCard d={d} onChanged={refresh} />}
            {activeTab === 'owner' && <OwnerCard d={d} onChanged={refresh} />}
          </SecondaryTabs>
        </div>

        <div className="order-first min-w-0 space-y-5 lg:order-none">
          <OnlyYouKnow
            d={d}
            src={src}
            questions={myQuestions}
            proposals={proposed.length}
            onChanged={refresh}
            onOpenProposals={() => openTab('proposals')}
            focus={focusQ}
            expertName={expertName}
          />
          {exp && <ExpectationTiles items={exp.expectations} onOpen={onExpectation} />}
          <CriteriaScore criteria={criteria} scores={scores} onScore={(cid, n) => score.mutate({ cid, n: scores[cid] === n ? null : n })} busy={score.isPending ? (score.variables?.cid ?? null) : null} error={score.error} editable={reviewAvailable} />
        </div>
      </div>
    </div>
  )
}

/** Every proposed change in one place (assistant and answer proposals), plus the history of answer proposals. */
function ProposalsPanel({ d, onChanged }: { d: SectionDetail; onChanged: () => Promise<void> }) {
  const { busy, err, decide } = usePatchDecision(onChanged)
  const fromAssistant = d.patches.filter((p) => p.status === 'proposed' && p.origin !== 'answers').sort((a, b) => b.id - a.id)
  const hasAnswerCard = d.patches.some((p) => p.origin === 'answers') || agentBusy(d.section)
  if (!fromAssistant.length && !hasAnswerCard)
    return (
      <Card>
        <Empty icon="sparkle" title="No proposals waiting">
          Changes the AI proposes from answers or the assistant show up here; nothing changes until you accept.
        </Empty>
      </Card>
    )
  return (
    <div className="space-y-4">
      {fromAssistant.length > 0 && (
        <Card className="space-y-3 p-4">
          {fromAssistant.map((p) => (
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
        </Card>
      )}
      <AnswerProposalsCard d={d} onChanged={onChanged} />
    </div>
  )
}
