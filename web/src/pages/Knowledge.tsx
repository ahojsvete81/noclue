import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useEffect, useState, type ReactNode } from 'react'
import { useSearchParams } from 'react-router-dom'
import { api } from '../api/client'
import type { Expert, KbDocument, Playbook, SectionConfig } from '../api/types'
import { PlaybookBody, RoutingSummary } from '../components/Playbook'
import { Avatar, Button, Card, Chip, Empty, ErrorBox, Field, FillModeTag, Icon, inputCls, Mono, Skeleton } from '../components/ui'
import { cx, formatDate, humanize } from '../lib'
import { usePersona } from '../persona'

const tabs = [
  { key: 'experts', label: 'Experts' },
  { key: 'projects', label: 'Past projects' },
  { key: 'documents', label: 'Documents' },
  { key: 'sections', label: 'Section configuration' },
  { key: 'playbooks', label: 'Agent playbooks' },
] as const
type TabKey = (typeof tabs)[number]['key']

const ROLES = [
  'bid_manager',
  'solution_architect',
  'project_manager',
  'security_architect',
  'cloud_architect',
  'legal_counsel',
  'commercial_controller',
  'presales_consultant',
  'delivery_lead',
]
const WINNING = 'winning-section'
const DOC_TYPES = ['reference', 'terms', 'certificate', 'method', 'company_profile', 'rate_card', 'template', 'cv', 'fact', WINNING]
const LANGS = ['en', 'de', 'cs', 'sk', 'pl']

function loadTab(): TabKey {
  try {
    const t = localStorage.getItem('noclue.kbTab') as TabKey | null
    if (t && tabs.some((x) => x.key === t)) return t
  } catch {
    /* ignore */
  }
  return 'experts'
}

export default function Knowledge() {
  const [params, setParams] = useSearchParams()
  const urlTab = params.get('tab') as TabKey | null
  const [tab, setTabState] = useState<TabKey>(() => (urlTab && tabs.some((x) => x.key === urlTab) ? urlTab : loadTab()))
  const setTab = (t: TabKey) => {
    setTabState(t)
    if (params.has('tab')) setParams({}, { replace: true })
    try {
      localStorage.setItem('noclue.kbTab', t)
    } catch {
      /* ignore */
    }
  }

  return (
    <div>
      <div className="mb-4">
        <h1 className="text-[26px] font-semibold tracking-[-0.02em]">Knowledge base</h1>
        <p className="text-muted">Company-wide sources the agent draws on in every project: people, references, documents and the proposal template.</p>
      </div>
      <div className="mb-5 flex gap-1 border-b border-line">
        {tabs.map((t) => (
          <button
            key={t.key}
            onClick={() => setTab(t.key)}
            className={cx(
              '-mb-px cursor-pointer border-b-2 px-3 py-2 text-[13.5px] font-medium transition',
              tab === t.key ? 'border-violet text-fg' : 'border-transparent text-muted hover:text-fg',
            )}
          >
            {t.label}
          </button>
        ))}
      </div>
      {tab === 'experts' && <ExpertsTab />}
      {tab === 'projects' && <ProjectsTab />}
      {tab === 'documents' && <DocumentsTab />}
      {tab === 'sections' && <SectionsTab />}
      {tab === 'playbooks' && <PlaybooksTab initialKey={params.get('key')} />}
    </div>
  )
}

// ---------- shared table bits ----------

function Table({ head, children, minW = 900 }: { head: ReactNode[]; children: ReactNode; minW?: number }) {
  return (
    <Card className="overflow-hidden">
      <div className="overflow-x-auto">
        <table className="w-full text-left text-[13px]" style={{ minWidth: minW }}>
          <thead>
            <tr className="border-b border-line bg-sunken/50 text-[11px] uppercase tracking-[0.06em] text-faint">
              {head.map((h, i) => (
                <th key={i} className="px-4 py-2.5 font-medium">
                  {h}
                </th>
              ))}
            </tr>
          </thead>
          <tbody className="divide-y divide-line">{children}</tbody>
        </table>
      </div>
    </Card>
  )
}

function Loading() {
  return (
    <div className="space-y-2">
      {[0, 1, 2, 3].map((i) => (
        <Skeleton key={i} className="h-12" />
      ))}
    </div>
  )
}

function Drawer({ title, onClose, children }: { title: string; onClose: () => void; children: ReactNode }) {
  return (
    <div className="fixed inset-0 z-40 flex justify-end bg-black/25 backdrop-blur-[2px]" onClick={onClose}>
      <div className="drawer-in flex h-full w-full max-w-[460px] flex-col border-l border-line bg-surface shadow-pop" onClick={(e) => e.stopPropagation()}>
        <div className="flex items-center border-b border-line px-5 py-3.5">
          <div className="flex-1 text-[15px] font-semibold">{title}</div>
          <Button variant="ghost" size="sm" icon="x" onClick={onClose} aria-label="Close" />
        </div>
        <div className="scroll-thin flex-1 overflow-y-auto p-5">{children}</div>
      </div>
    </div>
  )
}

const csv = (s: string) =>
  s
    .split(',')
    .map((x) => x.trim())
    .filter(Boolean)

// ---------- Experts ----------

function ExpertsTab() {
  const { experts, expertsLoading } = usePersona()
  const [edit, setEdit] = useState<Expert | 'new' | null>(null)
  return (
    <>
      <div className="mb-3 flex items-center justify-between">
        <Mono className="text-sm text-faint">{experts.length} experts</Mono>
        <Button variant="primary" size="sm" icon="plus" onClick={() => setEdit('new')}>
          New expert
        </Button>
      </div>
      {expertsLoading ? (
        <Loading />
      ) : experts.length === 0 ? (
        <Card>
          <Empty icon="user" title="No experts yet" />
        </Card>
      ) : (
        <Table head={['Name', 'Role', 'Team · location', 'Skills', 'Languages', 'Allocation', 'Available']} minW={1080}>
          {experts.map((e) => (
            <tr key={e.id} className="cursor-pointer transition hover:bg-sunken/60" onClick={() => setEdit(e)}>
              <td className="px-4 py-2.5">
                <div className="flex items-center gap-2.5">
                  <Avatar name={e.name} />
                  <div>
                    <div className="font-medium">{e.name}</div>
                    <div className="text-[11.5px] text-muted">{e.email}</div>
                  </div>
                </div>
              </td>
              <td className="px-4 py-2.5">
                <div>{e.roleTitle || humanize(e.role)}</div>
                <Mono className="text-[11px] text-faint">{e.role}</Mono>
              </td>
              <td className="px-4 py-2.5 text-muted">
                {e.team}
                {e.location && <> · {e.location}</>}
              </td>
              <td className="max-w-[320px] px-4 py-2.5">
                <div className="flex flex-wrap gap-1">
                  {e.skills.map((s) => (
                    <span key={s.skill} className="inline-flex items-center gap-1 rounded-md bg-sunken px-1.5 py-0.5 font-mono text-[11px] text-fg/80 ring-1 ring-line">
                      {s.skill}
                      <span className="flex gap-px">
                        {[1, 2, 3].map((l) => (
                          <span key={l} className={cx('size-1 rounded-full', l <= s.level ? 'bg-teal' : 'bg-line-strong')} />
                        ))}
                      </span>
                    </span>
                  ))}
                </div>
              </td>
              <td className="px-4 py-2.5 text-muted">{e.languages.join(', ')}</td>
              <td className="px-4 py-2.5">
                <div className="flex items-center gap-2">
                  <div className="h-1.5 w-16 overflow-hidden rounded-full bg-track">
                    <div className={cx('h-full rounded-full', e.allocationPct > 80 ? 'bg-amber' : 'bg-teal')} style={{ width: `${e.allocationPct}%` }} />
                  </div>
                  <Mono className="text-xs">{e.allocationPct}%</Mono>
                </div>
              </td>
              <td className="px-4 py-2.5 text-muted">{e.availableFrom ? formatDate(e.availableFrom) : 'now'}</td>
            </tr>
          ))}
        </Table>
      )}
      {edit && <ExpertForm expert={edit === 'new' ? null : edit} onClose={() => setEdit(null)} />}
    </>
  )
}

function ExpertForm({ expert, onClose }: { expert: Expert | null; onClose: () => void }) {
  const qc = useQueryClient()
  const [f, setF] = useState({
    name: expert?.name ?? '',
    role: expert?.role ?? 'solution_architect',
    roleTitle: expert?.roleTitle ?? '',
    team: expert?.team ?? '',
    location: expert?.location ?? '',
    email: expert?.email ?? '',
    languages: expert?.languages.join(', ') ?? '',
    skills: expert?.skills.map((s) => `${s.skill}:${s.level}`).join(', ') ?? '',
    allocationPct: expert?.allocationPct ?? 0,
    availableFrom: expert?.availableFrom ?? '',
    bio: expert?.bio ?? '',
  })
  const set = <K extends keyof typeof f>(k: K, v: (typeof f)[K]) => setF((x) => ({ ...x, [k]: v }))

  const save = useMutation({
    mutationFn: () => {
      const body = {
        name: f.name.trim(),
        role: f.role,
        roleTitle: f.roleTitle.trim() || humanize(f.role),
        team: f.team.trim(),
        location: f.location.trim(),
        email: f.email.trim(),
        languages: csv(f.languages),
        skills: csv(f.skills).map((s) => {
          const [skill, level] = s.split(':')
          return { skill: skill!.trim(), level: Math.min(3, Math.max(1, Number(level) || 1)) }
        }),
        allocationPct: Math.min(100, Math.max(0, Number(f.allocationPct) || 0)),
        availableFrom: f.availableFrom || null,
        bio: f.bio,
      }
      return expert ? api.updateExpert({ ...body, id: expert.id }) : api.createExpert({ ...body, id: 0 })
    },
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: ['experts'] })
      onClose()
    },
  })
  const del = useMutation({
    mutationFn: () => api.deleteExpert(expert!.id),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: ['experts'] })
      onClose()
    },
  })

  return (
    <Drawer title={expert ? `Edit ${expert.name}` : 'New expert'} onClose={onClose}>
      <form
        className="space-y-3"
        onSubmit={(e) => {
          e.preventDefault()
          save.mutate()
        }}
      >
        <Field label="Name">
          <input className={inputCls} value={f.name} onChange={(e) => set('name', e.target.value)} required />
        </Field>
        <div className="grid grid-cols-2 gap-3">
          <Field label="Role">
            <select className={inputCls} value={f.role} onChange={(e) => set('role', e.target.value)}>
              {ROLES.map((r) => (
                <option key={r} value={r}>
                  {humanize(r)}
                </option>
              ))}
            </select>
          </Field>
          <Field label="Role title">
            <input className={inputCls} value={f.roleTitle} onChange={(e) => set('roleTitle', e.target.value)} placeholder={humanize(f.role)} />
          </Field>
          <Field label="Team">
            <input className={inputCls} value={f.team} onChange={(e) => set('team', e.target.value)} />
          </Field>
          <Field label="Location">
            <input className={inputCls} value={f.location} onChange={(e) => set('location', e.target.value)} />
          </Field>
        </div>
        <Field label="Email">
          <input type="email" className={inputCls} value={f.email} onChange={(e) => set('email', e.target.value)} />
        </Field>
        <Field label="Skills" hint="Comma separated skill:level (1–3), e.g. delivery.planning:3, delivery.agile:2">
          <input className={cx(inputCls, 'font-mono text-[12.5px]')} value={f.skills} onChange={(e) => set('skills', e.target.value)} />
        </Field>
        <Field label="Languages" hint="Comma separated">
          <input className={inputCls} value={f.languages} onChange={(e) => set('languages', e.target.value)} />
        </Field>
        <div className="grid grid-cols-2 gap-3">
          <Field label="Allocation %">
            <input type="number" min={0} max={100} className={inputCls} value={f.allocationPct} onChange={(e) => set('allocationPct', Number(e.target.value))} />
          </Field>
          <Field label="Available from">
            <input type="date" className={inputCls} value={f.availableFrom} onChange={(e) => set('availableFrom', e.target.value)} />
          </Field>
        </div>
        <Field label="Bio">
          <textarea rows={4} className={inputCls} value={f.bio} onChange={(e) => set('bio', e.target.value)} />
        </Field>
        <ErrorBox error={save.error || del.error} />
        <div className="flex items-center gap-2 pt-2">
          <Button type="submit" variant="primary" loading={save.isPending} icon="check">
            {expert ? 'Save changes' : 'Create expert'}
          </Button>
          <Button type="button" variant="ghost" onClick={onClose}>
            Cancel
          </Button>
          {expert && (
            <Button type="button" variant="danger" className="ml-auto" icon="trash" loading={del.isPending} onClick={() => confirm(`Delete ${expert.name}?`) && del.mutate()}>
              Delete
            </Button>
          )}
        </div>
      </form>
    </Drawer>
  )
}

// ---------- Past projects ----------

function ProjectsTab() {
  const q = useQuery({ queryKey: ['kbProjects'], queryFn: api.kbProjects })
  const { expertById } = usePersona()
  const list = q.data ?? []
  if (q.isLoading) return <Loading />
  return (
    <>
      <ErrorBox error={q.error} className="mb-3" />
      <div className="mb-3">
        <Mono className="text-sm text-faint">{list.length} past projects</Mono>
      </div>
      {list.length === 0 ? (
        <Card>
          <Empty icon="book" title="No past projects" />
        </Card>
      ) : (
        <Table head={['Project', 'Customer · industry', 'Year', 'Technologies', 'Team', 'Outcome', 'Reference']} minW={1080}>
          {list.map((p) => (
            <tr key={p.id} className="align-top">
              <td className="max-w-[320px] px-4 py-2.5">
                <div className="font-medium">{p.name}</div>
                <div className="line-clamp-2 text-[12px] text-muted" title={p.summary}>
                  {p.summary}
                </div>
              </td>
              <td className="px-4 py-2.5">
                <div>{p.customer}</div>
                <div className="text-[12px] text-muted">{p.industry}</div>
              </td>
              <td className="px-4 py-2.5">
                <Mono>{p.year}</Mono>
              </td>
              <td className="max-w-[220px] px-4 py-2.5">
                <div className="flex flex-wrap gap-1">
                  {p.technologies.map((t) => (
                    <span key={t} className="rounded bg-sunken px-1.5 py-0.5 text-[11px] text-fg/80 ring-1 ring-line">
                      {t}
                    </span>
                  ))}
                </div>
              </td>
              <td className="px-4 py-2.5">
                <div className="flex -space-x-1.5">
                  {p.expertIds.map((id) => {
                    const ex = expertById(id)
                    return <Avatar key={id} name={ex?.name ?? '?'} className="size-6 text-[9px] ring-2 ring-surface" />
                  })}
                </div>
              </td>
              <td className="max-w-[220px] px-4 py-2.5 text-[12.5px] text-muted">{p.outcome}</td>
              <td className="px-4 py-2.5">{p.referenceApproved ? <Chip tone="teal">Approved</Chip> : <Chip>Not approved</Chip>}</td>
            </tr>
          ))}
        </Table>
      )}
    </>
  )
}

// ---------- Documents ----------

function DocumentsTab() {
  const q = useQuery({ queryKey: ['documents'], queryFn: api.documents })
  const [edit, setEdit] = useState<KbDocument | 'new' | null>(null)
  const list = q.data ?? []
  if (q.isLoading) return <Loading />
  return (
    <>
      <ErrorBox error={q.error} className="mb-3" />
      <div className="mb-3 flex items-center justify-between">
        <Mono className="text-sm text-faint">{list.length} documents</Mono>
        <Button variant="primary" size="sm" icon="plus" onClick={() => setEdit('new')}>
          New document
        </Button>
      </div>
      {list.length === 0 ? (
        <Card>
          <Empty icon="file" title="No documents" />
        </Card>
      ) : (
        <Table head={['Title', 'Type', 'Tags', 'Owner', 'Valid until', 'Status']}>
          {list.map((d) => {
            const expired = d.validUntil ? new Date(d.validUntil) < new Date() : false
            return (
              <tr key={d.id} className="cursor-pointer transition hover:bg-sunken/60" onClick={() => setEdit(d)}>
                <td className="w-[38%] min-w-[280px] max-w-[440px] px-4 py-3">
                  <div className="flex items-start gap-2.5">
                    <div className="mt-0.5 grid size-7 shrink-0 place-items-center rounded-md bg-sunken text-faint ring-1 ring-line">
                      <Icon name="file" className="size-3.5" />
                    </div>
                    <div className="min-w-0 max-w-[400px]">
                      <div className="truncate font-medium">{d.title}</div>
                      <div className="truncate text-[12px] text-muted">{d.content.replace(/^#+\s*/gm, '').slice(0, 160)}</div>
                    </div>
                  </div>
                </td>
                <td className="whitespace-nowrap px-4 py-3">
                  <Mono className="text-[12px] text-muted">{d.type}</Mono>
                  {d.type === WINNING && (
                    <div className="mt-0.5 text-[11.5px] text-faint">
                      {d.sectionKey || 'no section type'} · {d.language || '?'}
                    </div>
                  )}
                </td>
                <td className="px-4 py-3">
                  <div className="flex flex-wrap gap-1">
                    {d.tags.map((t) => (
                      <span key={t} className="rounded bg-sunken px-1.5 py-0.5 text-[11px] text-muted ring-1 ring-line">
                        {t}
                      </span>
                    ))}
                  </div>
                </td>
                <td className="px-4 py-3 text-muted">{d.owner}</td>
                <td className={cx('whitespace-nowrap px-4 py-3', expired ? 'text-red' : 'text-muted')}>{d.validUntil ? formatDate(d.validUntil) : '—'}</td>
                <td className="px-4 py-3">
                  {expired ? <Chip tone="red">Expired</Chip> : d.approved ? <Chip tone="teal">Approved</Chip> : <Chip tone="amber">Draft</Chip>}
                </td>
              </tr>
            )
          })}
        </Table>
      )}
      {edit && <DocumentForm doc={edit === 'new' ? null : edit} onClose={() => setEdit(null)} />}
    </>
  )
}

function DocumentForm({ doc, onClose }: { doc: KbDocument | null; onClose: () => void }) {
  const qc = useQueryClient()
  const [f, setF] = useState({
    title: doc?.title ?? '',
    type: doc?.type ?? 'reference',
    tags: doc?.tags.join(', ') ?? '',
    owner: doc?.owner ?? '',
    validUntil: doc?.validUntil ?? '',
    approved: doc?.approved ?? true,
    content: doc?.content ?? '',
    sectionKey: doc?.sectionKey ?? '',
    language: doc?.language ?? 'en',
    whyWon: doc?.whyWon ?? '',
  })
  const winning = f.type === WINNING
  const cfgQ = useQuery({ queryKey: ['sectionConfigs'], queryFn: api.sectionConfigs, enabled: winning })
  const set = <K extends keyof typeof f>(k: K, v: (typeof f)[K]) => setF((x) => ({ ...x, [k]: v }))
  const done = () => {
    qc.invalidateQueries({ queryKey: ['documents'] })
    onClose()
  }
  const save = useMutation({
    mutationFn: () => {
      const body = {
        title: f.title.trim(),
        type: f.type,
        tags: csv(f.tags),
        owner: f.owner.trim(),
        validUntil: f.validUntil || null,
        approved: f.approved,
        content: f.content,
        sectionKey: winning ? f.sectionKey || null : null,
        language: winning ? f.language || null : null,
        whyWon: winning ? f.whyWon.trim() || null : null,
      }
      // ...doc keeps what this form does not edit (where an entry approved from an uploaded document came from)
      return doc ? api.updateDocument({ ...doc, ...body, id: doc.id }) : api.createDocument({ ...body, id: 0 })
    },
    onSuccess: done,
  })
  const del = useMutation({ mutationFn: () => api.deleteDocument(doc!.id), onSuccess: done })

  return (
    <Drawer title={doc ? 'Edit document' : 'New document'} onClose={onClose}>
      <form
        className="space-y-3"
        onSubmit={(e) => {
          e.preventDefault()
          save.mutate()
        }}
      >
        <Field label="Title">
          <input className={inputCls} value={f.title} onChange={(e) => set('title', e.target.value)} required />
        </Field>
        <div className="grid grid-cols-2 gap-3">
          <Field label="Type">
            <select className={inputCls} value={f.type} onChange={(e) => set('type', e.target.value)}>
              {[...new Set([...DOC_TYPES, f.type])].map((t) => (
                <option key={t} value={t}>
                  {humanize(t)}
                </option>
              ))}
            </select>
          </Field>
          <Field label="Owner">
            <input className={inputCls} value={f.owner} onChange={(e) => set('owner', e.target.value)} />
          </Field>
          <Field label="Valid until">
            <input type="date" className={inputCls} value={f.validUntil} onChange={(e) => set('validUntil', e.target.value)} />
          </Field>
          <Field label="Status">
            <label className="flex h-[38px] items-center gap-2 text-[13.5px]">
              <input type="checkbox" checked={f.approved} onChange={(e) => set('approved', e.target.checked)} className="accent-[var(--teal)]" />
              Approved for use
            </label>
          </Field>
        </div>
        {winning && (
          <div className="space-y-3 rounded-lg bg-sunken/60 p-3 ring-1 ring-line">
            <p className="text-[12.5px] text-muted">
              A section of a proposal we won. The drafter gets the nearest one or two of the same section type as a pattern for structure and tone. It is
              never searched, cited or used as a source of facts or figures.
            </p>
            <div className="grid grid-cols-2 gap-3">
              <Field label="Section type">
                <select className={inputCls} value={f.sectionKey} onChange={(e) => set('sectionKey', e.target.value)} required>
                  <option value="">Choose…</option>
                  {[...new Set([...(cfgQ.data ?? []).map((c) => c.key), ...(f.sectionKey ? [f.sectionKey] : [])])].map((k) => (
                    <option key={k} value={k}>
                      {cfgQ.data?.find((c) => c.key === k)?.title ?? k}
                    </option>
                  ))}
                </select>
              </Field>
              <Field label="Language">
                <select className={inputCls} value={f.language} onChange={(e) => set('language', e.target.value)}>
                  {[...new Set([...LANGS, f.language])].map((l) => (
                    <option key={l} value={l}>
                      {l}
                    </option>
                  ))}
                </select>
              </Field>
            </div>
            <Field label="Why it won">
              <input className={inputCls} value={f.whyWon} onChange={(e) => set('whyWon', e.target.value)} placeholder="One sentence: what the evaluators valued" />
            </Field>
          </div>
        )}
        <Field label="Tags" hint="Comma separated; matched against section knowledge tags">
          <input className={inputCls} value={f.tags} onChange={(e) => set('tags', e.target.value)} />
        </Field>
        <Field label="Content (markdown)">
          <textarea rows={14} className={cx(inputCls, 'font-mono text-[12.5px]')} value={f.content} onChange={(e) => set('content', e.target.value)} />
        </Field>
        <ErrorBox error={save.error || del.error} />
        <div className="flex items-center gap-2 pt-2">
          <Button type="submit" variant="primary" loading={save.isPending} icon="check">
            {doc ? 'Save changes' : 'Create document'}
          </Button>
          <Button type="button" variant="ghost" onClick={onClose}>
            Cancel
          </Button>
          {doc && (
            <Button type="button" variant="danger" className="ml-auto" icon="trash" loading={del.isPending} onClick={() => confirm(`Delete "${doc.title}"?`) && del.mutate()}>
              Delete
            </Button>
          )}
        </div>
      </form>
    </Drawer>
  )
}

// ---------- Section configuration ----------

function SectionsTab() {
  const q = useQuery({ queryKey: ['sectionConfigs'], queryFn: api.sectionConfigs })
  const list = [...(q.data ?? [])].sort((a, b) => a.order - b.order)
  if (q.isLoading) return <Loading />
  return (
    <>
      <ErrorBox error={q.error} className="mb-3" />
      {list.length === 0 ? (
        <Card>
          <Empty icon="grid" title="No section configuration" />
        </Card>
      ) : (
        <div className="grid gap-4 md:grid-cols-2 xl:grid-cols-3">
          {list.map((c) => {
            const totalW = c.checklist.reduce((a, i) => a + Math.max(1, i.weight), 0)
            return (
              <Card key={c.key} className="flex flex-col">
                <div className="flex items-start gap-3 border-b border-line px-4 py-3">
                  <span className="grid h-7 min-w-7 place-items-center rounded-md bg-sunken px-1.5 font-mono text-[12.5px] font-semibold text-muted">{c.number}</span>
                  <div className="min-w-0 flex-1">
                    <div className="font-semibold">{c.title}</div>
                    <div className="text-[12px] text-muted">{c.content}</div>
                  </div>
                  <FillModeTag mode={c.fillMode} />
                </div>
                <div className="space-y-2.5 px-4 py-3 text-[12.5px]">
                  <div className="flex items-center gap-2">
                    <span className="w-20 shrink-0 text-faint">Owner role</span>
                    <Chip tone="amber">{humanize(c.ownerRole)}</Chip>
                  </div>
                  <div className="flex items-start gap-2">
                    <span className="w-20 shrink-0 pt-0.5 text-faint">Skills</span>
                    <div className="flex flex-wrap gap-1">
                      {c.requiredSkills.map((s) => (
                        <span key={s} className="rounded bg-sunken px-1.5 py-0.5 font-mono text-[11px] ring-1 ring-line">
                          {s}
                        </span>
                      ))}
                    </div>
                  </div>
                  {c.knowledgeTags.length > 0 && (
                    <div className="flex items-start gap-2">
                      <span className="w-20 shrink-0 pt-0.5 text-faint">KB tags</span>
                      <div className="flex flex-wrap gap-1">
                        {c.knowledgeTags.map((s) => (
                          <span key={s} className="rounded bg-violet-soft px-1.5 py-0.5 text-[11px] text-violet">
                            {s}
                          </span>
                        ))}
                      </div>
                    </div>
                  )}
                  <div className="flex items-start gap-2">
                    <span className="w-20 shrink-0 text-faint">Filled by</span>
                    <span className="text-muted">{c.filledBy}</span>
                  </div>
                  {c.dependsOn.length > 0 && (
                    <div className="flex items-start gap-2">
                      <span className="w-20 shrink-0 text-faint">Depends on</span>
                      <span className="font-mono text-[11.5px] text-muted">{c.dependsOn.join(', ')}</span>
                    </div>
                  )}
                </div>
                <div className="mt-auto border-t border-line px-4 py-3">
                  <div className="mb-1.5 text-[11px] font-medium uppercase tracking-[0.06em] text-faint">Checklist · weight {totalW}</div>
                  <ul className="space-y-1">
                    {c.checklist.map((i) => (
                      <li key={i.key} className="flex items-center gap-2 text-[12.5px]">
                        <span className="h-1.5 rounded-full bg-teal/70" style={{ width: `${(Math.max(1, i.weight) / totalW) * 80}px` }} />
                        <span className="flex-1">{i.text}</span>
                        <Mono className="text-[11px] text-faint">×{i.weight}</Mono>
                      </li>
                    ))}
                  </ul>
                </div>
              </Card>
            )
          })}
        </div>
      )}
    </>
  )
}

// ---------- Playbooks ----------

function playbookTemplate(c: SectionConfig) {
  const skills = c.requiredSkills.map((s) => `${s}: 2`).join(', ')
  const rows = c.checklist.map((i) => `| ${i.key} | | | |`).join('\n')
  return [
    '---',
    `key: ${c.key}`,
    `title: ${c.title}`,
    'version: 1',
    'learnedFrom: "Hand-written in Proposal Manager"',
    'owner:',
    `  roles: [${c.ownerRole}]`,
    '  fallbackRoles: []',
    `  skills: { ${skills} }`,
    '  prefer: [same_industry, same_technology, free_capacity, rfp_language]',
    '  maxSectionsPerExpert: 2',
    'contributors: []',
    'decisionItems: []',
    'inputs:',
    '  rfp: []',
    `  kb: [${c.knowledgeTags.join(', ')}]`,
    '  pastProjects: true',
    `  sections: [${c.dependsOn.join(', ')}]`,
    '---',
    '',
    '## Purpose',
    '',
    '## Output structure',
    '',
    '## Where to look',
    '',
    '## How to rate each item',
    '',
    '| Item | Sourced when | Drafted when | Missing when |',
    '|---|---|---|---|',
    rows,
    '',
    '## Questions to ask',
    '',
    '## Quality bar and pitfalls',
    '',
    '## Working with the expert',
    '',
  ].join('\n')
}

function PlaybooksTab({ initialKey }: { initialKey: string | null }) {
  const cfgQ = useQuery({ queryKey: ['sectionConfigs'], queryFn: api.sectionConfigs })
  const pbQ = useQuery({ queryKey: ['playbooks'], queryFn: api.playbooks })
  const [sel, setSel] = useState<string | null>(initialKey)

  if (cfgQ.isLoading || pbQ.isLoading) return <Loading />
  const configs = [...(cfgQ.data ?? [])].sort((a, b) => a.order - b.order)
  const books = new Map((pbQ.data ?? []).map((p) => [p.key, p]))
  const key = sel ?? configs.find((c) => books.has(c.key))?.key ?? configs[0]?.key ?? null
  const cfg = configs.find((c) => c.key === key)
  const withBook = configs.filter((c) => books.has(c.key)).length

  return (
    <>
      <ErrorBox error={cfgQ.error || pbQ.error} className="mb-3" />
      <div className="grid grid-cols-1 items-start gap-5 lg:grid-cols-[300px_minmax(0,1fr)]">
        <Card className="overflow-hidden">
          <div className="flex items-center justify-between border-b border-line px-4 py-2.5">
            <span className="text-[13px] font-semibold">Sections</span>
            <Mono className="text-xs text-faint">
              {withBook}/{configs.length} with playbook
            </Mono>
          </div>
          <ul className="divide-y divide-line">
            {configs.map((c) => {
              const pb = books.get(c.key)
              return (
                <li key={c.key}>
                  <button
                    onClick={() => setSel(c.key)}
                    className={cx(
                      'flex w-full cursor-pointer items-center gap-2.5 px-4 py-2.5 text-left transition',
                      key === c.key ? 'bg-violet-soft/50' : 'hover:bg-sunken/60',
                    )}
                  >
                    <span className="w-6 shrink-0 font-mono text-[12px] text-muted">{c.number}</span>
                    <span className={cx('min-w-0 flex-1 truncate text-[13px]', key === c.key && 'font-medium')}>{c.title}</span>
                    {pb ? <Chip tone="teal">v{pb.version}</Chip> : <Chip>Missing</Chip>}
                  </button>
                </li>
              )
            })}
          </ul>
        </Card>
        {cfg ? (
          <PlaybookDetail key={cfg.key} cfg={cfg} pb={books.get(cfg.key) ?? null} />
        ) : (
          <Card>
            <Empty icon="book" title="No sections configured" />
          </Card>
        )}
      </div>
    </>
  )
}

function PlaybookDetail({ cfg, pb }: { cfg: SectionConfig; pb: Playbook | null }) {
  const qc = useQueryClient()
  const [editing, setEditing] = useState(false)
  const [text, setText] = useState('')
  const [savedAt, setSavedAt] = useState<number | null>(null)
  useEffect(() => {
    if (!savedAt) return
    const t = setTimeout(() => setSavedAt(null), 2500)
    return () => clearTimeout(t)
  }, [savedAt])

  const save = useMutation({
    mutationFn: () => api.savePlaybook(cfg.key, text),
    onSuccess: (updated) => {
      qc.setQueryData(['playbook', cfg.key], updated)
      qc.invalidateQueries({ queryKey: ['playbooks'] })
      setEditing(false)
      setSavedAt(Date.now())
    },
  })
  const startEdit = () => {
    setText(pb?.markdown ?? playbookTemplate(cfg))
    save.reset()
    setEditing(true)
  }

  return (
    <Card>
      <div className="flex flex-wrap items-start gap-3 border-b border-line px-5 py-3.5">
        <div className="min-w-0 flex-1">
          <div className="flex flex-wrap items-center gap-2">
            <span className="font-mono text-[13px] text-muted">{cfg.number}</span>
            <span className="text-[16px] font-semibold tracking-[-0.01em]">{pb?.title || cfg.title}</span>
            {pb ? <Chip tone="teal">Version {pb.version}</Chip> : <Chip tone="amber">No playbook</Chip>}
            {savedAt && <Chip tone="tealSolid">Saved</Chip>}
          </div>
          <div className="mt-0.5 font-mono text-[11.5px] text-faint">Playbooks/{cfg.key}.md</div>
        </div>
        {editing ? (
          <div className="flex gap-2">
            <Button size="sm" variant="ghost" onClick={() => setEditing(false)} disabled={save.isPending}>
              Cancel
            </Button>
            <Button size="sm" variant="primary" icon="check" loading={save.isPending} onClick={() => save.mutate()} disabled={!text.trim() || text === pb?.markdown}>
              Save
            </Button>
          </div>
        ) : (
          <Button size="sm" icon={pb ? 'edit' : 'plus'} onClick={startEdit}>
            {pb ? 'Edit' : 'Create playbook'}
          </Button>
        )}
      </div>
      <div className="p-5">
        {save.error ? <ErrorBox error={save.error} className="mb-3" /> : null}
        {editing ? (
          <>
            <p className="mb-2 text-[12.5px] text-muted">
              Whole file: YAML front matter (routing, inputs, decision items) between <code className="font-mono">---</code> lines, then the
              markdown body given to the drafter and the assistant.
            </p>
            <textarea
              className={cx(inputCls, 'min-h-[560px] resize-y font-mono text-[12.5px] leading-[1.6]')}
              value={text}
              onChange={(e) => setText(e.target.value)}
              spellCheck={false}
              autoFocus
            />
          </>
        ) : pb ? (
          <div className="grid grid-cols-1 gap-6 xl:grid-cols-[minmax(0,1fr)_340px]">
            <div className="order-2 xl:order-1">
              <PlaybookBody pb={pb} />
            </div>
            <div className="order-1 xl:order-2">
              <div className="mb-2 text-[11px] font-medium uppercase tracking-[0.06em] text-faint">Routing</div>
              <RoutingSummary pb={pb} checklist={cfg.checklist} />
            </div>
          </div>
        ) : (
          <Empty icon="book" title="This section has no playbook yet">
            Without a playbook the agent drafts from the section configuration only and sends all questions to the owner. Create one from the
            template.
          </Empty>
        )}
      </div>
    </Card>
  )
}
