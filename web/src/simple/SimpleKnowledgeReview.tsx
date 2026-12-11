import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useEffect, useMemo, useRef, useState, type ReactNode } from 'react'
import { Link, useNavigate, useParams } from 'react-router-dom'
import { kbApi, type KbApproval, type KbSourceDetail, type KbSuggestion } from '../api/knowledge'
import { Button, ErrorBox, Icon, Spinner, inputCls } from '../components/ui'
import { cx, formatDate } from '../lib'
import { usePersona } from '../persona'
import { SourcePill } from './SimpleKnowledge'

const KIND_LABEL: Record<string, string> = { fact: 'Fact', text: 'Text', reference: 'Reference' }
const KIND_TONE: Record<string, string> = {
  fact: 'bg-teal-soft text-teal-strong',
  text: 'bg-sunken text-muted',
  reference: 'bg-violet-soft text-violet',
}

/** One uploaded document: what AI suggests from it, next to the document itself, for a person to approve. */
export function SimpleKnowledgeReview() {
  const { sourceId } = useParams()
  const id = Number(sourceId)
  const nav = useNavigate()
  const qc = useQueryClient()
  const { persona } = usePersona()
  const [activeId, setActiveId] = useState<number | null>(null)
  const [confirmDelete, setConfirmDelete] = useState(false)
  const [showKnown, setShowKnown] = useState(false)

  const key = ['kb-source', id]
  const q = useQuery({
    queryKey: key,
    queryFn: () => kbApi.source(id),
    enabled: Number.isFinite(id),
    refetchInterval: (query) => (query.state.data?.source.status === 'reading' ? 2000 : false),
  })
  const overviewQ = useQuery({ queryKey: ['kb-overview'], queryFn: kbApi.overview })

  const refresh = async () => {
    await Promise.all([
      qc.invalidateQueries({ queryKey: key }),
      qc.invalidateQueries({ queryKey: ['kb-sources'] }),
      qc.invalidateQueries({ queryKey: ['kb-overview'] }),
    ])
  }
  /** Shows the decision at once; the counts follow with the refresh. */
  const put = (s: KbSuggestion) => {
    qc.setQueryData<KbSourceDetail>(key, (d) => (d ? { ...d, suggestions: d.suggestions.map((x) => (x.id === s.id ? s : x)) } : d))
    void refresh()
  }

  const approveAll = useMutation({ mutationFn: () => kbApi.approveVerified(id, persona.name), onSuccess: refresh })
  const readAgain = useMutation({ mutationFn: () => kbApi.readAgain(id), onSuccess: refresh })
  const remove = useMutation({
    mutationFn: () => kbApi.deleteSource(id),
    onSuccess: async () => {
      await qc.invalidateQueries({ queryKey: ['kb-sources'] })
      nav('/simple/knowledge')
    },
  })

  const labels = useMemo(() => {
    const area = new Map<string, string>()
    const topic = new Map<string, string>()
    const areas = overviewQ.data?.areas ?? []
    for (const a of areas) {
      area.set(a.key, a.title)
      for (const t of a.topics) topic.set(`${a.key}/${t.key}`, t.label)
    }
    return { area, topic, areas }
  }, [overviewQ.data])

  if (q.isLoading) {
    return (
      <div className="grid place-items-center py-24 text-muted">
        <Spinner className="size-6" />
      </div>
    )
  }
  if (q.error || !q.data) {
    return (
      <div className="mx-auto max-w-3xl space-y-3 py-6">
        <ErrorBox error={q.error ?? 'Document not found.'} />
        <Link to="/simple/knowledge" className="text-[13px] text-teal-strong hover:underline">
          ← Knowledge base
        </Link>
      </div>
    )
  }

  const { source, text, suggestions } = q.data
  const todo = suggestions.filter((s) => s.status === 'proposed')
  const known = suggestions.filter((s) => s.status === 'known')
  const decided = suggestions.filter((s) => s.status === 'approved' || s.status === 'rejected')
  const verified = todo.filter((s) => !s.warning && s.match === 'new')
  const active = suggestions.find((s) => s.id === activeId) ?? null
  const reading = source.status === 'reading'

  return (
    <div className="space-y-5 py-2">
      <div className="flex flex-wrap items-start justify-between gap-3">
        <div className="min-w-0">
          <div className="flex items-center gap-2.5">
            <h1 className="truncate text-xl font-semibold tracking-[-0.02em]">{source.fileName}</h1>
            <SourcePill source={source} />
          </div>
          {source.summary && <p className="mt-1 max-w-3xl text-[13.5px] text-muted">{source.summary}</p>}
        </div>
        <div className="flex shrink-0 items-center gap-1.5">
          {!reading && (
            <Button variant="ghost" size="sm" icon="refresh" loading={readAgain.isPending} onClick={() => readAgain.mutate()} title="Let AI read the document again. Entries you already decided stay.">
              Read again
            </Button>
          )}
          {!reading &&
            (confirmDelete ? (
              <>
                <Button variant="danger" size="sm" loading={remove.isPending} onClick={() => remove.mutate()}>
                  Remove document
                </Button>
                <Button variant="ghost" size="sm" onClick={() => setConfirmDelete(false)}>
                  Keep
                </Button>
              </>
            ) : (
              <Button variant="ghost" size="sm" icon="trash" onClick={() => setConfirmDelete(true)} title="Remove the upload and its open suggestions. Approved entries stay in the knowledge base.">
                Remove
              </Button>
            ))}
        </div>
      </div>

      <ErrorBox error={readAgain.error ?? remove.error ?? approveAll.error} />

      {reading ? (
        <div className="mx-auto max-w-xl rounded-2xl border border-line bg-surface px-6 py-12 text-center shadow-card">
          <Spinner className="mx-auto size-7 text-violet" />
          <div className="mt-4 text-[15px] font-medium">AI is reading the document…</div>
          <p className="mt-1 text-[13px] text-muted">It looks for facts, references and reusable texts, and checks each against the document. This usually takes under a minute. You can leave this page.</p>
        </div>
      ) : source.status === 'failed' ? (
        <div className="mx-auto max-w-xl space-y-3 rounded-2xl border border-line bg-surface px-6 py-8 text-center shadow-card">
          <div className="text-[15px] font-medium">The document could not be read</div>
          <p className="text-[13px] text-muted">{source.error}</p>
          <Button variant="primary" icon="refresh" loading={readAgain.isPending} onClick={() => readAgain.mutate()}>
            Try again
          </Button>
        </div>
      ) : (
        <div className="grid items-start gap-5 lg:grid-cols-[minmax(0,1fr)_minmax(0,0.85fr)]">
          <div className="min-w-0 space-y-4">
            {source.error && <div className="rounded-lg border border-amber/30 bg-amber-soft px-3 py-2 text-[12.5px] text-amber">{source.error}</div>}

            {todo.length > 0 ? (
              <div className="flex flex-wrap items-center justify-between gap-3 rounded-xl border border-line bg-surface px-4 py-3 shadow-card">
                <div className="min-w-0 text-[13px]">
                  <span className="font-semibold text-fg">
                    {todo.length} {todo.length === 1 ? 'suggestion' : 'suggestions'} to review.
                  </span>{' '}
                  <span className="text-muted">Approve what is right, skip the rest. Nothing is used in proposals until you approve it.</span>
                </div>
                {verified.length > 1 && (
                  <Button variant="teal" size="sm" icon="check" loading={approveAll.isPending} onClick={() => approveAll.mutate()} title="Approves the new entries whose quote and numbers were found in the document. The others stay for you to check.">
                    Approve {verified.length} checked
                  </Button>
                )}
              </div>
            ) : (
              <div className="rounded-xl border border-teal/25 bg-teal-soft px-4 py-3 text-[13px] text-teal-strong">
                <span className="font-semibold">{suggestions.length === 0 ? 'AI found nothing to add from this document.' : 'All reviewed.'}</span>{' '}
                {source.approved > 0 && `${source.approved} ${source.approved === 1 ? 'entry is' : 'entries are'} now in the knowledge base and will be used in new drafts. `}
                <Link to="/simple/knowledge" className="font-medium underline">
                  Back to the knowledge base
                </Link>
              </div>
            )}

            {todo.map((s) => (
              <SuggestionCard key={s.id} s={s} labels={labels} author={persona.name} active={s.id === activeId} onActivate={() => setActiveId(s.id)} onDone={put} />
            ))}

            {known.length > 0 && (
              <div className="rounded-xl border border-line bg-surface shadow-card">
                <button type="button" onClick={() => setShowKnown((v) => !v)} className="flex w-full cursor-pointer items-center justify-between gap-3 px-4 py-2.5 text-left">
                  <span className="text-[13px] text-muted">
                    <span className="font-semibold text-fg">{known.length}</span> already in the knowledge base — nothing to do
                  </span>
                  <Icon name="chevron" className={cx('size-4 text-faint transition-transform', showKnown && 'rotate-90')} />
                </button>
                {showKnown && (
                  <div className="space-y-3 border-t border-line p-3">
                    {known.map((s) => (
                      <SuggestionCard key={s.id} s={s} labels={labels} author={persona.name} active={s.id === activeId} onActivate={() => setActiveId(s.id)} onDone={put} />
                    ))}
                  </div>
                )}
              </div>
            )}

            {decided.length > 0 && (
              <div className="space-y-2">
                <h2 className="text-[12px] font-semibold uppercase tracking-[0.04em] text-muted">Decided</h2>
                <ul className="divide-y divide-line overflow-hidden rounded-xl border border-line bg-surface shadow-card">
                  {decided.map((s) => (
                    <DecidedRow key={s.id} s={s} onActivate={() => setActiveId(s.id)} onDone={put} />
                  ))}
                </ul>
              </div>
            )}
          </div>

          <DocumentPanel fileName={source.fileName} text={text} active={active} />
        </div>
      )}
    </div>
  )
}

interface Labels {
  area: Map<string, string>
  topic: Map<string, string>
  areas: { key: string; title: string; topics: { key: string; label: string }[] }[]
}

function SuggestionCard({ s, labels, author, active, onActivate, onDone }: { s: KbSuggestion; labels: Labels; author: string; active: boolean; onActivate: () => void; onDone: (s: KbSuggestion) => void }) {
  const [editing, setEditing] = useState(false)
  const [title, setTitle] = useState(s.title)
  const [content, setContent] = useState(s.content)
  const [scope, setScope] = useState(s.scope)
  const [asOf, setAsOf] = useState(s.asOf ?? '')
  const [validUntil, setValidUntil] = useState(s.validUntil ?? '')
  const [area, setArea] = useState(s.area)
  const [topic, setTopic] = useState(s.topic)
  const [mayName, setMayName] = useState(false)
  const areaChoices = labels.areas.filter((a) => a.key !== 'references')
  const topicChoices = labels.areas.find((a) => a.key === area)?.topics ?? []

  const approve = useMutation({
    mutationFn: (asNew: boolean) => {
      const body: KbApproval = { author, asNew }
      if (editing) {
        body.title = title
        body.content = content
        body.scope = scope
        body.asOf = asOf || null
        body.clearAsOf = !asOf
        body.validUntil = validUntil || null
        body.clearValidUntil = !validUntil
        if (s.kind !== 'reference') {
          body.area = area
          body.topic = topic
        }
      }
      if (s.kind === 'reference') body.referenceApproved = mayName
      return kbApi.approve(s.id, body)
    },
    onSuccess: onDone,
  })
  const reject = useMutation({ mutationFn: () => kbApi.reject(s.id, author), onSuccess: onDone })
  const busy = approve.isPending || reject.isPending
  const matched = s.matchReplaces && !!s.matchRef

  const where = [labels.area.get(s.area), labels.topic.get(`${s.area}/${s.topic}`)].filter(Boolean).join(' · ')
  const meta = [
    s.kind === 'reference' ? [s.customer, s.industry, s.year].filter(Boolean).join(' · ') : null,
    s.scope || null,
    s.asOf ? `as of ${formatDate(s.asOf)}` : null,
    s.validUntil ? `valid until ${formatDate(s.validUntil)}` : null,
  ].filter(Boolean)

  return (
    <div
      onClick={onActivate}
      className={cx('rounded-xl border bg-surface p-4 shadow-card transition', active ? 'border-teal ring-2 ring-teal/15' : 'border-line hover:border-line-strong')}
    >
      <div className="flex flex-wrap items-center gap-2 text-[11.5px]">
        <span className={cx('rounded-full px-2 py-0.5 font-medium', KIND_TONE[s.kind] ?? KIND_TONE.text)}>{KIND_LABEL[s.kind] ?? s.kind}</span>
        {where && <span className="text-muted">{where}</span>}
        {s.match === 'changed' && <span className="ml-auto rounded-full bg-amber-soft px-2 py-0.5 font-medium text-amber">Differs from the knowledge base</span>}
        {s.match !== 'changed' && s.warning && <span className="ml-auto rounded-full bg-amber-soft px-2 py-0.5 font-medium text-amber">Check carefully</span>}
      </div>

      {editing ? (
        <div className="mt-3 space-y-2" onClick={(e) => e.stopPropagation()}>
          <input type="text" value={title} onChange={(e) => setTitle(e.target.value)} className={inputCls} aria-label="Title" />
          <textarea value={content} onChange={(e) => setContent(e.target.value)} rows={s.kind === 'text' ? 8 : 3} className={cx(inputCls, 'h-auto resize-y py-2 leading-relaxed')} aria-label="Text" />
          <div className="grid gap-2 sm:grid-cols-3">
            <label className="block text-[11.5px] font-medium text-muted">
              Company it is about
              <input type="text" value={scope} onChange={(e) => setScope(e.target.value)} className={cx(inputCls, 'mt-1')} />
            </label>
            <label className="block text-[11.5px] font-medium text-muted">
              True as of
              <input type="date" value={asOf} onChange={(e) => setAsOf(e.target.value)} className={cx(inputCls, 'mt-1')} />
            </label>
            <label className="block text-[11.5px] font-medium text-muted">
              Valid until
              <input type="date" value={validUntil} onChange={(e) => setValidUntil(e.target.value)} className={cx(inputCls, 'mt-1')} />
            </label>
          </div>
          {s.kind !== 'reference' && areaChoices.length > 0 && (
            <div className="grid gap-2 sm:grid-cols-2">
              <label className="block text-[11.5px] font-medium text-muted">
                Belongs to
                <select
                  value={area}
                  onChange={(e) => {
                    setArea(e.target.value)
                    setTopic('')
                  }}
                  className={cx(inputCls, 'mt-1')}
                >
                  {areaChoices.map((a) => (
                    <option key={a.key} value={a.key}>
                      {a.title}
                    </option>
                  ))}
                </select>
              </label>
              <label className="block text-[11.5px] font-medium text-muted">
                Checklist item
                <select value={topic} onChange={(e) => setTopic(e.target.value)} className={cx(inputCls, 'mt-1')}>
                  <option value="">None of these</option>
                  {topicChoices.map((t) => (
                    <option key={t.key} value={t.key}>
                      {t.label}
                    </option>
                  ))}
                </select>
              </label>
            </div>
          )}
        </div>
      ) : (
        <>
          <div className="mt-2 text-[14.5px] font-semibold leading-snug text-fg">{s.title}</div>
          <div className={cx('mt-1 whitespace-pre-wrap text-[13.5px] leading-relaxed text-fg/90', s.kind === 'text' && 'line-clamp-6')}>{s.content}</div>
          {s.kind === 'reference' && s.outcome && (
            <div className="mt-1.5 text-[13px] leading-relaxed text-fg/90">
              <span className="font-medium">Result:</span> {s.outcome}
            </div>
          )}
          {s.kind === 'reference' && s.technologies.length > 0 && <div className="mt-1.5 text-[12px] text-muted">{s.technologies.join(' · ')}</div>}
          {meta.length > 0 && <div className="mt-1.5 text-[12px] text-muted">{meta.join(' · ')}</div>}
        </>
      )}

      {s.quote && (
        <div className={cx('mt-3 rounded-lg border-l-2 bg-sunken/60 px-3 py-2', s.warning ? 'border-amber' : 'border-teal')}>
          <div className="text-[12.5px] italic leading-relaxed text-muted">“{s.quote}”</div>
          <div className={cx('mt-1 flex items-center gap-1.5 text-[11.5px] font-medium', s.warning ? 'text-amber' : 'text-teal-strong')}>
            {!s.warning && <Icon name="check" className="size-3.5" />}
            {s.warning ? 'Not confirmed by the engine' : `Found in the document${s.page > 0 ? `, page ${s.page}` : ''}`}
          </div>
        </div>
      )}
      {s.warning && <div className="mt-2 rounded-lg border border-amber/30 bg-amber-soft px-3 py-2 text-[12.5px] text-amber">{s.warning}</div>}

      {s.matchNote && (
        <div className="mt-2 rounded-lg border border-line bg-sunken/40 px-3 py-2 text-[12.5px] leading-relaxed">
          <div className="font-medium text-fg">{s.match === 'changed' ? 'The knowledge base says today:' : 'The knowledge base already has:'}</div>
          <div className="mt-0.5 text-muted">{s.matchNote}</div>
          {s.match === 'changed' && <div className="mt-1 text-muted">Approving replaces that entry with this one. If both should stay, add this one as a separate entry.</div>}
        </div>
      )}

      {s.kind === 'reference' && (
        <label className="mt-3 flex cursor-pointer items-center gap-2 text-[12.5px] text-fg" onClick={(e) => e.stopPropagation()}>
          <input type="checkbox" checked={mayName} onChange={(e) => setMayName(e.target.checked)} className="size-3.5 accent-teal" />
          The customer agreed to be named in bids
        </label>
      )}

      <ErrorBox error={approve.error ?? reject.error} className="mt-3" />

      <div className="mt-3 flex flex-wrap items-center gap-2" onClick={(e) => e.stopPropagation()}>
        <Button variant="teal" size="sm" icon="check" loading={approve.isPending && !approve.variables} disabled={busy} onClick={() => approve.mutate(false)}>
          {editing ? (matched ? 'Save and replace' : 'Save and approve') : s.status === 'known' ? 'Replace anyway' : s.match === 'changed' ? 'Approve and replace' : 'Approve'}
        </Button>
        {matched && (
          <Button variant="secondary" size="sm" icon="plus" loading={approve.isPending && !!approve.variables} disabled={busy} onClick={() => approve.mutate(true)} title="Keeps the existing entry and adds this one next to it">
            Add as separate entry
          </Button>
        )}
        {editing ? (
          <Button variant="ghost" size="sm" disabled={busy} onClick={() => setEditing(false)}>
            Cancel edit
          </Button>
        ) : (
          <Button variant="secondary" size="sm" icon="edit" disabled={busy} onClick={() => setEditing(true)}>
            Edit
          </Button>
        )}
        {s.status !== 'known' && (
          <Button variant="ghost" size="sm" icon="x" loading={reject.isPending} disabled={busy} onClick={() => reject.mutate()}>
            Skip
          </Button>
        )}
      </div>
    </div>
  )
}

function DecidedRow({ s, onActivate, onDone }: { s: KbSuggestion; onActivate: () => void; onDone: (s: KbSuggestion) => void }) {
  const restore = useMutation({ mutationFn: () => kbApi.restore(s.id), onSuccess: onDone })
  const approved = s.status === 'approved'
  return (
    <li className="flex items-center justify-between gap-3 px-3.5 py-2 text-[13px]">
      <button type="button" onClick={onActivate} className="flex min-w-0 cursor-pointer items-center gap-2 text-left">
        <Icon name={approved ? 'check' : 'x'} className={cx('size-3.5', approved ? 'text-teal-strong' : 'text-faint')} />
        <span className={cx('truncate', approved ? 'text-fg' : 'text-muted line-through decoration-line-strong')}>{s.title}</span>
      </button>
      {approved ? (
        <span className="shrink-0 text-[11.5px] text-faint">in the knowledge base</span>
      ) : (
        <Button variant="ghost" size="sm" loading={restore.isPending} onClick={() => restore.mutate()}>
          Restore
        </Button>
      )}
    </li>
  )
}

// ---------- the document, with the quote of the selected suggestion marked ----------

const DASHES = '-‐‑‒–—−'
const SINGLE_QUOTES = "'‘’‚"
const DOUBLE_QUOTES = '"“”„'
/** Characters the engine ignores when it compares a quote (markdown emphasis, soft hyphen). */
const NOISE = '[*`\\u00AD]*'

/**
 * A pattern that finds the quote in the document the way the engine does: any run of white space (or a page marker)
 * matches any other, and typographic dashes and quotes match their plain forms.
 */
function quotePattern(quote: string): RegExp | null {
  const q = quote
    .replace(/[*`­]/g, '')
    .replace(/^["'\s.…]+|["'\s.…]+$/g, '')
    .trim()
  if (q.length < 8) return null
  let out = ''
  let gap = false
  for (const ch of q) {
    if (/\s/.test(ch)) {
      gap = true
      continue
    }
    if (gap) out += '(?:\\s|\\[page \\d+\\])+' + NOISE
    gap = false
    if (DASHES.includes(ch)) out += `[${DASHES.replace('-', '\\-')}]`
    else if (SINGLE_QUOTES.includes(ch)) out += `[${SINGLE_QUOTES}]`
    else if (DOUBLE_QUOTES.includes(ch)) out += `[${DOUBLE_QUOTES}]`
    else if (ch === '…') out += '(?:…|\\.\\.\\.)'
    else out += ch.replace(/[.*+?^${}()|[\]\\/]/g, '\\$&')
    out += NOISE
  }
  try {
    return new RegExp(out, 'u')
  } catch {
    return null
  }
}

function DocumentPanel({ fileName, text, active }: { fileName: string; text: string; active: KbSuggestion | null }) {
  const boxRef = useRef<HTMLDivElement>(null)
  const markRef = useRef<HTMLElement>(null)

  const range = useMemo(() => {
    if (!active?.quote) return null
    const m = quotePattern(active.quote)?.exec(text)
    return m ? { start: m.index, end: m.index + m[0].length } : null
  }, [active, text])

  // pages of the document as blocks; without page markers the whole text is one block
  const pages = useMemo(() => {
    const out: { page: number; start: number; text: string }[] = []
    const rx = /\[page (\d+)\]\n?/g
    let last = 0
    let page = 0
    for (let m = rx.exec(text); m; m = rx.exec(text)) {
      if (m.index > last) out.push({ page, start: last, text: text.slice(last, m.index) })
      page = Number(m[1])
      last = m.index + m[0].length
    }
    if (last < text.length) out.push({ page, start: last, text: text.slice(last) })
    return out
  }, [text])

  useEffect(() => {
    const box = boxRef.current
    if (!box || !active) return
    const target = markRef.current ?? (active.page > 0 ? box.querySelector<HTMLElement>(`[data-page="${active.page}"]`) : null)
    if (!target) return
    const top = target.getBoundingClientRect().top - box.getBoundingClientRect().top + box.scrollTop
    box.scrollTo({ top: Math.max(0, top - (markRef.current ? box.clientHeight / 3 : 8)), behavior: 'smooth' })
  }, [active, range])

  const overlaps = (p: { start: number; text: string }) => !!range && range.end > p.start && range.start < p.start + p.text.length
  // a quote can run over a page break: the first marked piece is the one to scroll to
  const firstMarked = pages.findIndex(overlaps)
  const render = (p: { start: number; text: string }, first: boolean): ReactNode => {
    if (!range || !overlaps(p)) return p.text
    const a = Math.max(0, range.start - p.start)
    const b = Math.min(p.text.length, range.end - p.start)
    return (
      <>
        {p.text.slice(0, a)}
        <mark ref={first ? markRef : undefined} className="rounded bg-yellow-200 px-0.5 text-fg dark:bg-yellow-500/40">
          {p.text.slice(a, b)}
        </mark>
        {p.text.slice(b)}
      </>
    )
  }

  return (
    <div className="lg:sticky lg:top-[68px]">
      <div className="overflow-hidden rounded-xl border border-line bg-surface shadow-card">
        <div className="flex items-center gap-2 border-b border-line px-4 py-2.5">
          <Icon name="file" className="size-4 text-muted" />
          <div className="min-w-0 flex-1 truncate text-[13px] font-semibold">{fileName}</div>
          <span className="shrink-0 text-[11.5px] text-faint">{active ? (range ? 'quote marked' : 'quote not found here') : 'click a suggestion to see its quote'}</span>
        </div>
        <div ref={boxRef} className="max-h-[70vh] overflow-y-auto px-4 py-3 lg:max-h-[calc(100vh-150px)]">
          {pages.map((p, i) => (
            <div key={i}>
              {p.page > 0 && (i === 0 || pages[i - 1]!.page !== p.page) && (
                <div data-page={p.page} className="my-2 flex items-center gap-2 text-[11px] font-medium uppercase tracking-[0.04em] text-faint">
                  <span className="h-px flex-1 bg-line" />
                  page {p.page}
                  <span className="h-px flex-1 bg-line" />
                </div>
              )}
              <div className="whitespace-pre-wrap break-words text-[12.5px] leading-relaxed text-fg/85">{render(p, i === firstMarked)}</div>
            </div>
          ))}
        </div>
      </div>
    </div>
  )
}
