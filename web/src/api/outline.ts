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
  tenderType: TenderType | null
  tenderTypeReason: string | null
  /** Template the plan started from (null = generic default). */
  templateKey: string | null
  templateTitle: string | null
  templateChosenBy: 'bid manager' | 'agent' | null
}

export type TenderType = 'formal-rfp' | 'invitation-workshop' | 'rfi' | 'framework' | 'other'

export const tenderTypeLabel: Record<string, string> = {
  'formal-rfp': 'Formal public RFP',
  'invitation-workshop': 'Private invitation with workshop',
  rfi: 'Prequalification / RFI',
  framework: 'Framework agreement',
  other: 'Other',
}

export interface TemplatePart {
  type: string
  title: string
  form: OutputForm
  instructions: string | null
  pages: number | null
  minutes: number | null
  /** "!" prefix = mandatory */
  checklist: string[]
}

/** Saved outline per tender type (backend Data/Templates.cs). */
export interface OutlineTemplate {
  key: string
  title: string
  tenderType: TenderType
  description: string
  parts: TemplatePart[]
  builtIn: boolean
  order: number
  sourceProjectId: number | null
  createdBy: string
  createdAt: string
}

export interface OutlineTemplateRef {
  key: string
  title: string
  tenderType: TenderType
  builtIn: boolean
  chosenBy: 'bid manager' | 'agent'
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
  tenderType: TenderType | null
  /** Template the bid manager chose; null = the agent picks it for the tender type. */
  templateKey: string | null
  /** Template the current outline starts from; null = generic default. */
  template: OutlineTemplateRef | null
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
  /** templateKey: undefined = unchanged, '' = let the agent pick one for the tender type. */
  propose: (projectId: number, instructions: string | null, author: string, templateKey?: string) =>
    request<{ started: boolean; reason?: string }>('POST', `/projects/${projectId}/outline/propose`, { instructions, author, templateKey }),
  templates: () => request<OutlineTemplate[]>('GET', '/outline-templates'),
  saveTemplate: (projectId: number, title: string, tenderType: string, description: string | null, author: string) =>
    request<OutlineTemplate>('POST', `/projects/${projectId}/outline/template`, { title, tenderType, description, author }),
  deleteTemplate: (key: string) => request<void>('DELETE', `/outline-templates/${encodeURIComponent(key)}`),
  save: (projectId: number, sections: OutlineEditRow[], confirm: boolean, instructions: string | null, author: string, pageLimit: number) =>
    request<OutlineView>('PUT', `/projects/${projectId}/outline`, { sections, confirm, instructions, author, pageLimit }),
}
