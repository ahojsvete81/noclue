import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import { Link, useNavigate } from 'react-router-dom'
import { api } from '../api/client'
import { outlineApi, tenderTypeLabel } from '../api/outline'
import type { Project } from '../api/types'
import { ArdelinLogo } from '../components/ArdelinLogo'
import { Button, Card, CardHeader, Empty, ErrorBox, Field, Icon, inputCls, Mono, ProjectStatusChip, Skeleton } from '../components/ui'
import { cx, daysLeft, formatDate, relTime } from '../lib'
import { usePersona } from '../persona'

export default function Projects() {
  const q = useQuery({ queryKey: ['projects'], queryFn: api.projects, refetchInterval: 10_000 })
  const projects = q.data ?? []

  return (
    <div className="grid grid-cols-1 gap-6 lg:grid-cols-[minmax(0,1fr)_360px]">
      <section>
        <div className="mb-5 flex items-end justify-between gap-4">
          <div>
            <h1 className="text-[26px] font-semibold tracking-[-0.02em]">Proposals</h1>
            <p className="text-muted">Upload an RFP, let the agent draft all 11 sections, and route the gaps to the right experts.</p>
          </div>
          {q.data && <Mono className="text-sm text-faint">{projects.length} total</Mono>}
        </div>

        <ErrorBox error={q.error} className="mb-4" />

        {q.isLoading ? (
          <div className="space-y-3">
            {[0, 1, 2].map((i) => (
              <Skeleton key={i} className="h-[84px]" />
            ))}
          </div>
        ) : projects.length === 0 && !q.error ? (
          <Card>
            <Empty art={<ArdelinLogo className="mb-2 w-52" />} title="No proposals yet">
              Create the first project on the right. You will then upload the customer RFP and start the analysis.
            </Empty>
          </Card>
        ) : (
          <div className="space-y-3">
            {projects.map((p) => (
              <ProjectRow key={p.id} p={p} />
            ))}
          </div>
        )}
      </section>

      <aside className="lg:pt-[68px]">
        <CreateProject />
      </aside>
    </div>
  )
}

function ProjectRow({ p }: { p: Project }) {
  const dl = daysLeft(p.deadline)
  return (
    <Link
      to={`/projects/${p.id}`}
      className="fade-in group flex items-center gap-4 rounded-xl border border-line bg-surface px-5 py-4 shadow-card transition hover:-translate-y-px hover:border-line-strong hover:shadow-pop"
    >
      <div className="grid size-10 shrink-0 place-items-center rounded-lg bg-sunken font-mono text-[13px] font-semibold text-muted">
        #{p.id}
      </div>
      <div className="min-w-0 flex-1">
        <div className="flex items-center gap-2">
          <span className="truncate text-[15px] font-semibold tracking-[-0.01em]">{p.name}</span>
          <ProjectStatusChip status={p.status} />
        </div>
        <div className="mt-0.5 flex flex-wrap items-center gap-x-3 text-[12.5px] text-muted">
          <span>{p.customer || 'No customer'}</span>
          <span className="text-faint">·</span>
          <span>Owner {p.ownerName || '—'}</span>
          <span className="text-faint">·</span>
          <span>Created {relTime(p.createdAt)}</span>
        </div>
      </div>
      <div className="hidden text-right sm:block">
        <div className="text-xs text-faint">Deadline</div>
        <div className="text-[13px] font-medium">{formatDate(p.deadline)}</div>
        {dl !== null && (
          <div className={cx('font-mono text-[11.5px]', dl < 0 ? 'text-red' : dl <= 7 ? 'text-amber' : 'text-muted')}>
            {dl < 0 ? `${-dl} d overdue` : dl === 0 ? 'today' : `${dl} d left`}
          </div>
        )}
      </div>
      <Icon name="arrow" className="size-4 text-faint transition group-hover:translate-x-0.5 group-hover:text-fg" />
    </Link>
  )
}

function CreateProject() {
  const { persona } = usePersona()
  const qc = useQueryClient()
  const nav = useNavigate()
  const [name, setName] = useState('')
  const [customer, setCustomer] = useState('')
  const [deadline, setDeadline] = useState('')
  const [owner, setOwner] = useState('')
  const [templateKey, setTemplateKey] = useState('')
  const templates = useQuery({ queryKey: ['outline-templates'], queryFn: outlineApi.templates })
  const chosen = templates.data?.find((t) => t.key === templateKey)

  const m = useMutation({
    mutationFn: () =>
      api.createProject({
        name: name.trim(),
        customer: customer.trim(),
        deadline: deadline || null,
        ownerName: (owner || persona.name).trim(),
        templateKey: templateKey || null,
      }),
    onSuccess: (p) => {
      qc.invalidateQueries({ queryKey: ['projects'] })
      nav(`/projects/${p.id}`)
    },
  })
  const del = useMutation({
    mutationFn: (key: string) => outlineApi.deleteTemplate(key),
    onSuccess: () => {
      setTemplateKey('')
      qc.invalidateQueries({ queryKey: ['outline-templates'] })
    },
  })
  const builtIn = (templates.data ?? []).filter((t) => t.builtIn)
  const saved = (templates.data ?? []).filter((t) => !t.builtIn)

  return (
    <Card>
      <CardHeader title="New proposal" icon="plus" sub="Starts from an outline template or the generic default; the outline follows the RFP" />
      <form
        className="space-y-3 p-4"
        onSubmit={(e) => {
          e.preventDefault()
          if (name.trim()) m.mutate()
        }}
      >
        <Field label="Project name">
          <input className={inputCls} value={name} onChange={(e) => setName(e.target.value)} placeholder="e.g. Citizen portal modernisation" required />
        </Field>
        <Field label="Customer">
          <input className={inputCls} value={customer} onChange={(e) => setCustomer(e.target.value)} placeholder="e.g. City of Rivermouth" />
        </Field>
        <div className="grid grid-cols-2 gap-3">
          <Field label="Deadline">
            <input type="date" className={inputCls} value={deadline} onChange={(e) => setDeadline(e.target.value)} />
          </Field>
          <Field label="Owner">
            <input className={inputCls} value={owner} onChange={(e) => setOwner(e.target.value)} placeholder={persona.name} />
          </Field>
        </div>
        <Field label="Outline template" hint={chosen ? undefined : 'Proposal Manager recognises the tender type from the RFP and starts from its template.'}>
          <select className={inputCls} value={templateKey} onChange={(e) => setTemplateKey(e.target.value)}>
            <option value="">Automatic (tender type from the RFP)</option>
            <optgroup label="Tender types">
              {builtIn.map((t) => (
                <option key={t.key} value={t.key}>
                  {t.title}
                </option>
              ))}
            </optgroup>
            {saved.length > 0 && (
              <optgroup label="Saved from proposals">
                {saved.map((t) => (
                  <option key={t.key} value={t.key}>
                    {t.title} · {tenderTypeLabel[t.tenderType] ?? t.tenderType}
                  </option>
                ))}
              </optgroup>
            )}
          </select>
        </Field>
        {chosen && (
          <div className="-mt-1 rounded-lg border border-line bg-sunken/50 px-3 py-2 text-[12px] text-muted">
            <div>{chosen.description}</div>
            <div className="mt-1 text-faint">
              {chosen.parts.length} parts
              {chosen.parts.some((x) => x.form === 'slides') && ` · ${chosen.parts.filter((x) => x.form === 'slides').length} as slides`}
              {!chosen.builtIn && chosen.createdBy && ` · saved by ${chosen.createdBy}`}
            </div>
            {!chosen.builtIn && (
              <button
                type="button"
                className="mt-1 cursor-pointer text-[11.5px] text-red hover:underline"
                onClick={() => del.mutate(chosen.key)}
                disabled={del.isPending}
              >
                Delete this template
              </button>
            )}
          </div>
        )}
        <ErrorBox error={m.error || templates.error || del.error} />
        <Button type="submit" variant="primary" className="w-full" loading={m.isPending} disabled={!name.trim()} icon="plus">
          Create project
        </Button>
      </form>
    </Card>
  )
}
