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
}

export interface OutlineEditRow {
  id: number | null
  configKey: string
  title: string
  included: boolean
  instructions: string | null
}

export const outlineApi = {
  get: (projectId: number) => request<OutlineView>('GET', `/projects/${projectId}/outline`),
  propose: (projectId: number, instructions: string | null, author: string) =>
    request<{ started: boolean; reason?: string }>('POST', `/projects/${projectId}/outline/propose`, { instructions, author }),
  save: (projectId: number, sections: OutlineEditRow[], confirm: boolean, instructions: string | null, author: string) =>
    request<OutlineView>('PUT', `/projects/${projectId}/outline`, { sections, confirm, instructions, author }),
}
