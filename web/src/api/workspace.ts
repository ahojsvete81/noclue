// Section workspace (F1) — client for the W1/W2/W3 contract in .appdoc/workspace/README.md.
// Every read tolerates a missing backend: 404 / 405 / 501 or a non-JSON answer (the SPA fallback) → null, so the
// panel that needs it hides itself and this UI can ship before the backends.

import { ApiError, UNAUTHORIZED } from './client'
import type { SourceRef } from './types'

// ---------- W2: expectations, gates, criteria, review ----------

export type ExpectationOrigin = 'playbook' | 'client' | 'requirement' | 'criterion' | 'instruction'
export type ExpectationState = 'done' | 'partial' | 'missing' | 'decision'
export type ExpectationAction = 'answer' | 'upload' | 'kb' | 'decide' | 'ai'

export interface Expectation {
  key: string
  text: string
  origin: ExpectationOrigin | string
  ref: string | null
  points: number
  state: ExpectationState | string
  evidence: SourceRef[]
  paragraph: number | null
  action: ExpectationAction | string | null
  questionId: string | null
  itemKey: string | null
}

export type GateKey = 'must' | 'figures' | 'tbd' | 'length' | 'decisions'

export interface Gate {
  key: GateKey | string
  label: string
  ok: boolean
  value: string
  blocking: boolean
}

export interface CriterionView {
  id: string
  text: string
  weightPct: number | null
  aiScore: number | null
  aiRationale: string | null
  aiLosingPoints: string[]
  expertScore: number | null
  expertComment: string | null
}

export interface ExpectationsView {
  sectionId: number
  expectations: Expectation[]
  gates: Gate[]
  criteria: CriterionView[]
}

export interface ReviewScore {
  criterionId: string
  score: number
  comment: string | null
}

export interface SectionReviewView {
  sectionId: number
  author: string
  scores: ReviewScore[]
  verdict: 'approve' | 'return' | null
  comment: string | null
  overriddenGates: string[]
  updatedAt: string
}

export interface ReviewRequest {
  author: string
  /** score null clears that criterion's score */
  scores?: { criterionId: string; score: number | null; comment?: string | null }[]
  verdict?: 'approve' | 'return'
  comment?: string
  override?: boolean
}

/** PUT review with verdict approve answered 409: these blocking gates fail. */
export class GatesBlockedError extends Error {
  gates: Gate[]
  constructor(message: string, gates: Gate[]) {
    super(message)
    this.gates = gates
  }
}

// ---------- W1: history, last visit, changes ----------

export type ActorKind = 'ai' | 'person'

export interface VisitResult {
  previousVisitAt: string | null
}

export interface ChangeEvent {
  at: string
  actorKind: ActorKind
  actor: string
  kind: 'revision' | 'answer' | 'approval' | 'review' | 'patch-rejected' | 'check' | string
  what: string
  why: string | null
  revisionId: number | null
}

export interface ParagraphChange {
  index: number
  heading: string | null
  kind: 'added' | 'changed' | 'removed'
  before: string | null
  after: string | null
  actorKind: ActorKind
  actor: string
  why: string | null
  revisionId: number | null
}

export interface ParagraphAttribution {
  index: number
  heading: string | null
  actorKind: ActorKind
  actor: string
  at: string
  why: string | null
  revisionId: number | null
}

export interface ChangeSide {
  changes: number
  summary: string[]
}

export interface ChangesView {
  since: string | null
  until: string
  ai: ChangeSide
  people: ChangeSide
  timeline: ChangeEvent[]
  paragraphs: ParagraphChange[]
  current: ParagraphAttribution[]
  scoreTrend: { at: string; score: number }[]
}

// ---------- W6: annotated section (GET /sections/{id}/annotations) ----------

export type ParagraphState = 'ok' | 'partial' | 'problem' | 'changed'
export type SpanKind = 'tbd' | 'unsourced' | 'requirement' | 'finding' | 'changed'
export type SpanSeverity = 'ok' | 'warn' | 'error' | 'ai' | 'info'

export interface AnnotationSpan {
  id: number
  /** UTF-16 offsets into the paragraph's text */
  start: number
  end: number
  kind: SpanKind | string
  label: string
  severity: SpanSeverity | string
  detail: string | null
  questionId: string | null
  expectationKey: string | null
  findingIndex: number | null
}

export interface ParagraphProposal {
  patchId: number
  origin: string
  summary: string
  change: 'changed' | 'removed' | string
  after: string | null
}

export interface AnnotatedParagraph {
  index: number
  heading: string | null
  kind: string
  text: string
  state: ParagraphState | string
  reasons: string[]
  spans: AnnotationSpan[]
  expectationKeys: string[]
  proposal: ParagraphProposal | null
}

export interface GhostBlock {
  key: string
  /** -1 = before the first paragraph */
  afterParagraph: number
  heading: string | null
  kind: 'missing' | 'confirm' | 'decision' | 'proposed' | string
  text: string
  detail: string | null
  origin: string
  points: number
  expectationKey: string | null
  action: ExpectationAction | string | null
  questionId: string | null
  patchId: number | null
}

export interface OriginPoints {
  origin: string
  label: string
  points: number
  done: number
  partial: number
}

export interface AnnotationSummary {
  pointsDone: number
  pointsPartial: number
  pointsOpen: number
  byOrigin: OriginPoints[]
  gates: Gate[]
  blocking: number
  paragraphs: { ok: number; partial: number; problem: number; changed: number }
  ghosts: number
  placeholders: number
  unsourcedFigures: number
  findingsTotal: number
  findingsAnchored: number
  lastChange: { at: string; actorKind: ActorKind | string; actor: string; origin: string; why: string | null; version: number } | null
  activity: { state: 'idle' | 'drafting' | 'queued' | 'working' | 'scoring' | 'improving' | string; note: string | null; since: string | null }
}

export interface AnnotationsView {
  sectionId: number
  version: number
  paragraphs: AnnotatedParagraph[]
  ghosts: GhostBlock[]
  summary: AnnotationSummary
}

// ---------- W3: closed-form questions (optional fields on SectionQuestion, see types.ts) ----------

export type QuestionKind = 'text' | 'confirm' | 'choice' | 'number' | 'upload'

// ---------- normalisation (backends in flight may omit fields) ----------

const arr = <T>(x: T[] | null | undefined): T[] => (Array.isArray(x) ? x : [])
const num = (x: unknown, d = 0) => (typeof x === 'number' && Number.isFinite(x) ? x : d)

function normExpectations(v: Partial<ExpectationsView> | null | undefined, sectionId: number): ExpectationsView | null {
  if (!v || typeof v !== 'object') return null
  return {
    sectionId: v.sectionId ?? sectionId,
    expectations: arr(v.expectations).map((e) => ({
      key: e.key ?? e.text ?? '',
      text: e.text ?? e.key ?? '',
      origin: e.origin ?? 'playbook',
      ref: e.ref ?? null,
      points: num(e.points),
      state: e.state ?? 'missing',
      evidence: arr(e.evidence),
      paragraph: typeof e.paragraph === 'number' ? e.paragraph : null,
      action: e.action ?? null,
      questionId: e.questionId ?? null,
      itemKey: e.itemKey ?? null,
    })),
    gates: arr(v.gates).map((g) => ({ key: g.key ?? '', label: g.label ?? g.key ?? '', ok: !!g.ok, value: g.value ?? '', blocking: !!g.blocking })),
    criteria: arr(v.criteria).map((c) => ({
      id: c.id ?? '',
      text: c.text ?? c.id ?? '',
      weightPct: typeof c.weightPct === 'number' ? c.weightPct : null,
      aiScore: typeof c.aiScore === 'number' ? c.aiScore : null,
      aiRationale: c.aiRationale ?? null,
      aiLosingPoints: arr(c.aiLosingPoints),
      expertScore: typeof c.expertScore === 'number' ? c.expertScore : null,
      expertComment: c.expertComment ?? null,
    })),
  }
}

function normReview(v: Partial<SectionReviewView> | null | undefined, sectionId: number): SectionReviewView | null {
  if (!v || typeof v !== 'object') return null
  return {
    sectionId: v.sectionId ?? sectionId,
    author: v.author ?? '',
    scores: arr(v.scores).map((s) => ({ criterionId: s.criterionId, score: num(s.score), comment: s.comment ?? null })),
    verdict: v.verdict ?? null,
    comment: v.comment ?? null,
    overriddenGates: arr(v.overriddenGates),
    updatedAt: v.updatedAt ?? '',
  }
}

const side = (s: Partial<ChangeSide> | null | undefined): ChangeSide => ({ changes: num(s?.changes), summary: arr(s?.summary) })

function normChanges(v: Partial<ChangesView> | null | undefined): ChangesView | null {
  if (!v || typeof v !== 'object') return null
  return {
    since: v.since ?? null,
    until: v.until ?? new Date().toISOString(),
    ai: side(v.ai),
    people: side(v.people),
    timeline: arr(v.timeline),
    paragraphs: arr(v.paragraphs),
    current: arr(v.current),
    scoreTrend: arr(v.scoreTrend).filter((p) => typeof p?.score === 'number'),
  }
}

// ---------- transport ----------

const BASE = '/api'
/** Status codes that mean "this backend does not have the route yet". */
const MISSING = new Set([404, 405, 501])

async function send(method: string, path: string, body?: unknown): Promise<Response> {
  const init: RequestInit = { method, headers: {} }
  if (body !== undefined) {
    init.body = JSON.stringify(body)
    ;(init.headers as Record<string, string>)['Content-Type'] = 'application/json'
  }
  try {
    const res = await fetch(BASE + path, init)
    if (res.status === 401) window.dispatchEvent(new Event(UNAUTHORIZED))
    return res
  } catch {
    throw new ApiError(0, 'Cannot reach the Proposal Manager API.')
  }
}

async function readJson(res: Response): Promise<unknown> {
  const text = await res.text()
  if (!text) return null
  try {
    return JSON.parse(text)
  } catch {
    return undefined // HTML from the SPA fallback etc.
  }
}

async function fail(res: Response): Promise<never> {
  const j = (await readJson(res)) as Record<string, unknown> | null | undefined
  const msg = (j && (j.detail || j.title || j.message || j.error)) as string | undefined
  throw new ApiError(res.status, msg || `${res.status} ${res.statusText}`)
}

/** GET that answers null when the route does not exist (yet). */
async function optional<T>(path: string, method = 'GET', body?: unknown): Promise<T | null | undefined> {
  const res = await send(method, path, body)
  if (MISSING.has(res.status)) return undefined
  if (!res.ok) return fail(res)
  const j = await readJson(res)
  return j as T | null | undefined
}

export const workspaceApi = {
  /** null when W2 is not deployed */
  expectations: async (id: number) => normExpectations((await optional<ExpectationsView>(`/sections/${id}/expectations`)) ?? null, id),

  /** undefined when W2 is not deployed; null when there is no review yet */
  review: async (id: number): Promise<SectionReviewView | null | undefined> => {
    const r = await optional<SectionReviewView>(`/sections/${id}/review`)
    return r === undefined ? undefined : normReview(r, id)
  },

  /** Throws GatesBlockedError on 409 with gates; ApiError(404) when W2 is not deployed. */
  putReview: async (id: number, req: ReviewRequest): Promise<SectionReviewView> => {
    const res = await send('PUT', `/sections/${id}/review`, req)
    if (res.status === 409) {
      const j = ((await readJson(res)) ?? {}) as { message?: string; gates?: Gate[] }
      // the server answers with ALL gates; only the failing blocking ones stop the approval
      const gates = (normExpectations({ gates: j.gates ?? [] }, id)?.gates ?? []).filter((g) => !g.ok && g.blocking)
      throw new GatesBlockedError(j.message || 'Blocking gates are not met.', gates)
    }
    if (!res.ok) return fail(res)
    return normReview((await readJson(res)) as SectionReviewView, id) ?? normReview({}, id)!
  },

  /** Records the visit now; null when W1 is not deployed. */
  visit: async (id: number, viewer: string): Promise<VisitResult | null> => {
    const r = await optional<VisitResult>(`/sections/${id}/visit`, 'POST', { viewer })
    return r ? { previousVisitAt: r.previousVisitAt ?? null } : r === null ? { previousVisitAt: null } : null
  },

  /** null when W6 is not deployed: the text renders without annotations. */
  annotations: async (id: number): Promise<AnnotationsView | null> => {
    const v = await optional<AnnotationsView>(`/sections/${id}/annotations`)
    if (!v || typeof v !== 'object' || !Array.isArray(v.paragraphs)) return null
    return { ...v, ghosts: arr(v.ghosts) }
  },

  /** null when W1 is not deployed. `since` omitted → the server uses the viewer's previous visit. */
  changes: async (id: number, opts: { since?: string | null; viewer?: string }) => {
    const p = new URLSearchParams()
    if (opts.since) p.set('since', opts.since)
    if (opts.viewer) p.set('viewer', opts.viewer)
    const qs = p.toString()
    return normChanges((await optional<ChangesView>(`/sections/${id}/changes${qs ? `?${qs}` : ''}`)) ?? null)
  },
}

export type WorkspaceApi = typeof workspaceApi
