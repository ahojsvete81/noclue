import { useMutation } from '@tanstack/react-query'
import { useEffect, useLayoutEffect, useRef, useState, type ReactNode } from 'react'
import { createPortal } from 'react-dom'
import Markdown from 'react-markdown'
import remarkGfm from 'remark-gfm'
import { api } from '../../api/client'
import type { SectionDetail, SectionPatch } from '../../api/types'
import type { AnnotatedParagraph, AnnotationSpan, AnnotationsView, GhostBlock } from '../../api/workspace'
import { cx, errorText } from '../../lib'
import { usePersona } from '../../persona'
import { usePatchDecision } from '../AnswerReview'
import { FileDrop } from '../FileDrop'
import { Button, Icon, inputCls, Spinner } from '../ui'
import { leadSpan } from './annotate'
import { MarkdownBlock, MarkdownDiff } from './MarkdownDiff'
import { QuestionForm } from './OnlyYouKnow'
import type { WorkspaceSource } from './source'

export type PopTarget = { kind: 'spans'; para: number; ids: number[] } | { kind: 'para'; para: number } | { kind: 'ghost'; key: string }
export interface PopState {
  target: PopTarget
  /** viewport rect of the clicked element */
  rect: { top: number; left: number; bottom: number; right: number }
}

const kindTitle: Record<string, string> = {
  tbd: 'Placeholder to fill',
  unsourced: 'Figure without a source',
  requirement: 'Client requirement',
  finding: 'Where we lose points',
  changed: 'AI proposes a change',
}
const toneOf = (sev: string | undefined) =>
  sev === 'error' ? 'text-red bg-red-soft' : sev === 'warn' ? 'text-amber bg-amber-soft' : sev === 'ok' ? 'text-teal-strong bg-teal-soft' : sev === 'ai' ? 'text-violet bg-violet-soft' : 'text-muted bg-sunken'

/** ONE small popover for whatever was clicked in the annotated text: the question that fills it, upload, a waiting
 *  proposal to accept, or "ask AI to fix this" (assistant chat → a proposal to accept here). */
export function ActionPopover({
  pop,
  ann,
  d,
  src,
  onChanged,
  onClose,
}: {
  pop: PopState
  ann: AnnotationsView
  d: SectionDetail
  src: WorkspaceSource
  onChanged: () => Promise<void>
  onClose: () => void
}) {
  const ref = useRef<HTMLDivElement>(null)
  const [pos, setPos] = useState<{ top: number; left: number } | null>(null)
  const phone = typeof window !== 'undefined' && window.innerWidth < 640

  useLayoutEffect(() => {
    if (phone) return
    const w = Math.min(420, window.innerWidth - 24)
    const h = ref.current?.offsetHeight ?? 260
    const below = pop.rect.bottom + 8
    const top = below + h > window.innerHeight - 8 && pop.rect.top - h - 8 > 8 ? pop.rect.top - h - 8 : below
    const left = Math.max(12, Math.min(pop.rect.left, window.innerWidth - w - 12))
    setPos({ top: top + window.scrollY, left: left + window.scrollX })
  }, [pop, phone])

  useEffect(() => {
    const key = (e: KeyboardEvent) => e.key === 'Escape' && onClose()
    const down = (e: MouseEvent) => {
      const t = e.target as Node
      if (ref.current && !ref.current.contains(t) && !(t as HTMLElement).closest?.('[data-ann]')) onClose()
    }
    window.addEventListener('keydown', key)
    window.addEventListener('mousedown', down)
    return () => {
      window.removeEventListener('keydown', key)
      window.removeEventListener('mousedown', down)
    }
  }, [onClose])

  const t = pop.target
  const para = t.kind === 'ghost' ? null : ann.paragraphs[t.para]
  const ghost = t.kind === 'ghost' ? ann.ghosts.find((g) => g.key === t.key) : null
  const body = para ? <ParagraphBody t={t} p={para} d={d} src={src} onChanged={onChanged} onClose={onClose} /> : ghost ? <GhostBody g={ghost} d={d} src={src} onChanged={onChanged} onClose={onClose} /> : null

  return createPortal(
    <>
      {phone && <div className="fixed inset-0 z-40 bg-black/25" onClick={onClose} />}
      <div
        ref={ref}
        role="dialog"
        className={cx(
          'fade-in z-50 overflow-y-auto border border-line bg-surface shadow-pop',
          phone ? 'fixed inset-x-0 bottom-0 max-h-[80vh] rounded-t-2xl p-4' : 'absolute max-h-[70vh] w-[min(420px,calc(100vw-24px))] rounded-xl p-3.5',
        )}
        style={phone ? undefined : { top: pos?.top ?? -9999, left: pos?.left ?? 0 }}
      >
        <button className="absolute right-2.5 top-2.5 cursor-pointer rounded p-1 text-muted hover:bg-sunken hover:text-fg" aria-label="Close" onClick={onClose}>
          <Icon name="x" className="size-4" />
        </button>
        {body}
      </div>
    </>,
    document.body,
  )
}

function Head({ tone, title, children }: { tone: string; title: string; children?: ReactNode }) {
  return (
    <div className="pr-7">
      <span className={cx('inline-flex items-center rounded-full px-2 py-0.5 text-[11px] font-semibold uppercase tracking-[0.05em]', tone)}>{title}</span>
      {children && <div className="mt-1.5 text-[13.5px] font-semibold leading-snug">{children}</div>}
    </div>
  )
}

function ParagraphBody({ t, p, d, src, onChanged, onClose }: { t: PopTarget; p: AnnotatedParagraph; d: SectionDetail; src: WorkspaceSource; onChanged: () => Promise<void>; onClose: () => void }) {
  const spans = t.kind === 'spans' ? p.spans.filter((s) => t.ids.includes(s.id)) : []
  const lead = leadSpan(spans)
  const text = (s: AnnotationSpan) => p.text.slice(s.start, s.end)
  const question = spans.map((s) => s.questionId).filter(Boolean).map((id) => d.section.questions.find((q) => q.id === id && q.status === 'open')).find(Boolean)
  const where = p.heading ? ` under “${p.heading}”` : ''
  const ask = (() => {
    if (!lead) return `Improve the paragraph${where} so that it closes what is open: ${p.reasons.join('; ') || 'make it concrete and evaluator-ready'}. Paragraph: “${p.text.slice(0, 400)}”. Do not invent facts; keep [TBD: …] where no source gives the answer.`
    switch (lead.kind) {
      case 'tbd':
        return `Fill the placeholder “${text(lead)}” in the paragraph${where} from the RFP, the knowledge base, the section materials or the answers. If none of them gives it, keep the placeholder and tell me exactly what you need from me.`
      case 'unsourced':
        return `The figure “${text(spans.find((s) => s.kind === 'unsourced' && !/^\[/.test(text(s))) ?? lead)}” in the paragraph${where} has no source. Find the document that backs it and keep it, or replace it with [TBD: …] if nothing backs it.`
      case 'requirement':
        return `Make the compliance answer for ${text(lead)} complete and correct (${lead.detail ?? lead.label}). Do not invent evidence; keep [TBD] where we lack it.`
      case 'finding':
        return `The AI judge says: “${lead.detail}” (about: “${text(lead).slice(0, 200)}”). Fix this in the section without inventing facts.`
      default:
        return `Improve the paragraph${where}.`
    }
  })()
  const title = lead ? (kindTitle[lead.kind] ?? lead.kind) : p.state === 'changed' ? 'AI proposes a change' : p.state === 'problem' ? 'Blocks approval' : p.state === 'partial' ? 'Open points here' : 'Paragraph'
  const tone = lead ? toneOf(lead.severity) : p.state === 'problem' ? toneOf('error') : p.state === 'changed' ? toneOf('ai') : p.state === 'partial' ? toneOf('warn') : toneOf('ok')
  const showProposal = !!p.proposal && (t.kind === 'para' || !lead)

  return (
    <div className="space-y-3">
      <Head tone={tone} title={title}>
        {lead ? (lead.kind === 'tbd' ? lead.label : lead.kind === 'finding' ? lead.detail : lead.label) : p.heading ?? null}
      </Head>
      {lead && lead.kind !== 'finding' && lead.detail && <div className="text-[12.5px] text-muted">{lead.detail}</div>}
      {spans.length > 1 && (
        <ul className="space-y-1 text-[12px]">
          {spans
            .filter((s) => s !== lead)
            .slice(0, 3)
            .map((s) => (
              <li key={s.id} className="flex items-start gap-1.5">
                <span className={cx('mt-0.5 shrink-0 rounded px-1 text-[10.5px] font-semibold', toneOf(s.severity))}>{kindTitle[s.kind] ?? s.kind}</span>
                <span className="text-fg/85">{s.kind === 'finding' ? s.detail : s.label}</span>
              </li>
            ))}
        </ul>
      )}
      {t.kind === 'para' && p.reasons.length > 0 && (
        <ul className="space-y-0.5 text-[12.5px]">
          {p.reasons.map((r, i) => (
            <li key={i} className="flex gap-1.5">
              <span className={p.state === 'problem' ? 'text-red' : 'text-amber'}>•</span>
              {r}
            </li>
          ))}
        </ul>
      )}
      {showProposal && <ProposalBlock p={p} d={d} onChanged={onChanged} onClose={onClose} />}
      {question && (
        <div className="rounded-lg border border-violet/30 bg-violet-soft/25 p-2.5">
          <div className="mb-1.5 text-[11px] font-semibold uppercase tracking-[0.05em] text-violet">Only you know — answer here</div>
          <QuestionForm q={question} d={d} src={src} onChanged={onChanged} onAnswered={onClose} />
        </div>
      )}
      <Actions ask={ask} d={d} src={src} onChanged={onChanged} onClose={onClose} upload={lead?.kind === 'unsourced' || lead?.kind === 'tbd' || lead?.kind === 'requirement'} />
    </div>
  )
}

function GhostBody({ g, d, src, onChanged, onClose }: { g: GhostBlock; d: SectionDetail; src: WorkspaceSource; onChanged: () => Promise<void>; onClose: () => void }) {
  const question = g.questionId ? d.section.questions.find((q) => q.id === g.questionId && q.status === 'open') : undefined
  const patch = g.patchId != null ? d.patches.find((p) => p.id === g.patchId && p.status === 'proposed') : undefined
  const title = g.kind === 'proposed' ? 'AI proposes a new paragraph' : g.kind === 'decision' ? 'Decision needed' : g.kind === 'confirm' ? 'Not confirmed yet' : 'Missing'
  const tone = g.kind === 'proposed' ? toneOf('ai') : g.kind === 'missing' ? toneOf('error') : toneOf('warn')
  const ask =
    g.kind === 'decision'
      ? null
      : `Draft the missing part “${g.text}”${g.heading ? ` under “${g.heading}”` : ''} where it belongs in the section. Use only the RFP, the knowledge base, the materials and the answers; mark what we do not know as [TBD: …].`
  return (
    <div className="space-y-3">
      <Head tone={tone} title={title}>
        {g.kind === 'proposed' ? null : g.text}
      </Head>
      {g.kind !== 'proposed' && (
        <div className="text-[12px] text-muted">
          {g.points > 0 && <span className="font-mono">{g.points} points</span>}
          {g.detail && <span> · {g.detail}</span>}
        </div>
      )}
      {g.kind === 'proposed' && (
        <>
          <MarkdownBlock text={g.text} tone="added" />
          {patch && <PatchButtons patch={patch} onChanged={onChanged} onClose={onClose} />}
        </>
      )}
      {question && (
        <div className="rounded-lg border border-violet/30 bg-violet-soft/25 p-2.5">
          <div className="mb-1.5 text-[11px] font-semibold uppercase tracking-[0.05em] text-violet">Only you know — answer here</div>
          <QuestionForm q={question} d={d} src={src} onChanged={onChanged} onAnswered={onClose} />
        </div>
      )}
      {g.kind === 'decision' && <DecisionBox text={g.text} d={d} onChanged={onChanged} />}
      {g.kind !== 'proposed' && ask && <Actions ask={ask} d={d} src={src} onChanged={onChanged} onClose={onClose} upload={g.action === 'upload' || g.action === 'kb' || !question} aiLabel="Let AI draft" />}
    </div>
  )
}

function ProposalBlock({ p, d, onChanged, onClose }: { p: AnnotatedParagraph; d: SectionDetail; onChanged: () => Promise<void>; onClose: () => void }) {
  const prop = p.proposal!
  const patch = d.patches.find((x) => x.id === prop.patchId && x.status === 'proposed')
  return (
    <div className="space-y-2 rounded-lg border border-violet/35 bg-violet-soft/25 p-2.5">
      <div className="text-[12.5px]">
        <span className="font-semibold text-violet">Change #{prop.patchId}</span> <span className="text-fg/85">{prop.summary}</span>
      </div>
      {prop.change === 'removed' || prop.after == null ? <MarkdownBlock text={p.text} tone="removed" /> : <MarkdownDiff before={p.text} after={prop.after} onlyChanged className="whitespace-pre-wrap break-words text-[13px] leading-[1.6]" />}
      {patch && <PatchButtons patch={patch} onChanged={onChanged} onClose={onClose} />}
    </div>
  )
}

function PatchButtons({ patch, onChanged, onClose }: { patch: SectionPatch; onChanged: () => Promise<void>; onClose: () => void }) {
  const { busy, err, decide } = usePatchDecision(async () => {
    await onChanged()
    onClose()
  })
  return (
    <div>
      <div className="flex flex-wrap items-center gap-2">
        <Button size="sm" variant="teal" icon="check" loading={busy?.kind === 'accept'} disabled={!!busy} onClick={() => decide(patch, 'accept')}>
          Accept change #{patch.id}
        </Button>
        <Button size="sm" variant="ghost" loading={busy?.kind === 'reject'} disabled={!!busy} onClick={() => decide(patch, 'reject')}>
          Reject
        </Button>
        <span className="text-[11.5px] text-muted">applies the whole change</span>
      </div>
      {err && <div className="mt-1 text-[12px] text-red">{errorText(err.e)}</div>}
    </div>
  )
}

/** Ask the assistant (chat) to fix exactly this; its proposal can be accepted right here. */
function Actions({ ask, d, src, onChanged, onClose, upload, aiLabel = 'Ask AI to fix this' }: { ask: string; d: SectionDetail; src: WorkspaceSource; onChanged: () => Promise<void>; onClose: () => void; upload: boolean; aiLabel?: string }) {
  const { persona } = usePersona()
  const [showUpload, setShowUpload] = useState(false)
  const chat = useMutation({ mutationFn: () => api.chat(d.section.id, ask, persona.name), onSuccess: () => onChanged() })
  const up = useMutation({ mutationFn: (f: File) => src.upload(d.section.id, f, persona.name), onSuccess: () => onChanged() })
  const patch = chat.data?.patch ?? null
  const reply = chat.data?.messages.filter((m) => m.role === 'assistant').at(-1)?.content
  return (
    <div className="space-y-2 border-t border-line pt-2.5">
      {!chat.data && (
        <div className="flex flex-wrap items-center gap-2">
          <Button size="sm" variant="violet" icon="sparkle" loading={chat.isPending} onClick={() => chat.mutate()}>
            {chat.isPending ? 'AI is writing a proposal…' : aiLabel}
          </Button>
          {upload && !src.fixture && (
            <Button size="sm" variant="secondary" icon="upload" onClick={() => setShowUpload((x) => !x)}>
              Upload a document
            </Button>
          )}
        </div>
      )}
      {chat.isPending && (
        <div className="flex items-center gap-2 text-[12px] text-violet">
          <Spinner className="size-3.5" /> nothing changes until you accept
        </div>
      )}
      {chat.error && <div className="text-[12px] text-red">{errorText(chat.error)}</div>}
      {chat.data &&
        (patch && patch.status === 'proposed' ? (
          <div className="space-y-2 rounded-lg border border-violet/35 bg-violet-soft/25 p-2.5">
            <div className="text-[12.5px]">
              <span className="font-semibold text-violet">Proposal #{patch.id}</span> <span className="text-fg/85">{patch.summary}</span>
            </div>
            <PatchButtons patch={patch} onChanged={onChanged} onClose={onClose} />
          </div>
        ) : (
          <div className="md rounded-lg bg-sunken/70 px-2.5 py-2 !text-[12.5px] text-fg/85">
            <Markdown remarkPlugins={[remarkGfm]}>{reply ? reply.slice(0, 900) : 'The AI did not propose a change.'}</Markdown>
          </div>
        ))}
      {showUpload && (
        <div>
          <FileDrop compact busy={up.isPending} label="Drop the document" hint="Goes to the section materials; re-analyze or ask AI to use it" onFiles={(f) => up.mutate(f[0]!)} />
          {up.isSuccess && <div className="mt-1 text-[12px] text-teal-strong">Uploaded {up.data?.fileName}.</div>}
          {up.error && <div className="mt-1 text-[12px] text-red">{errorText(up.error)}</div>}
        </div>
      )}
    </div>
  )
}

/** A decision only the bid team can take: say it in one line, the AI writes it into the section as a proposal. */
function DecisionBox({ text, d, onChanged }: { text: string; d: SectionDetail; onChanged: () => Promise<void> }) {
  const { persona } = usePersona()
  const [value, setValue] = useState('')
  const chat = useMutation({
    mutationFn: () => api.chat(d.section.id, `Decision by ${persona.name} on “${text}”: ${value.trim()}. Update the section accordingly; do not invent anything beyond this decision.`, persona.name),
    onSuccess: () => onChanged(),
  })
  const patch = chat.data?.patch ?? null
  return (
    <div className="space-y-2">
      {!chat.data ? (
        <form
          className="flex items-end gap-2"
          onSubmit={(e) => {
            e.preventDefault()
            if (value.trim()) chat.mutate()
          }}
        >
          <textarea rows={1} className={cx(inputCls, 'min-h-9 resize-y py-1.5 text-[13px]')} placeholder="Your decision in one line…" value={value} onChange={(e) => setValue(e.target.value)} />
          <Button size="sm" type="submit" variant="violet" icon="sparkle" loading={chat.isPending} disabled={!value.trim()}>
            Write it in
          </Button>
        </form>
      ) : patch ? (
        <div className="text-[12.5px] text-violet">Proposal #{patch.id} is ready — review it in the text (violet).</div>
      ) : (
        <div className="text-[12.5px] text-muted">The AI did not propose a change.</div>
      )}
      {chat.error && <div className="text-[12px] text-red">{errorText(chat.error)}</div>}
    </div>
  )
}
