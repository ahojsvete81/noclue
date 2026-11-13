import { useMutation } from '@tanstack/react-query'
import { useCallback, useEffect, useMemo, useState, type ReactNode } from 'react'
import Markdown, { type Components } from 'react-markdown'
import { Link, useSearchParams } from 'react-router-dom'
import remarkGfm from 'remark-gfm'
import { api } from '../../api/client'
import type { Playbook, SectionDetail } from '../../api/types'
import type { AnnotatedParagraph, AnnotationSpan, AnnotationsView, ChangesView, GhostBlock, ParagraphAttribution, ParagraphChange } from '../../api/workspace'
import { cx, relTime } from '../../lib'
import { usePersona } from '../../persona'
import { PlaybookBody, RoutingSummary } from '../Playbook'
import { Button, Card, Empty, ErrorBox, Icon, inputCls, Skeleton } from '../ui'
import { ActionPopover, type PopState, type PopTarget } from './ActionPopover'
import { annIds, annotateMarkdown, leadSpan } from './annotate'
import { actorBorder, flashTo, ReasonChip } from './common'
import { MarkdownBlock, MarkdownDiff } from './MarkdownDiff'
import { paragraphsOf, plain, splitSegments, type Para, type Segment } from './paragraphs'
import type { WorkspaceSource } from './source'

// W6: the section text is the status view. Every paragraph carries its state on the left edge (quiet = fine, amber =
// to fill, red = blocks approval, violet = an AI proposal waits), exact spans are highlighted in place ([TBD] chips,
// figures without a source, requirement pills, the AI judge's findings), missing things are ghost blocks where they
// belong, and a mini-map shows the whole section at a glance. One click on any highlight → one small action popover.

type Block = { kind: 'seg'; s: Segment } | { kind: 'run'; segs: Segment[]; paras: Para[] }

export const stateEdge: Record<string, string> = {
  ok: 'border-teal/30',
  partial: 'border-amber',
  problem: 'border-red',
  changed: 'border-violet',
}
const stateTint: Record<string, string> = { ok: '', partial: 'bg-amber-soft/25', problem: 'bg-red-soft/35', changed: 'bg-violet-soft/35' }
export const stateBar: Record<string, string> = { ok: 'bg-teal/45', partial: 'bg-amber', problem: 'bg-red', changed: 'bg-violet' }
const stateChip: Record<string, string> = { partial: 'bg-amber-soft text-amber', problem: 'bg-red-soft text-red', changed: 'bg-violet-soft text-violet' }
const stateWord: Record<string, string> = { partial: 'To fill', problem: 'Blocks approval', changed: 'AI proposal' }

const norm = (s: string) => s.replace(/\s+/g, ' ').trim()

export interface OpenRequest {
  target: PopTarget
  nonce: number
}

export function ContentView({
  d,
  src,
  drafting,
  onSaved,
  playbook,
  playbookLoading,
  changes,
  ann,
  focus,
  open,
  firstVisit,
}: {
  d: SectionDetail
  src: WorkspaceSource
  drafting: boolean
  onSaved: () => Promise<void>
  playbook: Playbook | null
  playbookLoading: boolean
  changes: ChangesView | null
  ann: AnnotationsView | null
  focus: { index: number; nonce: number } | null
  /** open the popover on a span / ghost / paragraph (status panel "next step") */
  open: OpenRequest | null
  /** the viewer's first visit: everything is "new", so no change markers (the strip above says so) */
  firstVisit?: boolean
}) {
  const { persona } = usePersona()
  const [params] = useSearchParams()
  const [tab, setTab] = useState<'content' | 'playbook'>(params.get('view') === 'playbook' ? 'playbook' : 'content')
  const [editing, setEditing] = useState(false)
  const [text, setText] = useState(d.section.content)
  const [showDiffs, setShowDiffs] = useState(false)
  const [onlyOpen, setOnlyOpen] = useState(false)
  const [expanded, setExpanded] = useState<Set<number>>(() => new Set())
  const [diffOpen, setDiffOpen] = useState<Set<number>>(() => new Set())
  const [pop, setPop] = useState<PopState | null>(null)

  const save = useMutation({
    mutationFn: () => api.saveContent(d.section.id, text, persona.name),
    onSuccess: async () => {
      await onSaved()
      setEditing(false)
    },
  })

  const segments = useMemo(() => splitSegments(d.section.content), [d.section.content])
  const paras = useMemo(() => paragraphsOf(segments), [segments])
  // annotations of THIS text only: same version and the same paragraph text (the poll may lag one version)
  const annBy = useMemo(() => {
    const m = new Map<number, AnnotatedParagraph>()
    if (!ann) return m
    for (const p of paras) {
      const a = ann.paragraphs[p.index]
      if (a && norm(a.text) === norm(p.text)) m.set(p.index, a)
    }
    return m
  }, [ann, paras])
  const ghostsAfter = useMemo(() => {
    const m = new Map<number, GhostBlock[]>()
    if (!ann || ann.version !== d.section.version) return m
    const last = paras.length - 1
    for (const g of ann.ghosts) {
      const at = Math.min(g.afterParagraph, last)
      m.set(at, [...(m.get(at) ?? []), g])
    }
    return m
  }, [ann, paras.length, d.section.version])
  const attr = useMemo(() => new Map((changes?.current ?? []).map((a) => [a.index, a])), [changes])
  const changed = useMemo(() => new Map((firstVisit ? [] : (changes?.paragraphs ?? [])).filter((p) => p.kind !== 'removed').map((p) => [p.index, p])), [changes, firstVisit])
  const removedList = useMemo(() => (firstVisit ? [] : (changes?.paragraphs ?? [])).filter((p) => p.kind === 'removed'), [changes, firstVisit])
  const stateOf = (i: number) => annBy.get(i)?.state ?? 'ok'

  const quiet = (p: Para) => stateOf(p.index) === 'ok' && !changed.has(p.index) && !ghostsAfter.has(p.index) && !expanded.has(p.index)
  const blocks: Block[] = (() => {
    if (!onlyOpen) return segments.map((g) => ({ kind: 'seg', s: g }))
    const out: Block[] = []
    let run: Segment[] = []
    const flush = () => {
      let end = run.length
      while (end > 0 && run[end - 1]!.kind !== 'para') end--
      const body = run.slice(0, end)
      const n = body.filter((g) => g.kind === 'para').length
      if (n >= 2) out.push({ kind: 'run', segs: body, paras: paragraphsOf(body) })
      else for (const g of body) out.push({ kind: 'seg', s: g })
      for (const g of run.slice(end)) out.push({ kind: 'seg', s: g })
      run = []
    }
    for (const g of segments) {
      if (g.kind !== 'para' || quiet(g)) run.push(g)
      else {
        flush()
        out.push({ kind: 'seg', s: g })
      }
    }
    flush()
    return out
  })()

  useEffect(() => {
    if (!focus) return
    setTab('content')
    setEditing(false)
    setExpanded((s) => new Set(s).add(focus.index))
    const t = setTimeout(() => flashTo(`para-${focus.index}`), 60)
    return () => clearTimeout(t)
  }, [focus])

  // open a popover on request: scroll the element into view, then anchor the popover to it
  useEffect(() => {
    if (!open) return
    setTab('content')
    setEditing(false)
    const t = open.target
    if (t.kind !== 'ghost') setExpanded((s) => new Set(s).add(t.para))
    const sel = t.kind === 'ghost' ? `#ghost-${CSS.escape(t.key)}` : t.kind === 'spans' ? `[data-spans~="${t.ids[0]}"]` : `#para-${t.para}`
    const timer = setTimeout(() => {
      const el = document.querySelector(sel) as HTMLElement | null
      if (!el) return
      el.scrollIntoView({ behavior: 'smooth', block: 'center' })
      setTimeout(() => {
        const r = el.getBoundingClientRect()
        setPop({ target: t, rect: { top: r.top, left: r.left, bottom: r.bottom, right: r.right } })
      }, 450)
    }, 80)
    return () => clearTimeout(timer)
  }, [open])

  const openAt = useCallback((target: PopTarget, el: HTMLElement) => {
    const r = el.getBoundingClientRect()
    setPop({ target, rect: { top: r.top, left: r.left, bottom: r.bottom, right: r.right } })
  }, [])
  const closePop = useCallback(() => setPop(null), [])
  const toggleDiff = (i: number) => setDiffOpen((s) => (s.has(i) ? new Set([...s].filter((x) => x !== i)) : new Set(s).add(i)))

  const hasAnn = annBy.size > 0
  const collapsedRuns = blocks.filter((b) => b.kind === 'run').length
  const changedCount = changed.size + removedList.length

  return (
    <Card>
      <div className="flex flex-wrap items-center gap-x-3 gap-y-2 border-b border-line px-4 py-2.5">
        <span className="inline-flex items-center gap-0.5 rounded-lg bg-sunken p-0.5 text-[12.5px]">
          {(
            [
              ['content', 'Section text', 'file'],
              ['playbook', 'Agent playbook', 'book'],
            ] as const
          ).map(([k, label, icon]) => (
            <button
              key={k}
              onClick={() => setTab(k)}
              disabled={editing}
              className={cx(
                'inline-flex cursor-pointer items-center gap-1.5 rounded-md px-2.5 py-1 font-medium transition disabled:cursor-not-allowed',
                tab === k ? 'bg-surface text-fg shadow-card' : 'text-muted hover:text-fg',
              )}
            >
              <Icon name={icon} className="size-3.5" />
              {label}
              {k === 'playbook' && playbook && <span className="font-mono text-[10.5px] text-faint">v{playbook.version}</span>}
            </button>
          ))}
        </span>
        {tab === 'content' && !editing && hasAnn && <Legend />}
        <div className="ml-auto flex flex-wrap items-center justify-end gap-x-3 gap-y-1.5">
          {tab === 'content' && !editing && hasAnn && (
            <label className="inline-flex cursor-pointer items-center gap-1.5 text-[12.5px]" title="Collapse paragraphs that are fine and unchanged">
              <input type="checkbox" checked={onlyOpen} onChange={(e) => setOnlyOpen(e.target.checked)} className="size-4 accent-[var(--amber)]" />
              Only open points
            </label>
          )}
          {tab === 'content' && !editing && changes && changedCount > 0 && (
            <label className="inline-flex cursor-pointer items-center gap-1.5 text-[12.5px]" title="Show the word diff of every paragraph changed since your last visit">
              <input type="checkbox" checked={showDiffs} onChange={(e) => setShowDiffs(e.target.checked)} className="size-4 accent-[var(--violet)]" />
              Show changes
              <span className="rounded-full bg-violet-soft px-1.5 font-mono text-[11px] text-violet">{changedCount}</span>
            </label>
          )}
          {tab === 'playbook' ? (
            <Link to={`/knowledge?tab=playbooks&key=${encodeURIComponent(d.section.configKey)}`} className="inline-flex h-7 items-center gap-1 rounded-lg px-2.5 text-[12.5px] font-medium text-muted hover:bg-sunken hover:text-fg">
              Open in Knowledge <Icon name="arrow" className="size-3.5" />
            </Link>
          ) : editing ? (
            <>
              <Button size="sm" variant="ghost" onClick={() => setEditing(false)} disabled={save.isPending}>
                Cancel
              </Button>
              <Button size="sm" variant="primary" icon="check" loading={save.isPending} onClick={() => save.mutate()} disabled={text === d.section.content}>
                Save
              </Button>
            </>
          ) : (
            <Button
              size="sm"
              icon="edit"
              disabled={drafting}
              onClick={() => {
                setText(d.section.content)
                setEditing(true)
              }}
            >
              Edit
            </Button>
          )}
        </div>
      </div>

      <div className="px-3 py-4 sm:px-5">
        <ErrorBox error={save.error} className="mb-3" />
        {tab === 'playbook' ? (
          playbookLoading ? (
            <div className="space-y-2.5">
              <Skeleton className="h-24 w-full" />
              <Skeleton className="h-4 w-4/5" />
            </div>
          ) : playbook ? (
            <div className="space-y-5">
              <RoutingSummary pb={playbook} checklist={d.config.checklist} />
              <div className="border-t border-line pt-4">
                <PlaybookBody pb={playbook} />
              </div>
            </div>
          ) : (
            <Empty icon="book" title="No playbook for this section">
              The agent drafts it from the section configuration only. Write one in Knowledge → Agent playbooks.
            </Empty>
          )
        ) : editing ? (
          <textarea className={cx(inputCls, 'min-h-[420px] resize-y font-mono text-[12.5px] leading-[1.6]')} value={text} onChange={(e) => setText(e.target.value)} autoFocus />
        ) : drafting && !d.section.content ? (
          <div className="space-y-2.5">
            <Skeleton className="h-5 w-2/5" />
            <Skeleton className="h-4 w-full" />
            <Skeleton className="h-4 w-11/12" />
            <div className="pt-1 text-xs text-violet">The agent is drafting this section…</div>
          </div>
        ) : !d.section.content.trim() ? (
          <Empty icon="sparkle" title="No draft yet">
            Run the analysis on the project board, press “Re-analyze”, or write the content yourself with Edit.
          </Empty>
        ) : (
          <div className="flex gap-3">
            {hasAnn && <MiniMap paras={paras} stateOf={stateOf} ghostsAfter={ghostsAfter} changed={changed} className="sticky top-[72px] hidden max-h-[calc(100vh-96px)] self-start lg:flex" />}
            <div className={cx('min-w-0 flex-1 space-y-1.5 transition-opacity', drafting && 'opacity-60')}>
              {hasAnn && <MiniMap horizontal paras={paras} stateOf={stateOf} ghostsAfter={ghostsAfter} changed={changed} className="mb-3 flex lg:hidden" />}
              {collapsedRuns > 1 && (
                <div className="flex justify-end">
                  <button className="cursor-pointer text-[12px] text-muted hover:text-fg" onClick={() => setExpanded(new Set(paras.map((p) => p.index)))}>
                    Expand all
                  </button>
                </div>
              )}
              {changes && removedList.length > 0 && <RemovedStrip list={removedList} />}
              {(ghostsAfter.get(-1) ?? []).map((g) => (
                <Ghost key={g.key} g={g} onOpen={openAt} />
              ))}
              {blocks.map((b, i) =>
                b.kind === 'run' ? (
                  <CollapsedRun key={`run-${i}`} paras={b.paras} onExpand={() => setExpanded((s) => new Set([...s, ...b.paras.map((p) => p.index)]))} />
                ) : b.s.kind === 'heading' ? (
                  <div key={`h-${i}`} className="md pl-5 pt-1">
                    <Markdown remarkPlugins={[remarkGfm]}>{b.s.text}</Markdown>
                  </div>
                ) : b.s.kind === 'rule' ? (
                  <hr key={`r-${i}`} className="my-3 border-line" />
                ) : (
                  <div key={`p-${b.s.index}`} className="space-y-1.5">
                    <ParagraphBlock
                      p={b.s}
                      a={annBy.get(b.s.index)}
                      attr={attr.get(b.s.index)}
                      change={changed.get(b.s.index)}
                      diffOpen={showDiffs || diffOpen.has(b.s.index)}
                      onToggleDiff={() => toggleDiff((b.s as Para).index)}
                      onOpen={openAt}
                    />
                    {(ghostsAfter.get(b.s.index) ?? []).map((g) => (
                      <Ghost key={g.key} g={g} onOpen={openAt} />
                    ))}
                  </div>
                ),
              )}
            </div>
          </div>
        )}
      </div>
      {pop && ann && <ActionPopover pop={pop} ann={ann} d={d} src={src} onChanged={onSaved} onClose={closePop} />}
    </Card>
  )
}

function Legend() {
  const dot = (cls: string, label: string) => (
    <span className="inline-flex items-center gap-1">
      <span className={cx('h-3 w-1 rounded-full', cls)} />
      {label}
    </span>
  )
  return (
    <span className="hidden flex-wrap items-center gap-x-2.5 gap-y-1 text-[11.5px] text-muted md:inline-flex">
      {dot('bg-teal/45', 'fine')}
      {dot('bg-amber', 'to fill')}
      {dot('bg-red', 'blocks approval')}
      {dot('bg-violet', 'AI proposal')}
      <span className="inline-flex items-center gap-1">
        <span className="h-2.5 w-3 rounded-[3px] border border-dashed border-red" />
        missing
      </span>
    </span>
  )
}

// ---------------------------------------------------------------- mini-map

function MiniMap({
  paras,
  stateOf,
  ghostsAfter,
  changed,
  horizontal,
  className,
}: {
  paras: Para[]
  stateOf: (i: number) => string
  ghostsAfter: Map<number, GhostBlock[]>
  changed: Map<number, ParagraphChange>
  horizontal?: boolean
  className?: string
}) {
  const items: ReactNode[] = []
  const ghost = (g: GhostBlock) => (
    <button
      key={`g-${g.key}`}
      type="button"
      title={`${g.kind === 'proposed' ? 'AI proposes a new paragraph' : g.kind === 'decision' ? 'Decision' : g.kind === 'confirm' ? 'Not confirmed' : 'Missing'}: ${g.text}`}
      onClick={() => flashTo(`ghost-${g.key}`)}
      className={cx(
        'shrink-0 cursor-pointer rounded-[2px] border border-dashed',
        horizontal ? 'h-full w-2' : 'h-2 w-full',
        g.kind === 'proposed' ? 'border-violet bg-violet-soft' : g.kind === 'missing' ? 'border-red bg-red-soft' : 'border-amber bg-amber-soft',
      )}
    />
  )
  for (const g of ghostsAfter.get(-1) ?? []) items.push(ghost(g))
  for (const p of paras) {
    const st = stateOf(p.index)
    const grow = Math.max(1, Math.round(Math.sqrt(p.text.length / 40)))
    items.push(
      <button
        key={`p-${p.index}`}
        type="button"
        title={`${p.heading ?? 'Paragraph'} · ${st === 'ok' ? 'fine' : (stateWord[st] ?? st).toLowerCase()}${changed.has(p.index) ? ' · changed since your last visit' : ''}`}
        onClick={() => flashTo(`para-${p.index}`)}
        style={{ flexGrow: grow, flexBasis: 0 }}
        className={cx('relative min-h-[4px] min-w-[4px] shrink-0 cursor-pointer rounded-[2px] transition hover:opacity-75', stateBar[st] ?? 'bg-line')}
      >
        {changed.has(p.index) && <span className={cx('absolute size-1.5 rounded-full bg-violet ring-2 ring-surface', horizontal ? '-top-1 left-1/2' : '-right-1 top-0')} />}
      </button>,
    )
    for (const g of ghostsAfter.get(p.index) ?? []) items.push(ghost(g))
  }
  return (
    <nav aria-label="Section map" className={cx(horizontal ? 'h-3 w-full flex-row gap-[3px]' : 'h-[60vh] w-3 flex-col gap-[3px]', className)}>
      {items}
    </nav>
  )
}

// ---------------------------------------------------------------- ghost block

function Ghost({ g, onOpen }: { g: GhostBlock; onOpen: (t: PopTarget, el: HTMLElement) => void }) {
  const tone =
    g.kind === 'proposed'
      ? 'border-violet/60 bg-violet-soft/25 text-violet'
      : g.kind === 'missing'
        ? 'border-red/55 bg-red-soft/20 text-red'
        : 'border-amber/60 bg-amber-soft/25 text-amber'
  const label = g.kind === 'proposed' ? 'AI proposes a new paragraph' : g.kind === 'decision' ? 'Decision needed' : g.kind === 'confirm' ? 'Not confirmed yet' : 'Missing'
  const actions: string[] =
    g.kind === 'proposed'
      ? ['Review']
      : g.kind === 'decision'
        ? ['Decide']
        : [g.questionId ? 'Answer' : null, g.action === 'upload' || g.action === 'kb' ? 'Upload' : null, 'Let AI draft'].filter((x): x is string => !!x)
  return (
    <div id={`ghost-${g.key}`} className={cx('scroll-mt-24 rounded-lg border-2 border-dashed px-3 py-2', tone)}>
      <div className="flex flex-wrap items-center gap-x-2 gap-y-1.5">
        <span className="text-[13px]" aria-hidden>
          ▢
        </span>
        <span className="text-[11px] font-semibold uppercase tracking-[0.05em]">{label}</span>
        {g.kind !== 'proposed' && <span className="min-w-0 flex-1 basis-[200px] text-[13.5px] font-medium text-fg">{g.text}</span>}
        {g.points > 0 && <span className="font-mono text-[11.5px] text-muted">{g.points} pts</span>}
        <span className="flex flex-wrap gap-1.5">
          {actions.map((a) => (
            <button
              key={a}
              type="button"
              data-ann
              onClick={(e) => onOpen({ kind: 'ghost', key: g.key }, e.currentTarget)}
              className={cx(
                'cursor-pointer rounded-md border px-2 py-0.5 text-[12px] font-semibold transition',
                a === 'Let AI draft' || a === 'Review' ? 'border-violet/40 bg-surface text-violet hover:bg-violet-soft' : 'border-line bg-surface text-fg hover:border-line-strong',
              )}
            >
              {a}
            </button>
          ))}
        </span>
      </div>
      {g.kind === 'proposed' && (
        <div className="mt-1.5 text-fg">
          <MarkdownBlock text={g.text} tone="added" />
        </div>
      )}
    </div>
  )
}

// ---------------------------------------------------------------- paragraph

function ParagraphBlock({
  p,
  a,
  attr,
  change,
  diffOpen,
  onToggleDiff,
  onOpen,
}: {
  p: Para
  a: AnnotatedParagraph | undefined
  attr: ParagraphAttribution | undefined
  change: ParagraphChange | undefined
  diffOpen: boolean
  onToggleDiff: () => void
  onOpen: (t: PopTarget, el: HTMLElement) => void
}) {
  const state = a?.state ?? 'ok'
  const md = useMemo(() => (a ? annotateMarkdown(a.text, a.spans) : p.text), [a, p.text])
  const components = useMemo<Components>(() => {
    const byId = new Map((a?.spans ?? []).map((s) => [s.id, s]))
    return {
      a: ({ href, children }) => {
        const ids = annIds(href)
        if (!ids) return <a href={href}>{children}</a>
        const list = ids.map((i) => byId.get(i)).filter((s): s is AnnotationSpan => !!s)
        return <Mark spans={list} full={a!.text} onOpen={(el) => onOpen({ kind: 'spans', para: p.index, ids }, el)}>{children}</Mark>
      },
    }
  }, [a, p.index, onOpen])
  const reasons = a?.reasons ?? []
  const who = change ?? attr
  const canDiff = !!change && change.kind === 'changed' && change.before != null && change.after != null

  return (
    <div id={`para-${p.index}`} className={cx('group relative scroll-mt-24 rounded-lg border-l-4 py-1.5 pl-3 pr-2 sm:pl-4', stateEdge[state] ?? 'border-transparent', stateTint[state])}>
      {(state !== 'ok' || change) && (
        <div className="mb-1 flex flex-wrap items-center gap-1.5">
          {state !== 'ok' && (
            <button
              type="button"
              data-ann
              onClick={(e) => onOpen({ kind: 'para', para: p.index }, e.currentTarget)}
              className={cx('inline-flex max-w-full cursor-pointer items-center gap-1 rounded-full px-2 py-0.5 text-[11.5px] font-semibold hover:opacity-85', stateChip[state])}
              title={reasons.join('\n')}
            >
              <span>{stateWord[state]}</span>
              {reasons[0] && <span className="truncate font-normal opacity-90">· {reasons[0]}</span>}
              {reasons.length > 1 && <span className="shrink-0 font-mono text-[10.5px] opacity-75">+{reasons.length - 1}</span>}
            </button>
          )}
          {change && (
            <ReasonChip
              actorKind={change.actorKind}
              actor={change.actor}
              why={change.kind === 'added' ? `new · ${change.why ?? 'since your last visit'}` : (change.why ?? 'changed since your last visit')}
              onClick={canDiff ? onToggleDiff : undefined}
              title={canDiff ? 'Show what changed since your last visit' : undefined}
            />
          )}
        </div>
      )}
      {!change && attr && (
        <span className="absolute right-1 top-1 z-10 hidden max-w-[60%] group-hover:block">
          <ReasonChip actorKind={attr.actorKind} actor={attr.actor} why={attr.why} title={`Last changed ${relTime(attr.at)}`} className="shadow-card" />
        </span>
      )}
      <div className="md scroll-thin overflow-x-auto">
        <Markdown remarkPlugins={[remarkGfm]} components={components}>
          {md}
        </Markdown>
      </div>
      {canDiff && diffOpen && (
        <div className={cx('fade-in mt-2 rounded-lg border-l-4 bg-surface px-3 py-2 shadow-card', actorBorder(who!.actorKind))}>
          <div className="mb-1 text-[11px] font-semibold uppercase tracking-[0.05em] text-muted">Changed since your last visit</div>
          <MarkdownDiff before={change!.before!} after={change!.after!} onlyChanged className="whitespace-pre-wrap break-words text-[13.5px] leading-[1.6]" />
        </div>
      )}
    </div>
  )
}

/** One highlight in the text. Its look follows the most important span it stands for. */
function Mark({ spans, full, children, onOpen }: { spans: AnnotationSpan[]; full: string; children: ReactNode; onOpen: (el: HTMLElement) => void }) {
  const lead = leadSpan(spans)
  if (!lead) return <>{children}</>
  const own = typeof children === 'string' ? children : Array.isArray(children) ? children.join('') : String(children ?? '')
  const whole = own === full.slice(lead.start, lead.end)
  const title = [...new Set(spans.map((s) => (s.kind === 'finding' ? `${s.label}: ${s.detail}` : s.detail ? `${s.label} — ${s.detail}` : s.label)))].join('\n')
  const common = {
    role: 'button',
    tabIndex: 0,
    title,
    'data-ann': true,
    'data-spans': ` ${spans.map((s) => s.id).join(' ')} `,
    onClick: (e: React.MouseEvent<HTMLElement>) => {
      e.preventDefault()
      e.stopPropagation()
      onOpen(e.currentTarget)
    },
    onKeyDown: (e: React.KeyboardEvent<HTMLElement>) => {
      if (e.key === 'Enter' || e.key === ' ') {
        e.preventDefault()
        onOpen(e.currentTarget)
      }
    },
  }
  switch (lead.kind) {
    case 'tbd':
      return (
        <span {...common} className="mx-px cursor-pointer rounded-md border border-amber/55 bg-amber-soft px-1.5 py-px text-[0.93em] font-semibold text-amber [box-decoration-break:clone] hover:bg-amber/25">
          {whole ? (
            <>
              <span aria-hidden className="mr-1 opacity-70">
                ▢
              </span>
              {lead.label}
            </>
          ) : (
            children
          )}
        </span>
      )
    case 'unsourced':
      return own.startsWith('[') ? (
        <span {...common} className="mx-px inline-flex cursor-pointer items-center gap-0.5 rounded-md bg-red px-1.5 align-[1px] text-[11px] font-semibold text-white hover:opacity-85 dark:text-[#2b0d0d]">
          ⚠ no source
        </span>
      ) : (
        <span {...common} className="cursor-pointer font-semibold text-red underline decoration-red decoration-wavy decoration-[1.5px] underline-offset-4 hover:bg-red-soft">
          {children}
        </span>
      )
    case 'requirement': {
      const tone = lead.severity === 'ok' ? 'bg-teal-soft text-teal-strong' : lead.severity === 'error' ? 'bg-red-soft text-red' : 'bg-amber-soft text-amber'
      const glyph = lead.severity === 'ok' ? '✓' : lead.severity === 'error' ? '✕' : '◐'
      return (
        <span {...common} className={cx('inline-flex cursor-pointer items-center gap-0.5 whitespace-nowrap rounded px-1 font-mono text-[0.86em] font-semibold hover:opacity-80', tone)}>
          {children}
          <span aria-hidden className="text-[0.85em]">
            {glyph}
          </span>
        </span>
      )
    }
    case 'finding':
      return (
        <span
          {...common}
          className={cx(
            'cursor-pointer rounded-sm underline decoration-2 underline-offset-[3px] [box-decoration-break:clone]',
            lead.severity === 'error' ? 'bg-red-soft/45 decoration-red/70 hover:bg-red-soft' : 'bg-amber-soft/45 decoration-amber/80 hover:bg-amber-soft',
          )}
        >
          {children}
        </span>
      )
    default:
      return <span {...common}>{children}</span>
  }
}

function CollapsedRun({ paras, onExpand }: { paras: Para[]; onExpand: () => void }) {
  const heads = [...new Set(paras.map((p) => p.heading).filter(Boolean))] as string[]
  return (
    <button type="button" onClick={onExpand} className="flex w-full cursor-pointer items-center gap-2 rounded-lg border-l-4 border-teal/30 bg-sunken/70 px-3 py-1.5 text-left text-[12.5px] text-muted transition hover:bg-sunken hover:text-fg">
      <Icon name="check" className="size-3.5 text-teal" strokeWidth={2.4} />
      <span className="min-w-0 flex-1 truncate">
        {paras.length} paragraphs fine and unchanged
        {heads.length > 0 && <span className="text-faint"> · {heads.slice(0, 3).join(', ')}{heads.length > 3 ? '…' : ''}</span>}
      </span>
      <span className="font-medium">expand</span>
    </button>
  )
}

function RemovedStrip({ list }: { list: ParagraphChange[] }) {
  const [open, setOpen] = useState(false)
  return (
    <div className="rounded-lg bg-red-soft/40 px-3 py-1.5 text-[12.5px]">
      <button type="button" className="flex w-full cursor-pointer items-center gap-2 text-left text-red" onClick={() => setOpen((x) => !x)}>
        <Icon name="trash" className="size-3.5" />
        <span className="flex-1">
          {list.length} paragraph{list.length > 1 ? 's' : ''} removed since your last visit
        </span>
        <span className="font-medium">{open ? 'hide' : 'show'}</span>
      </button>
      {open && (
        <div className="mt-2 space-y-1.5">
          {list.map((c, i) => (
            <div key={i} className={cx('rounded-lg border-l-4 py-1.5 pl-4 pr-2', actorBorder(c.actorKind), 'bg-red-soft/40')}>
              <div className="mb-1 flex flex-wrap items-center gap-1.5">
                <ReasonChip actorKind={c.actorKind} actor={c.actor} why={c.why ?? 'removed'} />
              </div>
              {c.before && /^\s*\|/.test(c.before) ? <MarkdownBlock text={c.before} tone="removed" /> : <div className="whitespace-pre-wrap text-[13.5px] text-red line-through decoration-red/50">{plain(c.before ?? '')}</div>}
            </div>
          ))}
        </div>
      )}
    </div>
  )
}
