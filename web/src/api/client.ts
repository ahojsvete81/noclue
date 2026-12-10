import type {
  AcceptResult,
  AgentEvent,
  AnalyzeResult,
  ChatResult,
  Expert,
  FileSummary,
  KbDocument,
  KbProject,
  LlmPing,
  NewProject,
  Playbook,
  Project,
  RoutingRule,
  ProjectDetail,
  Section,
  SectionConfig,
  SectionDetail,
  SectionPatch,
  TaskView,
} from './types'

const BASE = '/api'
export const UNAUTHORIZED = 'noclue:unauthorized'

/** Backend builds may omit fields (e.g. decisionItems); fill every list so the UI can rely on them. */
function normRule<T extends Partial<RoutingRule>>(r: T | null | undefined): T & RoutingRule {
  return { ...(r ?? ({} as T)), roles: r?.roles ?? [], fallbackRoles: r?.fallbackRoles ?? [], skills: r?.skills ?? {}, prefer: r?.prefer ?? [], maxSectionsPerExpert: r?.maxSectionsPerExpert ?? 2 }
}
/** Reads a flow-style list (`key: [a, b]`) from the YAML front matter, for fields an older API build does not return. */
function frontMatterList(markdown: string | undefined, key: string): string[] {
  const m = new RegExp(String.raw`^${key}:\s*\[([^\]]*)\]`, 'm').exec(markdown ?? '')
  return m ? m[1]!.split(',').map((x) => x.trim().replace(/^['"]|['"]$/g, '')).filter(Boolean) : []
}
function normPlaybook(p: Playbook): Playbook {
  return {
    ...p,
    title: p.title ?? '',
    learnedFrom: p.learnedFrom ?? '',
    owner: normRule(p.owner),
    contributors: (p.contributors ?? []).map((c) => ({ ...normRule(c), items: c.items ?? [], why: c.why ?? '' })),
    inputs: { rfp: p.inputs?.rfp ?? [], kb: p.inputs?.kb ?? [], pastProjects: !!p.inputs?.pastProjects, sections: p.inputs?.sections ?? [] },
    decisionItems: p.decisionItems ?? frontMatterList(p.markdown, 'decisionItems'),
    body: p.body ?? '',
    markdown: p.markdown ?? '',
  }
}

export class ApiError extends Error {
  status: number
  constructor(status: number, message: string) {
    super(message)
    this.status = status
  }
}

export async function request<T>(method: string, path: string, body?: unknown): Promise<T> {
  const init: RequestInit = { method, headers: {} }
  if (body instanceof FormData) {
    init.body = body
  } else if (body !== undefined) {
    init.body = JSON.stringify(body)
    ;(init.headers as Record<string, string>)['Content-Type'] = 'application/json'
  }

  let res: Response
  try {
    res = await fetch(BASE + path, init)
  } catch {
    throw new ApiError(0, 'Cannot reach the Proposal Manager API. Is the backend running on port 5080?')
  }

  if (!res.ok) {
    // session expired / not signed in: the AuthGate listens and shows the sign-in screen
    if (res.status === 401 && !path.startsWith('/auth/')) window.dispatchEvent(new Event(UNAUTHORIZED))
    let message = `${res.status} ${res.statusText}`
    try {
      const text = await res.text()
      if (text) {
        try {
          const j = JSON.parse(text)
          message = j.detail || j.title || j.error || j.message || text
        } catch {
          message = text.slice(0, 300)
        }
      }
    } catch {
      /* ignore */
    }
    throw new ApiError(res.status, message)
  }

  if (res.status === 204) return undefined as T
  const text = await res.text()
  return (text ? JSON.parse(text) : undefined) as T
}

const get = <T>(p: string) => request<T>('GET', p)
const post = <T>(p: string, b?: unknown) => request<T>('POST', p, b ?? {})
const put = <T>(p: string, b: unknown) => request<T>('PUT', p, b)
const del = (p: string) => request<void>('DELETE', p)

function upload(path: string, file: File, uploadedBy: string) {
  const fd = new FormData()
  fd.append('file', file)
  fd.append('uploadedBy', uploadedBy)
  return request<FileSummary>('POST', path, fd)
}

export const api = {
  health: () => get<{ ok: boolean }>('/health'),

  // Access gate (one shared password, no user name)
  authMe: () => get<{ enabled: boolean; authenticated: boolean }>('/auth/me'),
  login: (password: string) => post<{ authenticated: boolean }>('/auth/login', { password }),
  logout: () => post<{ authenticated: boolean }>('/auth/logout'),
  llmPing: () => get<LlmPing>('/llm/ping'),

  // Projects
  projects: () => get<Project[]>('/projects'),
  createProject: (p: NewProject) => post<Project>('/projects', p),
  setProjectLanguage: (id: number, language: string | null) => put<Project>(`/projects/${id}/language`, { language }),
  project: (id: number) => get<ProjectDetail>(`/projects/${id}`),
  deleteProject: (id: number) => del(`/projects/${id}`),
  uploadRfp: (id: number, file: File, uploadedBy: string) => upload(`/projects/${id}/files`, file, uploadedBy),
  deleteFile: (id: number, fileId: number) => del(`/projects/${id}/files/${fileId}`),
  events: (id: number, after: number) => get<AgentEvent[]>(`/projects/${id}/events?after=${after}`),
  exportDocxUrl: (id: number) => `${BASE}/projects/${id}/export.docx`,
  exportPptxUrl: (id: number) => `${BASE}/projects/${id}/export.pptx`,
  analyzeProject: (id: number) => post<AnalyzeResult>(`/projects/${id}/analyze`),

  // Sections
  section: (id: number) => get<SectionDetail>(`/sections/${id}`),
  saveContent: (id: number, content: string, author: string, enforceOwner?: boolean) =>
    put<Section>(`/sections/${id}/content`, enforceOwner ? { content, author, enforceOwner: true } : { content, author }),
  uploadMaterial: (id: number, file: File, uploadedBy: string) => upload(`/sections/${id}/files`, file, uploadedBy),
  approveItem: (id: number, key: string, author: string) =>
    post<Section>(`/sections/${id}/items/${encodeURIComponent(key)}/approve`, { author }),
  answerQuestion: (id: number, qid: string, answer: string, author: string) =>
    post<Section>(`/sections/${id}/questions/${encodeURIComponent(qid)}/answer`, { answer, author }),
  assign: (id: number, expertId: number) => post<Section>(`/sections/${id}/assign`, { expertId }),
  approveSection: (id: number, author: string) => post<Section>(`/sections/${id}/approve`, { author }),
  /** Ask the agent to review pending answers now (202) */
  reviewAnswers: (id: number) => post<unknown>(`/sections/${id}/review-answers`),
  analyzeSection: (id: number) => post<AnalyzeResult>(`/sections/${id}/analyze`),
  chat: (id: number, message: string, author: string) => post<ChatResult>(`/sections/${id}/chat`, { author, message }),

  // Patches
  acceptPatch: (id: number, author: string) => post<AcceptResult>(`/patches/${id}/accept`, { author }),
  rejectPatch: (id: number, author: string) => post<SectionPatch>(`/patches/${id}/reject`, { author }),

  // Tasks
  tasks: (expertId?: number | null) => get<TaskView[]>(expertId ? `/tasks?expertId=${expertId}` : '/tasks'),
  taskDone: (id: number) => post<unknown>(`/tasks/${id}/done`),

  // Knowledge base
  experts: () => get<Expert[]>('/kb/experts'),
  createExpert: (e: Omit<Expert, 'id'> & { id?: number }) => post<Expert>('/kb/experts', e),
  updateExpert: (e: Expert) => put<Expert>(`/kb/experts/${e.id}`, e),
  deleteExpert: (id: number) => del(`/kb/experts/${id}`),

  kbProjects: () => get<KbProject[]>('/kb/projects'),
  createKbProject: (p: Omit<KbProject, 'id'> & { id?: number }) => post<KbProject>('/kb/projects', p),
  updateKbProject: (p: KbProject) => put<KbProject>(`/kb/projects/${p.id}`, p),
  deleteKbProject: (id: number) => del(`/kb/projects/${id}`),

  documents: () => get<KbDocument[]>('/kb/documents'),
  createDocument: (d: Omit<KbDocument, 'id'> & { id?: number }) => post<KbDocument>('/kb/documents', d),
  updateDocument: (d: KbDocument) => put<KbDocument>(`/kb/documents/${d.id}`, d),
  deleteDocument: (id: number) => del(`/kb/documents/${id}`),

  sectionConfigs: () => get<SectionConfig[]>('/kb/sections'),
  playbooks: () => get<Playbook[]>('/kb/playbooks').then((l) => (l ?? []).map(normPlaybook)),
  /** null when the section has no playbook (404) */
  playbook: (key: string) =>
    get<Playbook>(`/kb/playbooks/${encodeURIComponent(key)}`).then(normPlaybook, (e) => {
      if (e instanceof ApiError && e.status === 404) return null
      throw e
    }),
  savePlaybook: (key: string, markdown: string) => put<Playbook>(`/kb/playbooks/${encodeURIComponent(key)}`, { markdown }).then(normPlaybook),

  updateSectionConfig: (c: SectionConfig) => put<SectionConfig>(`/kb/sections/${encodeURIComponent(c.key)}`, c),
}
