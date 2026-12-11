// Mirrors src/NoClue.Api/Data/Entities.cs (camelCase JSON) and the view shapes in docs/api.md.

export type ItemState = 'missing' | 'drafted' | 'sourced' | 'approved'
export type FillMode = 'generated' | 'contributed' | 'computed'
export type SectionStatus = 'pending' | 'drafting' | 'needs_expert' | 'ready_for_review' | 'approved' | 'failed'
export type ProjectStatus = 'new' | 'analyzing' | 'analyzed' | 'failed'
export type EventKind = 'info' | 'tool' | 'result' | 'error'

/** DateOnly → "YYYY-MM-DD" */
export type DateOnly = string
/** DateTime → ISO 8601 */
export type DateTime = string

// ---------- Knowledge base ----------

export interface ExpertSkill {
  skill: string
  level: number // 1-3
}

export interface Expert {
  id: number
  name: string
  role: string
  roleTitle: string
  team: string
  location: string
  email: string
  languages: string[]
  skills: ExpertSkill[]
  allocationPct: number
  availableFrom: DateOnly | null
  bio: string
}

export interface KbProject {
  id: number
  name: string
  customer: string
  industry: string
  year: number
  summary: string
  technologies: string[]
  expertIds: number[]
  outcome: string
  referenceApproved: boolean
}

export interface KbDocument {
  id: number
  type: string // reference | terms | certificate | method | company_profile | rate_card | template | cv | fact | winning-section
  title: string
  content: string
  tags: string[]
  validUntil: DateOnly | null
  approved: boolean
  owner: string
  /** winning-section only: section type key, language code (en | de | cs | sk | pl), why it won */
  sectionKey?: string | null
  language?: string | null
  whyWon?: string | null
  /** set for entries approved from an uploaded document (simple mode → Knowledge base); see api/knowledge.ts */
  area?: string | null
  topic?: string | null
  scope?: string | null
  asOf?: DateOnly | null
  sourceId?: number | null
  source?: string | null
  sourceQuote?: string | null
}

export interface ChecklistItem {
  key: string
  text: string
  weight: number
}

export interface SectionConfig {
  key: string
  number: string
  order: number
  title: string
  content: string
  sourceInProcess: string
  filledBy: string
  fillMode: FillMode
  ownerRole: string
  requiredSkills: string[]
  knowledgeTags: string[]
  checklist: ChecklistItem[]
  dependsOn: string[]
}

// ---------- Project ----------

export interface Project {
  id: number
  name: string
  customer: string
  deadline: DateOnly | null
  ownerName: string
  status: ProjectStatus
  error: string | null
  createdAt: DateTime
  analyzedAt: DateTime | null
  /** none | planning | proposed | confirmed — see api/outline.ts */
  outlineStatus?: string
  /** formal-rfp | invitation-workshop | rfi | framework | other — see api/outline.ts */
  tenderType?: string | null
  /** Outline template the bid manager chose; null = the outline agent picks one for the tender type. */
  templateKey?: string | null
  /** Explicit proposal output language (English | German | Czech); null = auto-detect from RFP. */
  language?: string | null
}

export interface SourceRef {
  kind: string // rfp | kb_document | kb_project | material | expert
  ref: string
  quote: string | null
}

export interface SectionItem {
  key: string
  text: string
  weight: number
  state: ItemState
  note: string | null
  sources: SourceRef[]
}

export interface SectionQuestion {
  id: string
  text: string
  itemKey: string | null
  status: 'open' | 'answered'
  answer: string | null
  /** Who should answer (playbook contributor); null/missing = the section owner */
  assigneeExpertId?: number | null
  assigneeReason?: string | null
  answeredBy?: string | null
  answeredAt?: DateTime | null
  /** null while open; then the agent's verdict on the answer */
  agentVerdict?: AnswerVerdict | null
  /** One sentence: what the agent did with the answer and why */
  agentNote?: string | null
  /** Proposed change that uses this answer */
  patchId?: number | null
  /** Id of the question this one follows up */
  followUpOf?: string | null
  // ---- closed-form questions (workspace W3, .appdoc/workspace/README.md); missing on older backends = 'text'
  kind?: 'text' | 'confirm' | 'choice' | 'number' | 'upload' | string
  /** for 'choice' */
  options?: string[]
  /** AI's proposed answer (confirm / number / choice) */
  suggestion?: string | null
  suggestionSource?: SourceRef | null
  /** for 'number' ("%", "EUR / month", "MD") */
  unit?: string | null
  /** impact on the section's score / readiness; top 3 are shown first */
  points?: number
}

export type AnswerVerdict = 'pending' | 'used' | 'insufficient' | 'conflict'
export type AgentState = 'idle' | 'queued' | 'working'

export interface Section {
  id: number
  projectId: number
  configKey: string
  number: string
  order: number
  title: string
  fillMode: FillMode
  ownerExpertId: number | null
  ownerReason: string | null
  backupExpertIds: number[]
  status: SectionStatus
  readinessPct: number
  items: SectionItem[]
  content: string
  questions: SectionQuestion[]
  version: number
  updatedAt: DateTime
  agentState?: AgentState
  agentNote?: string | null
  agentUpdatedAt?: DateTime | null
  /** Part of this proposal's outline (excluded sections keep their work but are hidden from the board). */
  included?: boolean
  instructions?: string | null
  origin?: string
  rfpRef?: string | null
  outlineReason?: string | null
}

export interface ItemUpdate {
  key: string
  state: ItemState | string
  note: string | null
  sources: SourceRef[]
  /** Why the agent proposes this change */
  reason?: string | null
}

export interface SectionPatch {
  id: number
  sectionId: number
  baseVersion: number
  summary: string
  newContent: string | null
  itemUpdates: ItemUpdate[]
  status: 'proposed' | 'accepted' | 'rejected' | 'superseded'
  createdAt: DateTime
  decidedBy: string | null
  decidedAt: DateTime | null
  origin?: 'assistant' | 'answers'
  /** Answers this change is based on */
  questionIds?: string[]
}

export interface ChatMessage {
  id: number
  sectionId: number
  role: 'user' | 'assistant'
  author: string
  content: string
  patchId: number | null
  createdAt: DateTime
}

export interface TaskItem {
  id: number
  projectId: number
  sectionId: number
  expertId: number
  title: string
  description: string
  status: 'open' | 'done'
  dueDate: DateOnly | null
  createdAt: DateTime
}

export interface AgentEvent {
  id: number
  projectId: number
  sectionId: number | null
  kind: EventKind
  message: string
  createdAt: DateTime
}

// ---------- View shapes ----------

export interface FileSummary {
  id: number
  projectId: number
  sectionId: number | null
  kind: 'rfp' | 'material'
  fileName: string
  contentType: string
  sizeBytes: number
  pageCount: number
  textLength: number
  uploadedBy: string
  createdAt: DateTime
}

export interface ProjectDetail {
  project: Project
  files: FileSummary[]
  sections: Section[]
  tasks: TaskItem[]
}

export interface SectionDetail {
  section: Section
  config: SectionConfig
  owner: Expert | null
  backups: Expert[]
  patches: SectionPatch[]
  messages: ChatMessage[]
  materials: FileSummary[]
}

export interface TaskView {
  task: TaskItem
  projectName: string
  sectionTitle: string
  expertName: string
}

export interface ChatResult {
  messages: ChatMessage[]
  patch: SectionPatch | null
}

export interface NewProject {
  name: string
  customer: string
  deadline?: DateOnly | null
  ownerName: string
  /** Start from this outline template instead of the generic default. */
  templateKey?: string | null
  /** Proposal output language (English | German | Czech); null = auto-detect from RFP. */
  language?: string | null
}

export interface LlmPing {
  ok: boolean
  model: string
  reply: string
  ms: number
}

// ---------- Playbooks (src/NoClue.Api/Data/Playbooks.cs) ----------

export interface RoutingRule {
  roles: string[]
  fallbackRoles: string[]
  skills: Record<string, number>
  prefer: string[]
  maxSectionsPerExpert: number
}

export interface ContributorRule extends RoutingRule {
  items: string[]
  why: string
}

export interface PlaybookInputs {
  rfp: string[]
  kb: string[]
  pastProjects: boolean
  sections: string[]
}

export interface Playbook {
  key: string
  title: string
  version: number
  learnedFrom: string
  owner: RoutingRule
  contributors: ContributorRule[]
  inputs: PlaybookInputs
  decisionItems: string[]
  body: string
  markdown: string
}

export interface AnalyzeResult {
  started: boolean
  reason?: string | null
}

export interface AcceptResult {
  patch: SectionPatch
  section: Section
}
