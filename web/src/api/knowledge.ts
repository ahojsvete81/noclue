import { request } from './client'

// Knowledge-base intake: upload a company document, AI suggests entries, a person approves them.
// Backend: src/NoClue.Api/Endpoints/KbIngestEndpoints.cs, entities: src/NoClue.Api/Data/KbIngest.cs.

export type KbSourceStatus = 'reading' | 'review' | 'done' | 'failed'

export interface KbSource {
  id: number
  fileName: string
  sizeBytes: number
  pageCount: number
  textLength: number
  uploadedBy: string
  createdAt: string
  status: KbSourceStatus
  /** one sentence by the reader: what the document is */
  summary: string
  error: string | null
  /** suggestions per state */
  proposed: number
  known: number
  approved: number
  rejected: number
}

export type KbKind = 'fact' | 'text' | 'reference'
export type KbSuggestionStatus = 'proposed' | 'known' | 'approved' | 'rejected'

export interface KbSuggestion {
  id: number
  sourceId: number
  kind: KbKind
  area: string
  topic: string
  title: string
  /** fact: the statement; text: the passage; reference: the project summary */
  content: string
  scope: string
  asOf: string | null
  validUntil: string | null
  docType: string
  customer: string
  industry: string
  year: number | null
  technologies: string[]
  outcome: string
  /** verbatim excerpt of the source that proves the entry */
  quote: string
  page: number
  /** null = the engine found the quote and every number in the document */
  warning: string | null
  match: 'new' | 'same' | 'changed'
  matchRef: string | null
  /** what the existing knowledge-base entry says */
  matchNote: string | null
  /** approving overwrites the matched entry instead of adding a new one */
  matchReplaces: boolean
  status: KbSuggestionStatus
  targetRef: string | null
  decidedBy: string
  decidedAt: string | null
}

export interface KbSourceDetail {
  source: KbSource
  /** extracted text of the document; "[page N]" marks where a page starts */
  text: string
  suggestions: KbSuggestion[]
}

export interface KbApproval {
  author: string
  title?: string
  content?: string
  scope?: string
  asOf?: string | null
  validUntil?: string | null
  clearValidUntil?: boolean
  clearAsOf?: boolean
  referenceApproved?: boolean
  /** facts and texts: file the entry under another area / topic of the checklist */
  area?: string
  topic?: string
  /** add next to the matched entry instead of replacing it */
  asNew?: boolean
}

export interface KbEntry {
  ref: string // kb_document:7 | kb_project:3 | expert:4
  kind: string
  title: string
  text: string
  scope: string | null
  asOf: string | null
  validUntil: string | null
  expired: boolean
  source: string | null
}

export interface KbArea {
  key: string
  title: string
  hint: string
  /** 1 = needed in almost every tender, 2 = often, 3 = nice to have */
  priority: number
  count: number
  /** for areas counted in records (references, people): how many make it well covered; 0 otherwise */
  target: number
  topics: { key: string; label: string; covered: boolean }[]
  entries: KbEntry[]
}

export interface KbOverview {
  areas: KbArea[]
  toReview: number
}

export const kbApi = {
  sources: () => request<KbSource[]>('GET', '/kb/sources'),
  source: (id: number) => request<KbSourceDetail>('GET', `/kb/sources/${id}`),
  upload: (file: File, uploadedBy: string) => {
    const fd = new FormData()
    fd.append('file', file)
    fd.append('uploadedBy', uploadedBy)
    return request<KbSource>('POST', '/kb/sources', fd)
  },
  pasteText: (title: string, text: string, uploadedBy: string) => request<KbSource>('POST', '/kb/sources/text', { title, text, uploadedBy }),
  readAgain: (id: number) => request<KbSource>('POST', `/kb/sources/${id}/read`, {}),
  deleteSource: (id: number) => request<void>('DELETE', `/kb/sources/${id}`),
  approve: (id: number, body: KbApproval) => request<KbSuggestion>('POST', `/kb/suggestions/${id}/approve`, body),
  reject: (id: number, author: string) => request<KbSuggestion>('POST', `/kb/suggestions/${id}/reject`, { author }),
  restore: (id: number) => request<KbSuggestion>('POST', `/kb/suggestions/${id}/restore`, {}),
  approveVerified: (id: number, author: string) => request<{ approved: number }>('POST', `/kb/sources/${id}/approve-verified`, { author }),
  overview: () => request<KbOverview>('GET', '/kb/overview'),
}
