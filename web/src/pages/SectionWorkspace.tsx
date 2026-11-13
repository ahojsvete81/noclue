import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useEffect, useMemo, useState } from 'react'
import { useNavigate, useParams, useSearchParams } from 'react-router-dom'
import { api } from '../api/client'
import type { SectionDetail } from '../api/types'
import type { AnnotationsView, Expectation, Gate, ReviewRequest } from '../api/workspace'
import { agentBusy, AgentStrip, AnswerProposalsCard, QuestionsCard, usePatchDecision } from '../components/AnswerReview'
import { PatchCard } from '../components/PatchCard'
import { usePlaybook } from '../components/Playbook'
import { Button, Card, Empty, ErrorBox, Icon, ReadinessBar, ReadinessLegend, Skeleton } from '../components/ui'
import type { PopTarget } from '../components/workspace/ActionPopover'
import { minutesFor, shortQuestion, verbFor } from '../components/workspace/annotate'
import { MarkdownBlock, MarkdownDiff } from '../components/workspace/MarkdownDiff'
import { deriveStep, expertScores, expertTotal, flashTo, questionsFor, trendDelta } from '../components/workspace/common'
import { ChangesView, type SinceMode } from '../components/workspace/ChangesView'
import { ContentView, type OpenRequest } from '../components/workspace/ContentView'
import { CriteriaScore } from '../components/workspace/CriteriaScore'
import { createFixtureSource, fixtureExperts } from '../components/workspace/fixture'
import { WorkspaceHeader } from '../components/workspace/Header'
import { ImproveCard, type StopNotice } from '../components/workspace/ImproveCard'
import { OnlyYouKnow } from '../components/workspace/OnlyYouKnow'
import { ChatCard, ChecklistCard, MaterialsCard, OwnerCard, SecondaryTabs, type SecondaryTab } from '../components/workspace/Secondary'
import { SinceStrip } from '../components/workspace/SinceStrip'
import { EPOCH, realSource } from '../components/workspace/source'
import { StatusPanel, type NextStep } from '../components/workspace/StatusPanel'
import { breakdown, errorText } from '../lib'
import { usePersona } from '../persona'

/** WS-02: the proposal's changed paragraphs as paragraph diffs (tables stay tables); undefined → the whole-text word diff. */
function patchDiff(ann: AnnotationsView | null, patchId: number) {
  const changed = (ann?.paragraphs ?? []).filter((p) => p.proposal?.patchId === patchId)
  const added = (ann?.ghosts ?? []).filter((g) => g.patchId === patchId)
  if (!changed.length && !added.length) return undefined
  return (
    <div className="space-y-2">
      {changed.map((p) => (
        <div key={p.index} className="rounded-md border border-line px-2.5 py-1.5">
          {p.heading && <div className="mb-1 text-[11px] font-semibold text-muted">{p.heading}</div>}
          {p.proposal!.after == null ? <MarkdownBlock text={p.text} tone="removed" /> : <MarkdownDiff before={p.text} after={p.proposal!.after} onlyChanged className="whitespace-pre-wrap break-words text-[13px] leading-[1.6]" />}
        </div>
      ))}
      {added.map((g) => (
        <MarkdownBlock key={g.key} text={g.text} tone="added" />
      ))}
    </div>
  )
}

/** Where in the annotated text a question can be answered in place (a span or a ghost that names it). */
function targetForQuestion(ann: AnnotationsView | null, qid: string): PopTarget | null {
  if (!ann) return null
  for (const p of ann.paragraphs) {
    const sp = p.spans.find((x) => x.questionId === qid)
    if (sp) return { kind: 'spans', para: p.index, ids: [sp.id] }
  }
  const g = ann.ghosts.find((x) => x.questionId === qid)
  return g ? { kind: 'ghost', key: g.key } : null
}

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
  // undefined = automatic: open on Proposals when something waits, else collapsed (WS-04)
  const [tab, setTab] = useState<SecondaryTab | null | undefined>((params.get('tab') as SecondaryTab | null) ?? undefined)
  const [focusPara, setFocusPara] = useState<{ index: number; nonce: number } | null>(null)
  const [focusQ, setFocusQ] = useState<{ id: string; nonce: number } | null>(null)
  const [openReq, setOpenReq] = useState<OpenRequest | null>(null)
  const [prefill, setPrefill] = useState<{ text: string; nonce: number } | null>(null)
  const [localScores, setLocalScores] = useState<Record<string, number | null>>({})
  const [stopNotice, setStopNotice] = useState<StopNotice | null>(null)
  const [dismissedRound, setDismissedRound] = useState<number | null>(null)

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

  // ---- W1/W2 backends: every query answers null when its route is missing → the panel hides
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

  // ---- W5: AI score and Improve with AI; W6: annotations
  const scoreQ = useQuery({
    queryKey: [pre, 'score', id, d?.section.version],
    queryFn: () => src.score(id),
    enabled: !!d,
    placeholderData: keepPreviousData,
    retry: false,
    refetchInterval: (query) => (query.state.data?.running ? 2500 : 20_000),
  })
  const roundsQ = useQuery({
    queryKey: [pre, 'improve', id],
    queryFn: () => src.improveRounds(id),
    enabled: !!d,
    retry: false,
    refetchInterval: (query) => (query.state.data?.[0]?.status === 'running' ? 2000 : false),
  })
  const patchSig = d?.patches.map((p) => `${p.id}${p.status[0]}`).join(',')
  const annQ = useQuery({
    queryKey: [pre, 'annotations', id, d?.section.version, patchSig, scoreQ.data?.latest?.id, d?.section.questions.filter((x) => x.status === 'open').length],
    queryFn: () => src.annotations(id),
    enabled: !!d,
    placeholderData: keepPreviousData,
    retry: false,
    refetchInterval: (query) => (query.state.data && query.state.data.summary.activity.state !== 'idle' ? 3000 : 15_000),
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
    qc.invalidateQueries({ queryKey: ['ws', 'annotations', id] })
    qc.invalidateQueries({ queryKey: ['ws', 'score', id] })
    qc.invalidateQueries({ queryKey: ['ws', 'improve', id] })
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
  const improve = useMutation({
    mutationFn: () => src.improve(id, persona.name),
    onMutate: () => {
      setStopNotice(null)
      setDismissedRound(null)
    },
    onSuccess: (r) => {
      if ('stopped' in r && r.stopped) setStopNotice({ message: r.message, openPoints: r.openPoints, at: Date.now() })
      qc.invalidateQueries({ queryKey: [pre, 'improve', id] })
      qc.invalidateQueries({ queryKey: [pre, 'score', id] })
      qc.invalidateQueries({ queryKey: [pre, 'annotations', id] })
      setTimeout(() => flashTo('improve-card', 'none'), 120)
    },
  })
  const rescore = useMutation({
    mutationFn: () => src.rescore(id, persona.name),
    onSuccess: () => qc.invalidateQueries({ queryKey: [pre, 'score', id] }),
  })

  // a finished round changes the section (questions, the proposed patch): reload once when it ends
  const roundStatus = roundsQ.data?.[0]?.status
  useEffect(() => {
    if (roundStatus && roundStatus !== 'running') refresh()
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [roundStatus])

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

  if (q.isLoading)
    return (
      <div className="space-y-4">
        <Skeleton className="h-[230px]" />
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
  const ann = annQ.data && annQ.data.version === s.version ? annQ.data : (annQ.data ?? null)
  const gates = exp?.gates ?? null
  const step = deriveStep(d, drafting, exp ? gates : null, criteria, scores)
  const expert = criteria.length ? expertTotal(criteria, scores) : null
  const proposed = d.patches.filter((p) => p.status === 'proposed')
  const openAll = s.questions.filter((x) => x.status === 'open').length
  const expertName = (eid: number | null | undefined) => expertById(eid)?.name ?? (fixture ? fixtureExperts.find((e) => e.id === eid)?.name : undefined) ?? (eid != null ? `Expert #${eid}` : undefined)
  const scoreStatus = scoreQ.data ?? null
  const latestRound = roundsQ.data?.[0] ?? null
  const improvePatch = proposed.find((p) => (p.origin as string) === 'improve')
  const roundRecent =
    !!latestRound &&
    (latestRound.status === 'running' ||
      (latestRound.patchId != null && proposed.some((p) => p.id === latestRound.patchId)) ||
      Date.now() - new Date(latestRound.finishedAt ?? latestRound.createdAt).getTime() < 30 * 60_000)
  const shownRound = latestRound && roundRecent && dismissedRound !== latestRound.id ? latestRound : null
  const improving = latestRound?.status === 'running' || improve.isPending || ann?.summary.activity.state === 'improving'
  const showImproveCard = !!shownRound || !!stopNotice || !!improve.error
  const otherProposals = proposed.filter((p) => p !== improvePatch)

  const href = (patch: Record<string, string | null>) => {
    const p = new URLSearchParams(params)
    for (const [k, v] of Object.entries(patch)) {
      if (v == null) p.delete(k)
      else p.set(k, v)
    }
    const qs = p.toString()
    return `/sections/${id}${qs ? `?${qs}` : ''}`
  }
  const activeTab: SecondaryTab | null = tab === undefined ? (otherProposals.length ? 'proposals' : null) : tab
  const openTab = (t: SecondaryTab) => {
    setTab(t)
    setTimeout(() => flashTo('secondary', 'none'), 30)
  }
  const openIn = (target: PopTarget) => setOpenReq({ target, nonce: Date.now() })

  const onExpectation = (e: Expectation) => {
    const ghost = ann?.ghosts.find((g) => g.expectationKey === e.key)
    if (ghost) return openIn({ kind: 'ghost', key: ghost.key })
    const para = e.paragraph ?? ann?.paragraphs.find((p) => p.expectationKeys.includes(e.key))?.index
    if (para != null) return setFocusPara({ index: para, nonce: Date.now() })
    if (e.questionId && myQuestions.some((x) => x.id === e.questionId)) return setFocusQ({ id: e.questionId, nonce: Date.now() })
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

  const firstSpan = (kind: string): PopTarget | null => {
    for (const p of ann?.paragraphs ?? []) {
      const sp = p.spans.find((x) => x.kind === kind)
      if (sp) return { kind: 'spans', para: p.index, ids: [sp.id] }
    }
    return null
  }
  const firstPara = (state: string): PopTarget | null => {
    const p = ann?.paragraphs.find((x) => x.state === state)
    return p ? { kind: 'para', para: p.index } : null
  }
  const onGate = (g: Gate) => {
    const t =
      g.key === 'figures'
        ? firstSpan('unsourced')
        : g.key === 'tbd'
          ? firstSpan('tbd')
          : g.key === 'decisions'
            ? (() => {
                const gh = ann?.ghosts.find((x) => x.kind === 'decision')
                return gh ? ({ kind: 'ghost', key: gh.key } as PopTarget) : firstPara('partial')
              })()
            : g.key === 'must'
              ? firstPara('problem')
              : null
    if (t) openIn(t)
    else flashTo('section-text', 'none')
  }

  // ---- the ONE next step for the acting person
  const next: NextStep | null = (() => {
    if (drafting) return null
    if (s.status === 'approved') return { text: 'Approved — nothing left for you', effort: null, cta: 'See what changed', tone: 'teal', run: () => navigate(href({ view: 'changes' })) }
    const mine = myQuestions[0]
    if (mine) {
      const t = targetForQuestion(ann, mine.id)
      return {
        text: `${verbFor(mine.kind)}: ${shortQuestion(mine.text, 64)}`,
        effort: `${minutesFor(mine.kind)} min`,
        cta: t ? 'Answer it in the text' : 'Answer it',
        tone: 'violet',
        why: myQuestions.length > 1 ? `${myQuestions.length - 1} more only you know` : undefined,
        run: () => (t ? openIn(t) : setFocusQ({ id: mine.id, nonce: Date.now() })),
      }
    }
    if (improvePatch)
      return { text: `Review the AI’s change #${improvePatch.id}`, effort: '1 min', cta: 'Review', tone: 'violet', why: improvePatch.summary.split(' — ')[0], run: () => flashTo('improve-card', 'none') }
    if (otherProposals[0])
      return { text: `Review proposed change #${otherProposals[0].id}`, effort: '1 min', cta: 'Review', tone: 'violet', why: otherProposals[0].summary, run: () => openTab('proposals') }
    const blocking = (gates ?? []).find((g) => g.blocking && !g.ok)
    if (blocking) return { text: `Fix: ${blocking.label} ${blocking.value}`, effort: '5 min', cta: 'Show me', tone: 'red', why: 'Blocks the approval', run: () => onGate(blocking) }
    if (scoreStatus && (!scoreStatus.latest || scoreStatus.stale || !latestRound) && !improving)
      return { text: 'Let the AI improve the section', effort: '~1 min of yours', cta: 'Improve with AI', tone: 'violet', why: 'It fixes what sources allow and asks you only the rest', run: () => improve.mutate() }
    const unscored = criteria.find((c) => scores[c.id] == null)
    if (unscored && reviewAvailable)
      return { text: `Give your score: ${shortQuestion(unscored.text, 48)}`, effort: '1 min', cta: 'Score', tone: 'violet', why: 'The final verdict is yours', run: () => flashTo('criteria-score') }
    return { text: 'Approve the section', effort: '1 min', cta: 'Go to Approve', tone: 'teal', run: () => window.scrollTo({ top: 0, behavior: 'smooth' }) }
  })()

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

  const trend = (changes?.scoreTrend ?? []).map((t) => t.score)
  const improveButton = (
    <Button
      variant="violet"
      icon="sparkle"
      loading={improve.isPending}
      disabled={drafting || !s.content.trim() || improving || src.fixture}
      onClick={() => (improvePatch ? flashTo('improve-card', 'none') : improve.mutate())}
      title={
        improvePatch
          ? `Change #${improvePatch.id} from the last round waits for your decision`
          : 'The AI judge scores the section, the AI fixes what sources allow and asks you the rest; nothing changes until you accept'
      }
    >
      {improving ? 'Improving…' : improvePatch ? `Review change #${improvePatch.id}` : 'Improve with AI'}
    </Button>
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
        drafting={drafting}
        gates={gates}
        reviewAvailable={reviewAvailable}
        onChanged={async () => {
          await refresh()
          qc.invalidateQueries({ queryKey: [pre, 'review', id] })
        }}
        onReanalyze={() => reanalyze.mutate()}
        reanalyzing={reanalyze.isPending}
        improve={improveButton}
      >
        {exp ? (
          <StatusPanel
            summary={ann?.summary ?? null}
            expectations={exp.expectations}
            score={scoreStatus}
            aiDelta={trendDelta(changes)}
            trend={trend}
            expert={expert}
            step={step}
            next={next}
            onRescore={() => rescore.mutate()}
            rescoring={rescore.isPending}
            rescoreError={rescore.error ? errorText(rescore.error) : null}
            onScoreYourself={() => flashTo('criteria-score')}
            onGate={onGate}
            onExpectation={onExpectation}
          />
        ) : (
          <div className="mt-3 flex flex-wrap items-center gap-x-6 gap-y-2 border-t border-line bg-sunken/40 px-5 py-3 last:rounded-b-xl">
            <div className="min-w-[240px] flex-1">
              <ReadinessBar b={breakdown(s.items)} pct={s.readinessPct} size="md" live={drafting || agentBusy(s)} />
            </div>
            <ReadinessLegend />
          </div>
        )}
        {!improving && (agentBusy(s) || s.questions.some((x) => x.agentVerdict === 'pending') || !exp) && <AgentStrip d={d} onReview={() => reviewAnswers.mutate()} reviewing={reviewAnswers.isPending} />}
        <ErrorBox error={reanalyze.error || reviewAnswers.error} className="mx-5 mb-4" />
        {notice && (
          <div className="mx-5 mb-4 flex items-start gap-2 rounded-lg border border-amber/30 bg-amber-soft px-3 py-2 text-[13px] text-amber">
            <Icon name="info" className="mt-0.5 size-4" />
            {notice}
          </div>
        )}
      </WorkspaceHeader>

      {showImproveCard && (
        <div id="improve-card" className="scroll-mt-20">
          <ImproveCard
            round={shownRound}
            notice={stopNotice}
            error={improve.error}
            d={d}
            ann={ann}
            onChanged={refresh}
            onDismiss={() => {
              setStopNotice(null)
              improve.reset()
              if (latestRound) setDismissedRound(latestRound.id)
            }}
            onQuestions={() => myQuestions[0] && setFocusQ({ id: myQuestions[0].id, nonce: Date.now() })}
          />
        </div>
      )}

      {changes && <SinceStrip changes={changes} firstVisit={visitQ.data != null && previousVisit == null} changesHref={href({ view: 'changes' })} />}

      <div className="grid grid-cols-1 items-start gap-5 lg:grid-cols-[minmax(0,7fr)_minmax(0,4fr)]">
        <div id="section-text" className="min-w-0 space-y-5">
          <ContentView
            key={s.id}
            d={d}
            src={src}
            drafting={drafting}
            onSaved={refresh}
            playbook={playbookQ.data ?? null}
            playbookLoading={playbookQ.isLoading}
            changes={changes}
            ann={ann}
            focus={focusPara}
            open={openReq}
            firstVisit={visitQ.data != null && previousVisit == null}
          />
          <SecondaryTabs
            tab={activeTab}
            onTab={setTab}
            tabs={[
              { key: 'proposals', label: 'Proposals', icon: 'sparkle', badge: otherProposals.length, tone: 'violet' },
              { key: 'questions', label: 'All questions', icon: 'question', badge: openAll, tone: 'amber' },
              { key: 'assistant', label: 'Assistant', icon: 'chat' },
              { key: 'checklist', label: 'Checklist', icon: 'tasks', badge: s.items.filter((i) => i.state === 'missing').length, tone: 'amber' },
              { key: 'materials', label: 'Materials', icon: 'upload', badge: d.materials.length },
              { key: 'owner', label: 'Owner', icon: 'user' },
            ]}
          >
            {activeTab === 'proposals' && <ProposalsPanel d={d} ann={ann} onChanged={refresh} />}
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
            proposals={otherProposals.length}
            onChanged={refresh}
            onOpenProposals={() => openTab('proposals')}
            focus={focusQ}
            expertName={expertName}
          />
          <div id="criteria-score" className="scroll-mt-20 rounded-xl">
            <CriteriaScore
              criteria={criteria}
              scores={scores}
              onScore={(cid, n) => score.mutate({ cid, n: scores[cid] === n ? null : n })}
              busy={score.isPending ? (score.variables?.cid ?? null) : null}
              error={score.error}
              editable={reviewAvailable}
              findings={scoreStatus?.latest?.findings ?? []}
              anchored={new Set((ann?.paragraphs ?? []).flatMap((p) => p.spans.filter((x) => x.findingIndex != null).map((x) => x.findingIndex!)))}
            />
          </div>
        </div>
      </div>
    </div>
  )
}

/** Every proposed change in one place (assistant and answer proposals), plus the history of answer proposals. */
function ProposalsPanel({ d, ann, onChanged }: { d: SectionDetail; ann: AnnotationsView | null; onChanged: () => Promise<void> }) {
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
              diff={patchDiff(ann, p.id)}
            />
          ))}
        </Card>
      )}
      <AnswerProposalsCard d={d} onChanged={onChanged} />
    </div>
  )
}
