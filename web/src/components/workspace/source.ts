import { api } from '../../api/client'
import type { FileSummary, SectionDetail } from '../../api/types'
import { getImproveRounds, getSectionScore, improveSection, scoreSection, type ImproveRound, type ImproveStart, type ScoreStatus } from '../../api/score'
import { workspaceApi, type AnnotationsView, type ChangesView, type ExpectationsView, type ReviewRequest, type SectionReviewView, type VisitResult } from '../../api/workspace'

/** What the workspace page reads and writes. The real one talks to /api; the dev fixture keeps everything in memory. */
export interface WorkspaceSource {
  fixture: boolean
  section: (id: number) => Promise<SectionDetail>
  project: (projectId: number) => Promise<{ name: string; deadline: string | null }>
  expectations: (id: number) => Promise<ExpectationsView | null>
  /** undefined = route missing (W2 not deployed), null = no review yet */
  review: (id: number) => Promise<SectionReviewView | null | undefined>
  putReview: (id: number, req: ReviewRequest) => Promise<SectionReviewView>
  visit: (id: number, viewer: string) => Promise<VisitResult | null>
  changes: (id: number, opts: { since?: string | null; viewer?: string }) => Promise<ChangesView | null>
  answer: (id: number, qid: string, answer: string, author: string) => Promise<unknown>
  upload: (id: number, file: File, author: string) => Promise<FileSummary>
  approveLegacy: (id: number, author: string) => Promise<unknown>
  /** W6: paragraph states, spans, ghosts, summary; null when the route is missing (the text renders plain) */
  annotations: (id: number) => Promise<AnnotationsView | null>
  /** W5: AI score; null when not available (fixture) */
  score: (id: number) => Promise<ScoreStatus | null>
  rescore: (id: number, author: string) => Promise<unknown>
  improveRounds: (id: number) => Promise<ImproveRound[]>
  improve: (id: number, author: string) => Promise<ImproveStart>
}

export const realSource: WorkspaceSource = {
  fixture: false,
  section: api.section,
  project: (pid) => api.project(pid).then((p) => ({ name: p.project.name, deadline: p.project.deadline })),
  expectations: workspaceApi.expectations,
  review: workspaceApi.review,
  putReview: workspaceApi.putReview,
  visit: workspaceApi.visit,
  changes: workspaceApi.changes,
  answer: api.answerQuestion,
  upload: api.uploadMaterial,
  approveLegacy: api.approveSection,
  annotations: workspaceApi.annotations,
  score: getSectionScore,
  rescore: scoreSection,
  improveRounds: getImproveRounds,
  improve: improveSection,
}

/** Start of time for "everything" (first visit, "all" in the changes view). */
export const EPOCH = '1970-01-01T00:00:00Z'
