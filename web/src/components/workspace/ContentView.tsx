import { useMutation } from '@tanstack/react-query'
import { useEffect, useMemo, useState } from 'react'
import Markdown from 'react-markdown'
import { Link, useSearchParams } from 'react-router-dom'
import remarkGfm from 'remark-gfm'
import { api } from '../../api/client'
import type { Playbook, SectionDetail } from '../../api/types'
import type { ChangesView, Expectation, ParagraphAttribution, ParagraphChange } from '../../api/workspace'
import { cx, relTime } from '../../lib'
import { usePersona } from '../../persona'
import { PlaybookBody, RoutingSummary } from '../Playbook'
import { Button, Card, Empty, ErrorBox, Icon, inputCls, Skeleton } from '../ui'
import { actorBar, actorBorder, actorTint, flashTo, QNum, ReasonChip } from './common'
import { InlineDiff } from './InlineDiff'
import { hasTbd, paragraphsOf, plain, splitSegments, type Para, type Segment } from './paragraphs'


type Block = { kind: 'seg'; s: Segment } | { kind: 'run'; segs: Segment[]; paras: Para[] }

export function ContentView({
  d,
  drafting,
  onSaved,
  playbook,
  playbookLoading,
  changes,
  expectations,
  questionRank,
  focus,
}: {
  d: SectionDetail
  drafting: boolean
  onSaved: () => Promise<void>
  playbook: Playbook | null
  playbookLoading: boolean
  changes: ChangesView | null
  expectations: Expectation[] | null
  /** question id → position among the persona's questions (①②③) */
  questionRank: Map<string, number>
  focus: { index: number; nonce: number } | null
}) {
  const { persona } = usePersona()
  const [params] = useSearchParams()
  const [tab, setTab] = useState<'content' | 'playbook'>(params.get('view') === 'playbook' ? 'playbook' : 'content')
  const [editing, setEditing] = useState(false)
  const [text, setText] = useState(d.section.content)
  const [showChanges, setShowChanges] = useState(true)
  const [expanded, setExpanded] = useState<Set<number>>(() => new Set())
  const [openWhy, setOpenWhy] = useState<number | null>(null)

  const save = useMutation({
    mutationFn: () => api.saveContent(d.section.id, text, persona.name),
    onSuccess: async () => {
      await onSaved()
      setEditing(false)
    },
  })

  const segments = useMemo(() => splitSegments(d.section.content), [d.section.content])
  const paras = useMemo(() => paragraphsOf(segments), [segments])
  const attr = useMemo(() => new Map((changes?.current ?? []).map((a) => [a.index, a])), [changes])
  const changed = useMemo(() => new Map((changes?.paragraphs ?? []).filter((p) => p.kind !== 'removed').map((p) => [p.index, p])), [changes])
  // removed paragraphs carry their index in the OLD content, so they are listed apart, not placed in the text
  const removedList = useMemo(() => (changes?.paragraphs ?? []).filter((p) => p.kind === 'removed'), [changes])
  const gaps = useMemo(() => {
    const m = new Map<number, Expectation[]>()
    for (const e of expectations ?? []) if (e.state !== 'done' && e.paragraph != null) m.set(e.paragraph, [...(m.get(e.paragraph) ?? []), e])
    return m
  }, [expectations])

  const focusMode = !!changes && showChanges
  const quiet = (p: Para) => !changed.has(p.index) && !gaps.has(p.index) && !hasTbd(p.text) && !expanded.has(p.index)
  const blocks: Block[] = (() => {
    if (!focusMode) return segments.map((g) => ({ kind: 'seg', s: g }))
    const out: Block[] = []
    let run: Segment[] = []
    const flush = () => {
      // headings / rules after the last quiet paragraph stay visible: they introduce the next shown paragraph
      let end = run.length
      while (end > 0 && run[end - 1]!.kind !== 'para') end--
      const body = run.slice(0, end)
      const tail = run.slice(end)
      const n = body.filter((g) => g.kind === 'para').length
      if (n >= 2) out.push({ kind: 'run', segs: body, paras: paragraphsOf(body) })
      else for (const g of body) out.push({ kind: 'seg', s: g })
      for (const g of tail) out.push({ kind: 'seg', s: g })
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

  const changedCount = changed.size + removedList.length
  const collapsedRuns = blocks.filter((b) => b.kind === 'run').length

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
        {tab === 'content' && !editing && changes && (
          <span className="hidden items-center gap-3 text-xs text-muted md:inline-flex">
            <span className="inline-flex items-center gap-1.5">
              <span className="h-3.5 w-1 rounded-full bg-violet" />
              AI changed
            </span>
            <span className="inline-flex items-center gap-1.5">
              <span className="h-3.5 w-1 rounded-full bg-teal" />
              people changed
            </span>
            {(gaps.size > 0 || paras.some((p) => hasTbd(p.text))) && (
              <span className="inline-flex items-center gap-1.5">
                <span className="h-3.5 w-1 rounded-full bg-amber" />
                open point
              </span>
            )}
          </span>
        )}
        <div className="ml-auto flex items-center gap-2">
          {tab === 'content' && !editing && changes && (
            <label className="inline-flex cursor-pointer items-center gap-2 text-[12.5px]">
              <input type="checkbox" checked={showChanges} onChange={(e) => setShowChanges(e.target.checked)} className="size-4 accent-[var(--violet)]" />
              Show changes since last visit
              {changedCount > 0 && <span className="rounded-full bg-violet-soft px-1.5 font-mono text-[11px] text-violet">{changedCount}</span>}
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

      <div className="px-4 py-4 sm:px-5">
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
          <div className={cx('space-y-1.5 transition-opacity', drafting && 'opacity-60')}>
            {collapsedRuns > 1 && (
              <div className="flex justify-end">
                <button className="cursor-pointer text-[12px] text-muted hover:text-fg" onClick={() => setExpanded(new Set(paras.map((p) => p.index)))}>
                  Expand all
                </button>
              </div>
            )}
            {focusMode && removedList.length > 0 && <RemovedStrip list={removedList} />}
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
                <ParagraphBlock
                  key={`p-${b.s.index}`}
                  p={b.s}
                  attr={attr.get(b.s.index)}
                  change={changed.get(b.s.index)}
                  gaps={gaps.get(b.s.index) ?? []}
                  focusMode={focusMode}
                  questionRank={questionRank}
                  open={openWhy === b.s.index}
                  onToggle={() => setOpenWhy((x) => (x === (b.s as Para).index ? null : (b.s as Para).index))}
                />
              ),
            )}
          </div>
        )}
      </div>
    </Card>
  )
}

function CollapsedRun({ paras, onExpand }: { paras: Para[]; onExpand: () => void }) {
  const heads = [...new Set(paras.map((p) => p.heading).filter(Boolean))] as string[]
  return (
    <button type="button" onClick={onExpand} className="flex w-full cursor-pointer items-center gap-2 rounded-lg bg-sunken/80 px-3 py-1.5 text-left text-[12.5px] text-muted transition hover:bg-sunken hover:text-fg">
      <Icon name="check" className="size-3.5 text-teal" strokeWidth={2.4} />
      <span className="min-w-0 flex-1 truncate">
        {paras.length} paragraphs unchanged, no open points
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
            <RemovedBlock key={i} c={c} />
          ))}
        </div>
      )}
    </div>
  )
}

function RemovedBlock({ c }: { c: ParagraphChange }) {
  return (
    <div className={cx('rounded-lg border-l-4 py-1.5 pl-4 pr-2', actorBorder(c.actorKind), 'bg-red-soft/40')}>
      <div className="mb-1 flex flex-wrap items-center gap-1.5">
        <ReasonChip actorKind={c.actorKind} actor={c.actor} why={c.why ?? 'removed'} />
        <span className="text-[11.5px] font-semibold text-red">removed</span>
      </div>
      <div className="whitespace-pre-wrap text-[13.5px] text-red line-through decoration-red/50">{plain(c.before ?? '')}</div>
    </div>
  )
}

function ParagraphBlock({
  p,
  attr,
  change,
  gaps,
  focusMode,
  questionRank,
  open,
  onToggle,
}: {
  p: Para
  attr: ParagraphAttribution | undefined
  change: ParagraphChange | undefined
  gaps: Expectation[]
  focusMode: boolean
  questionRank: Map<string, number>
  open: boolean
  onToggle: () => void
}) {
  const tbd = hasTbd(p.text)
  const hot = focusMode && !!change
  const attention = tbd || gaps.length > 0
  const who = change ?? attr
  const showDiff = hot && change!.kind === 'changed' && change!.before != null && change!.after != null

  const border = hot ? actorBorder(change!.actorKind) : attention ? 'border-amber' : 'border-transparent'
  const bg = hot ? actorTint(change!.actorKind) : attention ? 'bg-amber-soft/30' : ''

  return (
    <div id={`para-${p.index}`} className={cx('group relative scroll-mt-24 rounded-lg border-l-4 py-1.5 pl-4 pr-2', border, bg)}>
      {/* who last touched it: a faint bar when not highlighted */}
      {!hot && !attention && attr && <span className={cx('absolute inset-y-1.5 -left-1 w-1 rounded-full opacity-25', actorBar(attr.actorKind))} />}
      {(hot || attention) && (
        <div className="mb-1 flex flex-wrap items-center gap-1.5">
          {hot && <ReasonChip actorKind={change!.actorKind} actor={change!.actor} why={change!.why ?? (change!.kind === 'added' ? 'new paragraph' : 'changed')} onClick={onToggle} title="Who changed it and why" />}
          {hot && change!.kind === 'added' && <span className="text-[11px] font-semibold uppercase tracking-[0.05em] text-muted">new</span>}
          {gaps.map((e) => (
            <span key={e.key} className="inline-flex items-center gap-1 rounded-full bg-amber-soft px-2 py-0.5 text-[11.5px] font-semibold text-amber" title={`${e.text} · ${e.state}`}>
              {e.questionId && questionRank.has(e.questionId) ? (
                <>
                  waits for <QNum n={questionRank.get(e.questionId)!} small />
                </>
              ) : e.state === 'decision' ? (
                'decision'
              ) : (
                e.state
              )}
              <span className="font-normal opacity-85">· {e.text}</span>
            </span>
          ))}
          {tbd && gaps.length === 0 && <span className="rounded-full bg-amber-soft px-2 py-0.5 text-[11.5px] font-semibold text-amber">TBD</span>}
        </div>
      )}
      {!hot && who && (
        <span className="absolute right-1 top-1 z-10 hidden max-w-[60%] group-hover:block">
          <ReasonChip actorKind={who.actorKind} actor={who.actor} why={who.why} onClick={onToggle} title={attr ? `Last changed ${relTime(attr.at)}` : undefined} className="shadow-card" />
        </span>
      )}
      {showDiff ? (
        <InlineDiff before={plain(change!.before!)} after={plain(change!.after!)} />
      ) : (
        <div className="md scroll-thin overflow-x-auto">
          <Markdown remarkPlugins={[remarkGfm]}>{p.text}</Markdown>
        </div>
      )}
      {open && who && (
        <div className="fade-in mt-2 rounded-lg border border-line bg-surface px-3 py-2 text-[12.5px] shadow-card">
          <div className="flex flex-wrap items-center gap-x-2 text-muted">
            <span className="font-semibold text-fg">{who.actorKind === 'ai' ? 'AI' : who.actor}</span>
            {attr && <span>· {relTime(attr.at)}</span>}
            {who.revisionId != null && <span className="font-mono text-[11px]">· revision #{who.revisionId}</span>}
          </div>
          {who.why && <div className="mt-0.5">because: {who.why}</div>}
          {change && change.kind === 'changed' && change.before != null && change.after != null && !showDiff && (
            <InlineDiff before={plain(change.before)} after={plain(change.after)} className="mt-1.5 whitespace-pre-wrap break-words rounded-md bg-sunken/70 px-2 py-1.5 text-[12.5px] leading-[1.6]" />
          )}
        </div>
      )}
    </div>
  )
}
