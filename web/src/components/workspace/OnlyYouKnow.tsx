import { useMutation } from '@tanstack/react-query'
import { useEffect, useState } from 'react'
import type { SectionDetail, SectionQuestion, SourceRef } from '../../api/types'
import { cx } from '../../lib'
import { usePersona } from '../../persona'
import { assigneeOf } from '../AnswerReview'
import { FileDrop } from '../FileDrop'
import { Avatar, Button, Card, ErrorBox, Icon, inputCls } from '../ui'
import { flashTo, QNum } from './common'
import type { WorkspaceSource } from './source'

const TOP = 3

/** "N things only you know": the top 3 open questions for the acting persona, in closed form; the rest collapsed. */
export function OnlyYouKnow({
  d,
  src,
  questions,
  proposals,
  onChanged,
  onOpenProposals,
  focus,
  expertName,
}: {
  d: SectionDetail
  src: WorkspaceSource
  /** already filtered for the persona and sorted, top first */
  questions: SectionQuestion[]
  proposals: number
  onChanged: () => Promise<void>
  onOpenProposals: () => void
  focus: { id: string; nonce: number } | null
  expertName: (id: number | null | undefined) => string | undefined
}) {
  const { persona } = usePersona()
  const [more, setMore] = useState(false)
  const allOpen = d.section.questions.filter((q) => q.status === 'open').length
  const bidOwner = persona.expertId == null

  useEffect(() => {
    if (!focus) return
    if (questions.findIndex((q) => q.id === focus.id) >= TOP) setMore(true)
    const t = setTimeout(() => flashTo(`oq-${focus.id}`), 60)
    return () => clearTimeout(t)
  }, [focus, questions])

  if (questions.length === 0)
    return (
      <Card className="flex items-center gap-3 px-4 py-3">
        <span className="grid size-8 place-items-center rounded-full bg-teal-soft text-teal">
          <Icon name="check" className="size-4" strokeWidth={2.4} />
        </span>
        <div className="min-w-0 flex-1 text-[13px]">
          <div className="font-semibold">Nothing only you know right now</div>
          <div className="text-muted">{allOpen > 0 ? `${allOpen} open question${allOpen > 1 ? 's' : ''} wait for other experts` : 'No open questions in this section'}</div>
        </div>
        {proposals > 0 && <ProposalsLink n={proposals} onClick={onOpenProposals} />}
      </Card>
    )

  const top = questions.slice(0, TOP)
  const rest = questions.slice(TOP)
  const minutes = Math.max(1, top.length * 2)

  return (
    <Card className="border-2 border-violet/70">
      <div className="flex items-baseline justify-between gap-3 px-4 pb-1 pt-3.5">
        <span className="text-[16px] font-semibold tracking-[-0.01em]">
          {questions.length} thing{questions.length > 1 ? 's' : ''} only {bidOwner ? 'your experts' : 'you'} know
        </span>
        <span className="text-[12.5px] text-muted">~{minutes} min</span>
      </div>
      {bidOwner && <div className="px-4 text-[12px] text-muted">As bid owner you see every expert's questions.</div>}
      <div className="space-y-4 px-4 py-3">
        {top.map((q, i) => (
          <QuestionForm key={q.id} q={q} n={i} d={d} src={src} onChanged={onChanged} assignee={bidOwner ? expertName(assigneeOf(q, d)) : undefined} />
        ))}
      </div>
      {rest.length > 0 && (
        <div className="border-t border-line px-4 py-2.5">
          <button className="flex cursor-pointer items-center gap-1 text-[12.5px] font-medium text-muted hover:text-fg" onClick={() => setMore((x) => !x)}>
            <Icon name="chevron" className={cx('size-3.5 transition', more && 'rotate-90')} />
            {rest.length} more question{rest.length > 1 ? 's' : ''}
          </button>
          {more && (
            <div className="mt-3 space-y-4">
              {rest.map((q, i) => (
                <QuestionForm key={q.id} q={q} n={TOP + i} d={d} src={src} onChanged={onChanged} assignee={bidOwner ? expertName(assigneeOf(q, d)) : undefined} />
              ))}
            </div>
          )}
        </div>
      )}
      {proposals > 0 && (
        <div className="border-t border-line px-4 py-2.5 text-[12.5px] text-muted">
          The rest AI handles itself: <ProposalsLink n={proposals} onClick={onOpenProposals} />
        </div>
      )}
    </Card>
  )
}

function ProposalsLink({ n, onClick }: { n: number; onClick: () => void }) {
  return (
    <button className="cursor-pointer font-semibold text-violet hover:underline" onClick={onClick}>
      {n} proposal{n > 1 ? 's' : ''} ready to review
    </button>
  )
}

function sourceLabel(s: SourceRef | null | undefined) {
  if (!s) return null
  const kind: Record<string, string> = { rfp: 'the RFP', kb_document: 'the knowledge base', kb_project: 'a reference project', material: 'section material', expert: 'an expert' }
  const ref = s.ref.replace(/^(kb_document|kb_project|expert):/, '')
  return `${kind[s.kind] ?? s.kind}${ref && !/^\d+$/.test(ref) ? ` · ${ref}` : ''}`
}

/** One open question in its closed form (confirm / choice / number / upload / text); also used in the text's action popover. */
export function QuestionForm({ q, n, d, src, onChanged, assignee, onAnswered }: { q: SectionQuestion; n?: number; d: SectionDetail; src: WorkspaceSource; onChanged: () => Promise<void>; assignee?: string; onAnswered?: () => void }) {
  const { persona } = usePersona()
  const options = q.options ?? []
  const kind = q.kind === 'confirm' && !q.suggestion ? 'text' : q.kind === 'choice' && options.length === 0 ? 'text' : (q.kind ?? 'text')
  const [value, setValue] = useState(kind === 'confirm' || kind === 'number' ? (q.suggestion ?? '') : '')
  const [picked, setPicked] = useState<string | null>(null)
  const [other, setOther] = useState(false)
  const item = q.itemKey ? d.section.items.find((i) => i.key === q.itemKey) : undefined
  const src_ = sourceLabel(q.suggestionSource)

  const answer = useMutation({
    mutationFn: async (a: { text: string; file?: File }) => {
      if (a.file) await src.upload(d.section.id, a.file, persona.name)
      return src.answer(d.section.id, q.id, a.text, persona.name)
    },
    onSuccess: async () => {
      await onChanged()
      onAnswered?.()
    },
  })
  const send = (text: string) => text.trim() && !answer.isPending && answer.mutate({ text: text.trim() })
  const numberAnswer = () => (value.trim() ? `${value.trim()}${q.unit ? ` ${q.unit}` : ''}` : '')

  return (
    <div id={`oq-${q.id}`} className="scroll-mt-24 space-y-2 rounded-lg">
      <div className="flex items-start gap-2">
        {n != null && <QNum n={n} />}
        <div className="min-w-0 flex-1">
          <div className="text-[13.5px] font-semibold leading-5">{q.text}</div>
          {(item || assignee) && (
            <div className="mt-0.5 flex flex-wrap items-center gap-x-2 text-[11.5px] text-muted">
              {assignee && (
                <span className="inline-flex items-center gap-1">
                  <Avatar name={assignee} className="size-4 text-[8px]" /> {assignee}
                </span>
              )}
              {item && <span>fills “{item.text}”</span>}
            </div>
          )}
        </div>
      </div>

      <div className={n != null ? 'pl-6' : ''}>
        {kind === 'confirm' ? (
          <form
            className="flex flex-wrap items-center gap-2"
            onSubmit={(e) => {
              e.preventDefault()
              send(value)
            }}
          >
            <input className={cx(inputCls, 'h-10 w-auto min-w-0 flex-1 basis-[140px] font-semibold')} value={value} onChange={(e) => setValue(e.target.value)} aria-label={q.text} />
            <Button type="submit" variant={value === q.suggestion ? 'teal' : 'primary'} icon="check" className="h-10" loading={answer.isPending} disabled={!value.trim()}>
              {value === q.suggestion ? 'Confirm' : 'Answer'}
            </Button>
          </form>
        ) : kind === 'choice' ? (
          <div className="space-y-2">
            <div className="flex flex-wrap gap-2">
              {options.map((o) => (
                <button
                  key={o}
                  type="button"
                  onClick={() => {
                    setPicked(o)
                    setOther(false)
                  }}
                  className={cx(
                    'min-h-10 cursor-pointer rounded-full border px-3.5 text-[13px] font-semibold transition',
                    picked === o ? 'border-violet bg-violet text-white dark:text-[#120d2b]' : 'border-line bg-surface hover:border-line-strong',
                  )}
                >
                  {o}
                  {o === q.suggestion && <span className={cx('ml-1 text-[11px] font-medium', picked === o ? 'opacity-85' : 'text-violet')}>· AI pick</span>}
                </button>
              ))}
              <button
                type="button"
                onClick={() => {
                  setOther(true)
                  setPicked(null)
                }}
                className={cx('min-h-10 cursor-pointer rounded-full border px-3.5 text-[13px] font-semibold transition', other ? 'border-violet text-violet' : 'border-line bg-surface text-muted hover:border-line-strong')}
              >
                Other…
              </button>
            </div>
            {other && <input className={cx(inputCls, 'h-10')} placeholder="Your answer" value={value} onChange={(e) => setValue(e.target.value)} autoFocus />}
            {(picked || (other && value.trim())) && (
              <Button variant="primary" icon="check" loading={answer.isPending} onClick={() => send(picked ?? value)}>
                Send
              </Button>
            )}
          </div>
        ) : kind === 'number' ? (
          <form
            className="flex flex-wrap items-center gap-2"
            onSubmit={(e) => {
              e.preventDefault()
              send(numberAnswer())
            }}
          >
            <span className="flex h-10 min-w-0 flex-1 basis-[140px] items-center rounded-lg border border-line bg-surface focus-within:border-violet focus-within:ring-3 focus-within:ring-violet/15">
              <input inputMode="decimal" className="h-full min-w-0 flex-1 bg-transparent px-3 text-[14px] font-semibold outline-none" value={value} onChange={(e) => setValue(e.target.value)} aria-label={q.text} />
              {q.unit && <span className="pr-3 text-[12.5px] text-muted">{q.unit}</span>}
            </span>
            <Button type="submit" variant={q.suggestion && value === q.suggestion ? 'teal' : 'primary'} icon="check" className="h-10" loading={answer.isPending} disabled={!value.trim()}>
              {q.suggestion && value === q.suggestion ? 'Confirm' : 'Answer'}
            </Button>
          </form>
        ) : kind === 'upload' ? (
          <FileDrop
            compact
            busy={answer.isPending}
            label="Drop the file — AI pulls the figures out"
            hint="Goes to the section materials"
            onFiles={(files) => answer.mutate({ text: `uploaded: ${files[0]!.name}`, file: files[0]! })}
          />
        ) : (
          <form
            className="flex items-end gap-2"
            onSubmit={(e) => {
              e.preventDefault()
              send(value)
            }}
          >
            <textarea
              rows={value.length > 60 ? 3 : 1}
              className={cx(inputCls, 'min-h-10 resize-y py-2')}
              placeholder={`Answer as ${persona.name}…`}
              value={value}
              onChange={(e) => setValue(e.target.value)}
              onKeyDown={(e) => {
                if (e.key === 'Enter' && (e.ctrlKey || e.metaKey)) send(value)
              }}
            />
            <Button type="submit" variant="primary" className="h-10" loading={answer.isPending} disabled={!value.trim()}>
              Answer
            </Button>
          </form>
        )}
        {q.suggestion && kind !== 'text' && kind !== 'upload' && (
          <div className="mt-1.5 min-w-0 text-[12px] text-violet">
            <span className="inline-flex items-center gap-1">
              <Icon name="sparkle" className="size-3 shrink-0" />
              AI suggestion{src_ ? ` from ${src_}` : ''}
            </span>
            {q.suggestionSource?.quote && (
              <span className="block truncate text-muted" title={q.suggestionSource.quote}>
                “{q.suggestionSource.quote}”
              </span>
            )}
          </div>
        )}
        <ErrorBox error={answer.error} className="mt-2" />
      </div>
    </div>
  )
}
