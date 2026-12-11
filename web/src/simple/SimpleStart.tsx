import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useRef, useState } from 'react'
import { Link, useNavigate } from 'react-router-dom'
import { api } from '../api/client'
import { Button, ErrorBox, Icon, inputCls } from '../components/ui'
import { cx, relTime } from '../lib'
import { usePersona } from '../persona'
import { PROPOSAL_LANGUAGES } from './highlights'

const ACCEPTED = '.pdf,.docx,.pptx,.xlsx,.xlsm,.csv,.txt,.md'

function defaultNameFromFile(fileName: string): string {
  return fileName
    .replace(/\.[^.]+$/, '')
    .replace(/[-_]+/g, ' ')
    .trim()
}

export function SimpleStart() {
  const nav = useNavigate()
  const qc = useQueryClient()
  const { persona } = usePersona()
  const fileRef = useRef<HTMLInputElement>(null)

  const [files, setFiles] = useState<File[]>([])
  const [dragging, setDragging] = useState(false)
  const [name, setName] = useState('')
  const [customer, setCustomer] = useState('')
  const [language, setLanguage] = useState<string>('English')
  const [step, setStep] = useState<string | null>(null)

  const projectsQ = useQuery({ queryKey: ['projects'], queryFn: api.projects })

  const addFiles = (incoming: FileList | File[]) => {
    const list = Array.from(incoming)
    if (list.length === 0) return
    setFiles((prev) => {
      const seen = new Set(prev.map((f) => `${f.name}:${f.size}`))
      return [...prev, ...list.filter((f) => !seen.has(`${f.name}:${f.size}`))]
    })
  }

  const start = useMutation({
    mutationFn: async () => {
      if (files.length === 0) throw new Error('Please upload at least one source document.')
      const projectName = name.trim() || defaultNameFromFile(files[0]!.name) || 'New proposal'
      const customerName = customer.trim() || 'Client'

      setStep('Creating project…')
      const project = await api.createProject({
        name: projectName,
        customer: customerName,
        ownerName: persona.name,
        language,
      })

      for (let i = 0; i < files.length; i++) {
        setStep(`Uploading documents (${i + 1}/${files.length})…`)
        await api.uploadRfp(project.id, files[i]!, persona.name)
      }

      setStep('Starting draft generation…')
      await api.analyzeProject(project.id)
      return project
    },
    onSuccess: async (project) => {
      setStep(null)
      await qc.invalidateQueries({ queryKey: ['projects'] })
      nav(`/simple/${project.id}`)
    },
    onError: () => setStep(null),
  })

  const projects = projectsQ.data ?? []

  return (
    <div className="mx-auto max-w-3xl space-y-8 py-4">
      <div className="space-y-1.5">
        <h1 className="text-2xl font-semibold tracking-[-0.02em]">Generate a proposal draft</h1>
        <p className="text-[14px] text-muted">
          Upload source documents (RFP, specifications, annexes). AI drafts each section, assigns an expert, lists open questions, and highlights incomplete or weak parts in yellow.
        </p>
      </div>

      <div className="rounded-2xl border border-line bg-surface p-6 shadow-card">
        <div
          onDragOver={(e) => {
            e.preventDefault()
            setDragging(true)
          }}
          onDragLeave={() => setDragging(false)}
          onDrop={(e) => {
            e.preventDefault()
            setDragging(false)
            if (e.dataTransfer.files) addFiles(e.dataTransfer.files)
          }}
          onClick={() => fileRef.current?.click()}
          className={cx(
            'flex cursor-pointer flex-col items-center justify-center rounded-xl border-2 border-dashed px-6 py-10 text-center transition',
            dragging
              ? 'border-teal bg-teal-soft/40'
              : 'border-line-strong bg-sunken/40 hover:border-teal/70 hover:bg-sunken/70',
          )}
        >
          <div className="mb-3 grid size-11 place-items-center rounded-full bg-surface text-teal-strong shadow-card">
            <Icon name="upload" className="size-5" />
          </div>
          <div className="text-[15px] font-medium text-fg">Drop source documents here or click to browse</div>
          <div className="mt-1 text-[12.5px] text-muted">Supported formats: PDF, DOCX, PPTX, XLSX, CSV, MD, TXT</div>
          <input
            ref={fileRef}
            type="file"
            multiple
            accept={ACCEPTED}
            className="hidden"
            onChange={(e) => {
              if (e.target.files) addFiles(e.target.files)
              e.target.value = ''
            }}
          />
        </div>

        {files.length > 0 && (
          <ul className="mt-4 divide-y divide-line rounded-xl border border-line bg-sunken/30">
            {files.map((f, idx) => (
              <li key={`${f.name}-${idx}`} className="flex items-center justify-between gap-3 px-3.5 py-2 text-[13px]">
                <div className="flex min-w-0 items-center gap-2">
                  <Icon name="file" className="size-4 shrink-0 text-muted" />
                  <span className="truncate font-medium">{f.name}</span>
                  <span className="shrink-0 text-[11.5px] text-faint">{Math.max(1, Math.round(f.size / 1024))} KB</span>
                </div>
                <button
                  type="button"
                  disabled={start.isPending}
                  onClick={() => setFiles((prev) => prev.filter((_, i) => i !== idx))}
                  className="cursor-pointer rounded px-1.5 py-0.5 text-xs text-muted hover:bg-sunken hover:text-red"
                  aria-label="Remove file"
                >
                  ✕
                </button>
              </li>
            ))}
          </ul>
        )}

        <div className="mt-4 grid gap-3 sm:grid-cols-3">
          <div>
            <label className="mb-1 block text-[12px] font-medium text-muted">Proposal title (optional)</label>
            <input
              type="text"
              value={name}
              onChange={(e) => setName(e.target.value)}
              placeholder={files[0] ? defaultNameFromFile(files[0].name) : 'e.g. Data Warehouse & BI'}
              className={inputCls}
              disabled={start.isPending}
            />
          </div>
          <div>
            <label className="mb-1 block text-[12px] font-medium text-muted">Client (optional)</label>
            <input
              type="text"
              value={customer}
              onChange={(e) => setCustomer(e.target.value)}
              placeholder="e.g. Acme Corp"
              className={inputCls}
              disabled={start.isPending}
            />
          </div>
          <div>
            <label className="mb-1 block text-[12px] font-medium text-muted">Proposal language</label>
            <select
              aria-label="Proposal language"
              value={language}
              onChange={(e) => setLanguage(e.target.value)}
              className={cx(inputCls, 'cursor-pointer')}
              disabled={start.isPending}
            >
              {PROPOSAL_LANGUAGES.map((l) => (
                <option key={l.value} value={l.value}>
                  {l.label}
                </option>
              ))}
            </select>
          </div>
        </div>

        <ErrorBox error={start.error} className="mt-4" />

        <div className="mt-5 flex items-center justify-between gap-3">
          <span className="text-[12.5px] text-muted">
            {step ?? (files.length > 0 ? `${files.length} file${files.length === 1 ? '' : 's'} ready · output in ${language}` : 'Upload source files to begin')}
          </span>
          <Button
            variant="primary"
            size="md"
            icon="sparkle"
            disabled={files.length === 0 || start.isPending}
            loading={start.isPending}
            onClick={() => start.mutate()}
          >
            {start.isPending ? 'Generating…' : 'Generate draft'}
          </Button>
        </div>
      </div>

      {projects.length > 0 && (
        <div className="space-y-3">
          <h2 className="text-[13px] font-semibold uppercase tracking-[0.04em] text-muted">Open existing proposal</h2>
          <div className="divide-y divide-line overflow-hidden rounded-2xl border border-line bg-surface shadow-card">
            {projects.map((p) => (
              <Link
                key={p.id}
                to={`/simple/${p.id}`}
                className="flex items-center justify-between gap-4 px-4 py-3 transition hover:bg-sunken/60"
              >
                <div className="min-w-0">
                  <div className="truncate text-[14px] font-semibold text-fg">{p.name}</div>
                  <div className="mt-0.5 text-[12px] text-muted">
                    {p.customer}
                    {p.language ? ` · ${p.language}` : ''} · {relTime(p.analyzedAt ?? p.createdAt)}
                  </div>
                </div>
                <div className="flex shrink-0 items-center gap-2.5">
                  <ProjectStatusPill status={p.status} />
                  <Icon name="chevron" className="size-4 text-faint" />
                </div>
              </Link>
            ))}
          </div>
        </div>
      )}
    </div>
  )
}

function ProjectStatusPill({ status }: { status: string }) {
  if (status === 'analyzing') {
    return (
      <span className="inline-flex items-center gap-1.5 rounded-full bg-violet-soft px-2.5 py-0.5 text-[11.5px] font-medium text-violet">
        <span className="size-1.5 animate-pulse rounded-full bg-violet" />
        Generating
      </span>
    )
  }
  if (status === 'analyzed') {
    return <span className="rounded-full bg-teal-soft px-2.5 py-0.5 text-[11.5px] font-medium text-teal-strong">Draft ready</span>
  }
  if (status === 'failed') {
    return <span className="rounded-full bg-red-soft px-2.5 py-0.5 text-[11.5px] font-medium text-red">Failed</span>
  }
  return <span className="rounded-full bg-sunken px-2.5 py-0.5 text-[11.5px] font-medium text-muted">New</span>
}
