import { request } from './client'

// Outline of a proposal: which parts it has (section types), order, client-facing titles, instructions.
// Backend: src/NoClue.Api/Agents/OutlineEndpoints.cs, docs: .appdoc/outline/.

export type OutlineStatus = 'none' | 'planning' | 'proposed' | 'confirmed'

export interface OutlineSection {
  id: number
  configKey: string
  typeTitle: string
  number: string
  order: number
  title: string
  included: boolean
  instructions: string | null
  origin: string // default | rfp | user
  rfpRef: string | null
  outlineReason: string | null
  status: string
  readinessPct: number
  hasContent: boolean
  /** What this client explicitly asks for in this part, on top of the type's checklist (keys rfp-N / user-N). */
  extraChecklist: { key: string; text: string; weight: number }[]
  outputForm: OutputForm
  contentLength: number
  budgetPages: number | null
  budgetMinutes: number | null
  size: BudgetCheck
}

export type OutputForm = 'document' | 'slides'

/** Size of a part against its budget (backend Data/Budget.cs). */
export interface BudgetCheck {
  form: OutputForm
  pages: number | null
  slides: number | null
  budgetPages: number | null
  budgetMinutes: number | null
  maxSlides: number | null
  over: boolean
  message: string | null
}

export interface OutlineType {
  key: string
  title: string
  summary: string
  defaultIncluded: boolean
}

export interface RequestedPart {
  part: string
  rfpRef: string | null
  sectionIndex: number
  note: string | null
  sectionId: number | null
}

export interface OutlinePlan {
  notes: string
  instructions: string | null
  createdAt: string
  requestedParts: RequestedPart[]
}

export interface OutlineView {
  projectId: number
  status: OutlineStatus
  running: boolean
  instructions: string | null
  plan: OutlinePlan | null
  sections: OutlineSection[]
  types: OutlineType[]
  /** Page limit of the written proposal, null = none. */
  pageLimit: number | null
  /** Estimated pages of the included document parts. */
  documentPages: number
  slideCount: number
}

export interface OutlineEditRow {
  id: number | null
  configKey: string
  title: string
  included: boolean
  instructions: string | null
  /** Client-specific checklist as texts; a leading "!" means mandatory (weight 2). */
  checklist?: string[]
  outputForm?: OutputForm
  /** 0 = no budget */
  budgetPages?: number
  budgetMinutes?: number
}

export const outlineApi = {
  get: (projectId: number) => request<OutlineView>('GET', `/projects/${projectId}/outline`),
  propose: (projectId: number, instructions: string | null, author: string) =>
    request<{ started: boolean; reason?: string }>('POST', `/projects/${projectId}/outline/propose`, { instructions, author }),
  save: (projectId: number, sections: OutlineEditRow[], confirm: boolean, instructions: string | null, author: string, pageLimit: number) =>
    request<OutlineView>('PUT', `/projects/${projectId}/outline`, { sections, confirm, instructions, author, pageLimit }),
}
