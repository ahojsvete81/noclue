import { request } from './client'

// AI scorecard of a section and "Improve with AI" (section workspace W5).
// Backend: src/NoClue.Api/Endpoints/ScoreEndpoints.cs, contract: .appdoc/workspace/README.md ("W5 as built").

export type FindingKind = 'style' | 'missing-fact' | 'decision' | 'compliance'
export type ScoreTrigger = 'analysis' | 'manual' | 'improve' | 'accept'

export interface CriterionVerdict {
  criterionId: string
  criterion: string
  weightPct: number | null
  /** false: the judge does not score this part on the criterion (left out of `overall`) */
  applicable: boolean
  /** 0–5 as the client's evaluator would score it */
  score: number
  rationale: string
  whereWeLosePoints: string[]
}

export interface JudgeFinding {
  text: string
  kind: FindingKind
  /** verbatim passage of the section, null when the judge gave none (or it was not verbatim) */
  quote: string | null
}

export interface SectionScore {
  id: number
  sectionId: number
  /** section version that was scored */
  version: number
  createdAt: string
  /** 0–100; null when no criterion applies to this part */
  overall: number | null
  trigger: ScoreTrigger
  note: string | null
  perCriterion: CriterionVerdict[]
  findings: JudgeFinding[]
}

export interface ScoreStatus {
  sectionId: number
  sectionVersion: number
  /** a score or an improve round is running on the section */
  running: boolean
  /** the section changed since the latest score */
  stale: boolean
  latest: SectionScore | null
  history: { id: number; version: number; at: string; overall: number | null; trigger: ScoreTrigger; note: string | null }[]
}

export type ImproveOutcomeKind = 'fixed' | 'question' | 'decision' | 'skipped'

export interface ImproveRound {
  id: number
  sectionId: number
  author: string
  createdAt: string
  finishedAt: string | null
  status: 'running' | 'done' | 'stopped' | 'failed'
  scoreId: number | null
  scoreBefore: number | null
  /** overall of the score taken after the round's patch was accepted */
  scoreAfter: number | null
  patchId: number | null
  outcomes: { finding: number; kind: FindingKind; text: string; outcome: ImproveOutcomeKind; what: string }[]
  questionIds: string[]
  decisions: string[]
  message: string | null
  openPoints: string[]
  llmCalls: number
  tokensIn: number
  tokensOut: number
}

/** 202 started, or 200 with the stop rule's message (the AI cannot improve this much further). 409: busy / a patch waits. */
export type ImproveStart =
  | { started: true; roundId: number }
  | { started: false; stopped: true; message: string; openPoints: string[] }

export const getSectionScore = (sectionId: number) => request<ScoreStatus>('GET', `/sections/${sectionId}/score`)

export const scoreSection = (sectionId: number, author?: string) =>
  request<{ started: boolean }>('POST', `/sections/${sectionId}/score`, { author })

export const getImproveRounds = (sectionId: number) => request<ImproveRound[]>('GET', `/sections/${sectionId}/improve`)

export const improveSection = (sectionId: number, author: string) =>
  request<ImproveStart>('POST', `/sections/${sectionId}/improve`, { author })
