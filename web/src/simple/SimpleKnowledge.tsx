import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useRef, useState } from 'react'
import { Link, useNavigate } from 'react-router-dom'
import { api } from '../api/client'
import { kbApi, type KbArea, type KbEntry, type KbSource } from '../api/knowledge'
import { Button, ErrorBox, Icon, inputCls } from '../components/ui'
import { cx, errorText, formatDate, relTime } from '../lib'
import { usePersona } from '../persona'

const ACCEPTED = '.pdf,.docx,.pptx,.xlsx,.xlsm,.csv,.txt,.md'

const STEPS = [
  { n: 1, title: 'Upload', text: 'Any company document: profile, certificate, reference, CV, terms.' },
  { n: 2, title: 'AI reads it', text: 'It suggests facts and texts, each with the exact quote it comes from.' },
  { n: 3, title: 'You approve', text: 'Only what you approve is used in proposals.' },
]

/** Knowledge base in the simple mode: add documents, see what waits for review and what the knowledge base knows. */
export function SimpleKnowledge() {
  const nav = useNavigate()
  const qc = useQueryClient()
  const { persona } = usePersona()
  const fileRef = useRef<HTMLInputElement>(null)

  const [files, setFiles] = useState<File[]>([])
  const [dragging, setDragging] = useState(false)
  const [pasting, setPasting] = useState(false)
  const [pasteTitle, setPasteTitle] = useState('')
  const [pasteText, setPasteText] = useState('')
  const [step, setStep] = useState<string | null>(null)
  const [failed, setFailed] = useState<string[]>([])

  const sourcesQ = useQuery({
    queryKey: ['kb-sources'],
    queryFn: kbApi.sources,
    refetchInterval: (q) => (q.state.data?.some((s) => s.status === 'reading') ? 2500 : false),
  })
  const overviewQ = useQuery({ queryKey: ['kb-overview'], queryFn: kbApi.overview })

  const addFiles = (incoming: FileList | File[]) => {
    const list = Array.from(incoming)
    if (list.length === 0) return
    setFiles((prev) => {
      const seen = new Set(prev.map((f) => `${f.name}:${f.size}`))
      return [...prev, ...list.filter((f) => !seen.has(`${f.name}:${f.size}`))]
    })
  }

  const hasPaste = pasting && pasteText.trim().length > 0
  const ready = files.length > 0 || hasPaste

  const start = useMutation({
    mutationFn: async () => {
      const created: KbSource[] = []
      const errors: string[] = []
      const left: File[] = []
      for (let i = 0; i < files.length; i++) {
        setStep(`Uploading (${i + 1}/${files.length})…`)
        try {
          created.push(await kbApi.upload(files[i]!, persona.name))
        } catch (e) {
          errors.push(`${files[i]!.name}: ${errorText(e)}`)
          left.push(files[i]!)
        }
      }
      if (hasPaste) {
        setStep('Sending the text…')
        try {
          created.push(await kbApi.pasteText(pasteTitle.trim(), pasteText, persona.name))
          setPasteText('')
          setPasteTitle('')
          setPasting(false)
        } catch (e) {
          errors.push(`Pasted text: ${errorText(e)}`)
        }
      }
      setFiles(left)
      setFailed(errors)
      return { created, errors }
    },
    onSuccess: async ({ created, errors }) => {
      setStep(null)
      await qc.invalidateQueries({ queryKey: ['kb-sources'] })
      // one document: go straight to it, like a new proposal opens its draft
      if (created.length === 1 && errors.length === 0) nav(`/simple/knowledge/${created[0]!.id}`)
    },
    onError: () => setStep(null),
  })

  const sources = sourcesQ.data ?? []
  const open = sources.filter((s) => s.status !== 'done')
  const done = sources.filter((s) => s.status === 'done')
  const areas = overviewQ.data?.areas ?? []

  return (
    <div className="mx-auto max-w-3xl space-y-8 py-4">
      <div className="space-y-1.5">
        <h1 className="text-2xl font-semibold tracking-[-0.02em]">Teach the knowledge base</h1>
        <p className="text-[14px] text-muted">
          The knowledge base is what every proposal is written from: company facts, certificates, references, standard terms. The more it knows, the fewer yellow gaps and questions in your drafts.
        </p>
      </div>

      <ol className="grid gap-3 sm:grid-cols-3">
        {STEPS.map((s) => (
          <li key={s.n} className="flex gap-2.5 rounded-xl border border-line bg-surface/60 px-3.5 py-3">
            <span className="grid size-6 shrink-0 place-items-center rounded-full bg-teal-soft text-[12px] font-semibold text-teal-strong">{s.n}</span>
            <div className="min-w-0">
              <div className="text-[13px] font-semibold text-fg">{s.title}</div>
              <div className="mt-0.5 text-[12px] leading-snug text-muted">{s.text}</div>
            </div>
          </li>
        ))}
      </ol>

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
            dragging ? 'border-teal bg-teal-soft/40' : 'border-line-strong bg-sunken/40 hover:border-teal/70 hover:bg-sunken/70',
          )}
        >
          <div className="mb-3 grid size-11 place-items-center rounded-full bg-surface text-teal-strong shadow-card">
            <Icon name="upload" className="size-5" />
          </div>
          <div className="text-[15px] font-medium text-fg">Drop company documents here or click to browse</div>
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

        {pasting ? (
          <div className="mt-4 space-y-2">
            <input
              type="text"
              value={pasteTitle}
              onChange={(e) => setPasteTitle(e.target.value)}
              placeholder="What is this text? e.g. Payment terms from the CFO"
              className={inputCls}
              disabled={start.isPending}
            />
            <textarea
              value={pasteText}
              onChange={(e) => setPasteText(e.target.value)}
              placeholder="Paste the text here: an email, a paragraph, a table…"
              rows={6}
              className={cx(inputCls, 'h-auto resize-y py-2 leading-relaxed')}
              disabled={start.isPending}
            />
          </div>
        ) : (
          <button type="button" onClick={() => setPasting(true)} className="mt-3 cursor-pointer text-[12.5px] font-medium text-teal-strong hover:underline">
            …or paste text instead
          </button>
        )}

        {failed.length > 0 && <ErrorBox error={failed.join(' · ')} className="mt-4" />}
        <ErrorBox error={start.error} className="mt-4" />

        <div className="mt-5 flex items-center justify-between gap-3">
          <span className="text-[12.5px] text-muted">
            {step ?? (ready ? 'AI will read it and show you what it found' : 'Upload a document to begin')}
          </span>
          <Button variant="primary" size="md" icon="sparkle" disabled={!ready || start.isPending} loading={start.isPending} onClick={() => start.mutate()}>
            {start.isPending ? 'Sending…' : files.length + (hasPaste ? 1 : 0) > 1 ? 'Read documents' : 'Read document'}
          </Button>
        </div>
      </div>

      <ErrorBox error={sourcesQ.error} />

      {open.length > 0 && (
        <div className="space-y-3">
          <h2 className="text-[13px] font-semibold uppercase tracking-[0.04em] text-muted">Waiting for you</h2>
          <SourceList sources={open} />
        </div>
      )}

      <div className="space-y-3">
        <div className="flex items-baseline justify-between gap-3">
          <h2 className="text-[13px] font-semibold uppercase tracking-[0.04em] text-muted">What the knowledge base knows</h2>
          <span className="text-[12px] text-faint">Click an area to see what is inside</span>
        </div>
        <ErrorBox error={overviewQ.error} />
        {areas.length > 0 && (
          <div className="divide-y divide-line overflow-hidden rounded-2xl border border-line bg-surface shadow-card">
            {areas.map((a) => (
              <AreaRow key={a.key} area={a} />
            ))}
          </div>
        )}
      </div>

      {done.length > 0 && (
        <div className="space-y-3">
          <h2 className="text-[13px] font-semibold uppercase tracking-[0.04em] text-muted">Documents already read</h2>
          <SourceList sources={done} />
        </div>
      )}
    </div>
  )
}

function SourceList({ sources }: { sources: KbSource[] }) {
  return (
    <div className="divide-y divide-line overflow-hidden rounded-2xl border border-line bg-surface shadow-card">
      {sources.map((s) => (
        <Link key={s.id} to={`/simple/knowledge/${s.id}`} className="flex items-center justify-between gap-4 px-4 py-3 transition hover:bg-sunken/60">
          <div className="min-w-0">
            <div className="truncate text-[14px] font-semibold text-fg">{s.fileName}</div>
            <div className="mt-0.5 truncate text-[12px] text-muted">
              {s.status === 'failed' ? s.error || 'Reading failed' : s.summary || (s.status === 'reading' ? 'AI is reading the document…' : '')}
              {s.status !== 'failed' && (s.summary || s.status === 'reading') ? ' · ' : ''}
              {s.status !== 'failed' && relTime(s.createdAt)}
            </div>
          </div>
          <div className="flex shrink-0 items-center gap-2.5">
            <SourcePill source={s} />
            <Icon name="chevron" className="size-4 text-faint" />
          </div>
        </Link>
      ))}
    </div>
  )
}

export function SourcePill({ source: s }: { source: KbSource }) {
  if (s.status === 'reading') {
    return (
      <span className="inline-flex items-center gap-1.5 rounded-full bg-violet-soft px-2.5 py-0.5 text-[11.5px] font-medium text-violet">
        <span className="size-1.5 animate-pulse rounded-full bg-violet" />
        Reading
      </span>
    )
  }
  if (s.status === 'failed') return <span className="rounded-full bg-red-soft px-2.5 py-0.5 text-[11.5px] font-medium text-red">Failed</span>
  if (s.status === 'review') return <span className="rounded-full bg-amber-soft px-2.5 py-0.5 text-[11.5px] font-medium text-amber">{s.proposed} to review</span>
  return (
    <span className="rounded-full bg-teal-soft px-2.5 py-0.5 text-[11.5px] font-medium text-teal-strong">
      {s.approved > 0 ? `${s.approved} added` : 'Nothing new'}
    </span>
  )
}

function AreaRow({ area }: { area: KbArea }) {
  const [open, setOpen] = useState(false)
  const covered = area.topics.filter((t) => t.covered).length
  const missing = area.topics.filter((t) => !t.covered)
  // areas with a checklist are measured by covered topics, the others (references, people) by how many records they hold
  const [have, of] = area.topics.length > 0 ? [covered, area.topics.length] : [Math.min(area.count, area.target), area.target]
  const state = area.count === 0 ? 'empty' : of > 0 && have >= of ? 'full' : 'partial'

  return (
    <div>
      <button type="button" onClick={() => setOpen((o) => !o)} className="flex w-full cursor-pointer items-center justify-between gap-4 px-4 py-3 text-left transition hover:bg-sunken/60">
        <div className="min-w-0">
          <div className="flex items-center gap-2">
            <span className="truncate text-[14px] font-semibold text-fg">{area.title}</span>
            {area.priority === 1 && state !== 'full' && (
              <span className="shrink-0 rounded-full bg-sunken px-1.5 py-px text-[10.5px] font-medium text-muted" title="Needed in almost every tender">
                needed in most bids
              </span>
            )}
          </div>
          <div className="mt-0.5 truncate text-[12px] text-muted">
            {state === 'empty'
              ? area.hint
              : missing.length > 0
                ? `No entry yet: ${missing.slice(0, 3).map((t) => t.label).join(', ')}${missing.length > 3 ? ` +${missing.length - 3} more` : ''}`
                : `${area.count} ${area.count === 1 ? 'entry' : 'entries'}`}
          </div>
        </div>
        <div className="flex shrink-0 items-center gap-2.5">
          <span
            className={cx(
              'rounded-full px-2.5 py-0.5 text-[11.5px] font-medium',
              state === 'full' ? 'bg-teal-soft text-teal-strong' : state === 'partial' ? 'bg-amber-soft text-amber' : 'bg-sunken text-muted',
            )}
          >
            {state === 'empty' ? 'Empty' : of > 0 ? `${have} of ${of}` : `${area.count}`}
          </span>
          <Icon name="chevron" className={cx('size-4 text-faint transition-transform', open && 'rotate-90')} />
        </div>
      </button>

      {open && (
        <div className="space-y-3 border-t border-line bg-sunken/30 px-4 py-3">
          {area.topics.length > 0 && (
            <ul className="grid gap-x-4 gap-y-1 sm:grid-cols-2">
              {area.topics.map((t) => (
                <li key={t.key} className={cx('flex items-center gap-1.5 text-[12.5px]', t.covered ? 'text-fg' : 'text-muted')}>
                  {t.covered ? <Icon name="check" className="size-3.5 text-teal-strong" /> : <span className="mx-[3px] size-2 shrink-0 rounded-full border border-line-strong" />}
                  {t.label}
                </li>
              ))}
            </ul>
          )}
          {area.entries.length === 0 ? (
            <p className="text-[12.5px] text-muted">Nothing here yet. Upload a document that covers it.</p>
          ) : (
            <ul className="divide-y divide-line rounded-xl border border-line bg-surface">
              {area.entries.map((e) => (
                <EntryRow key={e.ref} entry={e} />
              ))}
            </ul>
          )}
        </div>
      )}
    </div>
  )
}

function EntryRow({ entry: e }: { entry: KbEntry }) {
  const qc = useQueryClient()
  const [confirm, setConfirm] = useState(false)
  // only entries stored as documents can be removed here; projects and people are managed in the full app
  const docId = e.ref.startsWith('kb_document:') ? Number(e.ref.slice('kb_document:'.length)) : null
  const remove = useMutation({
    mutationFn: () => api.deleteDocument(docId!),
    onSuccess: () => qc.invalidateQueries({ queryKey: ['kb-overview'] }),
  })
  const meta = [e.scope, e.asOf ? `as of ${formatDate(e.asOf)}` : null, e.validUntil ? `valid until ${formatDate(e.validUntil)}` : null, e.source].filter(Boolean)

  return (
    <li className="px-3.5 py-2.5">
      <div className="flex items-start justify-between gap-3">
        <div className="min-w-0">
          <div className="text-[13px] font-medium text-fg">
            {e.title}
            {e.expired && <span className="ml-2 rounded-full bg-red-soft px-1.5 py-px text-[10.5px] font-medium text-red">expired</span>}
          </div>
          <div className="mt-0.5 line-clamp-2 text-[12.5px] leading-snug text-muted">{e.text}</div>
          {meta.length > 0 && <div className="mt-1 text-[11.5px] text-faint">{meta.join(' · ')}</div>}
          <ErrorBox error={remove.error} className="mt-2" />
        </div>
        {docId !== null &&
          (confirm ? (
            <span className="flex shrink-0 items-center gap-1">
              <Button variant="danger" size="sm" loading={remove.isPending} onClick={() => remove.mutate()}>
                Remove
              </Button>
              <Button variant="ghost" size="sm" onClick={() => setConfirm(false)}>
                Keep
              </Button>
            </span>
          ) : (
            <button type="button" onClick={() => setConfirm(true)} className="shrink-0 cursor-pointer rounded p-1 text-faint hover:bg-sunken hover:text-red" aria-label={`Remove ${e.title}`}>
              <Icon name="trash" className="size-3.5" />
            </button>
          ))}
      </div>
    </li>
  )
}
