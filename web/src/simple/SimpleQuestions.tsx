import { useMutation } from '@tanstack/react-query'
import { useEffect, useRef, useState } from 'react'
import { api } from '../api/client'
import type { FileSummary, Section, SectionQuestion } from '../api/types'
import { Button, ErrorBox, Icon, inputCls } from '../components/ui'
import { cx } from '../lib'

const verdictLabel: Record<string, { text: string; cls: string }> = {
  pending: { text: 'AI reviewing…', cls: 'bg-violet-soft text-violet' },
  used: { text: 'Applied', cls: 'bg-teal-soft text-teal-strong' },
  insufficient: { text: 'Incomplete answer', cls: 'bg-amber-soft text-amber' },
  conflict: { text: 'Conflicts with sources', cls: 'bg-red-soft text-red' },
}

export function SimpleQuestions({
  section,
  materials,
  author,
  activeExpertId,
  canEditSection,
  ownerName,
  expertNameById,
  focusedQuestionId,
  onChanged,
}: {
  section: Section
  materials: FileSummary[]
  author: string
  activeExpertId: number | null
  canEditSection: boolean
  ownerName: string | null
  expertNameById: (id: number | null | undefined) => string | null
  focusedQuestionId: string | null
  onChanged: () => Promise<void>
}) {
  const [showAnswered, setShowAnswered] = useState(false)
  const fileInputRef = useRef<HTMLInputElement>(null)

  const openQuestions = [...section.questions]
    .filter((q) => q.status === 'open')
    .sort((a, b) => (b.points ?? 0) - (a.points ?? 0))
  const answeredQuestions = section.questions.filter((q) => q.status === 'answered')
  const pendingCount = answeredQuestions.filter((q) => q.agentVerdict === 'pending').length

  const reviewNow = useMutation({
    mutationFn: () => api.reviewAnswers(section.id),
    onSuccess: () => void onChanged(),
  })

  const uploadMat = useMutation({
    mutationFn: (file: File) => api.uploadMaterial(section.id, file, author),
    onSuccess: () => void onChanged(),
  })

  useEffect(() => {
    if (!focusedQuestionId) return
    const el = document.getElementById(`simple-q-${focusedQuestionId}`)
    if (el) {
      el.scrollIntoView({ behavior: 'smooth', block: 'center' })
    }
  }, [focusedQuestionId])

  return (
    <div className="flex h-full flex-col gap-4">
      <div className="flex items-center justify-between gap-2">
        <div>
          <h3 className="text-[14px] font-semibold">Section questions</h3>
          <p className="text-[12px] text-muted">
            {openQuestions.length === 0
              ? 'No open questions'
              : `${openQuestions.length} open question${openQuestions.length === 1 ? '' : 's'}`}
          </p>
        </div>
        {canEditSection && (pendingCount > 0 || section.agentState === 'queued') && (
          <Button size="sm" variant="ghost" loading={reviewNow.isPending} onClick={() => reviewNow.mutate()}>
            Review now
          </Button>
        )}
      </div>

      {(section.agentState === 'working' || section.agentState === 'queued') && (
        <div className="flex items-center gap-2 rounded-lg border border-violet/30 bg-violet-soft/60 px-3 py-2 text-[12px] text-violet">
          <span className="size-2 shrink-0 animate-pulse rounded-full bg-violet" />
          <span>{section.agentNote || 'AI is reviewing answers…'}</span>
        </div>
      )}

      <ErrorBox error={reviewNow.error || uploadMat.error} />

      {openQuestions.length > 0 ? (
        <div className="space-y-3">
          {openQuestions.map((q) => {
            const targetId = q.assigneeExpertId ?? section.ownerExpertId
            const canAnswer = targetId != null && activeExpertId === targetId
            const assigneeName = expertNameById(targetId) ?? ownerName
            return (
              <QuestionCard
                key={q.id}
                sectionId={section.id}
                question={q}
                author={author}
                canAnswer={canAnswer}
                assigneeName={assigneeName}
                highlighted={focusedQuestionId === q.id}
                onAnswered={onChanged}
              />
            )
          })}
        </div>
      ) : (
        <div className="rounded-xl border border-dashed border-line bg-sunken/40 px-4 py-5 text-center text-[12.5px] text-muted">
          AI has no open questions for this section.
        </div>
      )}

      {answeredQuestions.length > 0 && (
        <div className="border-t border-line pt-3">
          <button
            type="button"
            onClick={() => setShowAnswered((v) => !v)}
            className="flex w-full cursor-pointer items-center justify-between text-left text-[12.5px] font-medium text-muted hover:text-fg"
          >
            <span>Answered ({answeredQuestions.length})</span>
            <Icon name="chevron" className={cx('size-3.5 transition-transform', showAnswered ? '-rotate-90' : 'rotate-90')} />
          </button>
          {showAnswered && (
            <div className="mt-2.5 space-y-2">
              {answeredQuestions.map((q) => {
                const v = q.agentVerdict ? verdictLabel[q.agentVerdict] : null
                return (
                  <div key={q.id} className="rounded-lg border border-line bg-sunken/40 p-2.5 text-[12px]">
                    <div className="font-medium text-fg">{q.text}</div>
                    <div className="mt-1 text-muted">→ {q.answer}</div>
                    <div className="mt-1.5 flex flex-wrap items-center gap-1.5">
                      {v && <span className={cx('rounded-full px-2 py-0.5 text-[10.5px] font-medium', v.cls)}>{v.text}</span>}
                      {q.answeredBy && <span className="text-[11px] text-faint">{q.answeredBy}</span>}
                    </div>
                    {q.agentNote && <div className="mt-1 text-[11.5px] text-muted">{q.agentNote}</div>}
                  </div>
                )
              })}
            </div>
          )}
        </div>
      )}

      <div className="mt-auto border-t border-line pt-3">
        <div className="mb-2 flex items-center justify-between">
          <span className="text-[12px] font-medium text-muted">Section materials ({materials.length})</span>
          {canEditSection && (
            <>
              <button
                type="button"
                onClick={() => fileInputRef.current?.click()}
                disabled={uploadMat.isPending}
                className="cursor-pointer text-[12px] font-medium text-teal-strong hover:underline disabled:opacity-50"
              >
                {uploadMat.isPending ? 'Uploading…' : '+ Attach file'}
              </button>
              <input
                ref={fileInputRef}
                type="file"
                className="hidden"
                accept=".pdf,.docx,.pptx,.xlsx,.xlsm,.csv,.txt,.md"
                onChange={(e) => {
                  const f = e.target.files?.[0]
                  if (f) uploadMat.mutate(f)
                  e.target.value = ''
                }}
              />
            </>
          )}
        </div>
        {materials.length > 0 && (
          <ul className="space-y-1 text-[12px] text-muted">
            {materials.map((m) => (
              <li key={m.id} className="flex items-center gap-1.5 truncate">
                <Icon name="file" className="size-3.5 shrink-0 opacity-60" />
                <span className="truncate" title={m.fileName}>
                  {m.fileName}
                </span>
              </li>
            ))}
          </ul>
        )}
      </div>
    </div>
  )
}

function QuestionCard({
  sectionId,
  question,
  author,
  canAnswer,
  assigneeName,
  highlighted,
  onAnswered,
}: {
  sectionId: number
  question: SectionQuestion
  author: string
  canAnswer: boolean
  assigneeName: string | null
  highlighted: boolean
  onAnswered: () => Promise<void>
}) {
  const [answer, setAnswer] = useState(question.kind === 'number' && question.suggestion ? question.suggestion : '')
  const uploadRef = useRef<HTMLInputElement>(null)

  const submit = useMutation({
    mutationFn: (value: string) => api.answerQuestion(sectionId, question.id, value, author),
    onSuccess: async () => {
      setAnswer('')
      await onAnswered()
    },
  })

  const uploadAndAnswer = useMutation({
    mutationFn: async (file: File) => {
      await api.uploadMaterial(sectionId, file, author)
      await api.answerQuestion(sectionId, question.id, `uploaded: ${file.name}`, author)
    },
    onSuccess: () => void onAnswered(),
  })

  const busy = submit.isPending || uploadAndAnswer.isPending
  const kind = question.kind ?? 'text'

  return (
    <div
      id={`simple-q-${question.id}`}
      className={cx(
        'rounded-xl border bg-surface p-3 shadow-card transition',
        highlighted ? 'border-yellow-500 ring-2 ring-yellow-400/60' : 'border-line',
      )}
    >
      <div className="flex items-start justify-between gap-2">
        <p className="text-[13px] font-medium leading-snug text-fg">{question.text}</p>
        {(question.points ?? 0) > 0 && (
          <span className="shrink-0 rounded-full bg-yellow-100 px-1.5 py-0.5 font-mono text-[10.5px] font-semibold text-yellow-900 dark:bg-yellow-500/20 dark:text-yellow-200">
            +{question.points}
          </span>
        )}
      </div>

      {!canAnswer ? (
        <div className="mt-2 text-[11.5px] text-faint">
          {assigneeName ? `Only ${assigneeName} can answer this question.` : 'Assign an expert to answer.'}
        </div>
      ) : (
        <>
          {kind === 'confirm' && question.suggestion && (
            <div className="mt-2.5 space-y-2">
              <div className="rounded-lg bg-sunken px-2.5 py-1.5 text-[12px] text-muted">
                AI suggestion: <strong className="text-fg">{question.suggestion}</strong>
              </div>
              <Button size="sm" variant="teal" loading={busy} onClick={() => submit.mutate(question.suggestion!)}>
                Confirm suggestion
              </Button>
            </div>
          )}

          {kind === 'choice' && question.options && question.options.length > 0 && (
            <div className="mt-2.5 flex flex-wrap gap-1.5">
              {question.options.map((opt) => (
                <button
                  key={opt}
                  type="button"
                  disabled={busy}
                  onClick={() => submit.mutate(opt)}
                  className="cursor-pointer rounded-lg border border-line bg-sunken/60 px-2.5 py-1 text-left text-[12px] font-medium text-fg transition hover:border-teal hover:bg-teal-soft/50 disabled:opacity-50"
                >
                  {opt}
                </button>
              ))}
            </div>
          )}

          {kind === 'upload' && (
            <div className="mt-2.5">
              <Button size="sm" variant="secondary" icon="upload" loading={busy} onClick={() => uploadRef.current?.click()}>
                Upload document
              </Button>
              <input
                ref={uploadRef}
                type="file"
                className="hidden"
                accept=".pdf,.docx,.pptx,.xlsx,.xlsm,.csv,.txt,.md"
                onChange={(e) => {
                  const f = e.target.files?.[0]
                  if (f) uploadAndAnswer.mutate(f)
                  e.target.value = ''
                }}
              />
            </div>
          )}

          <form
            className="mt-2.5 flex gap-1.5"
            onSubmit={(e) => {
              e.preventDefault()
              const trimmed = answer.trim()
              if (!trimmed) return
              const finalVal = kind === 'number' && question.unit && !trimmed.includes(question.unit) ? `${trimmed} ${question.unit}` : trimmed
              submit.mutate(finalVal)
            }}
          >
            <input
              type="text"
              value={answer}
              onChange={(e) => setAnswer(e.target.value)}
              placeholder={
                kind === 'number'
                  ? `Value${question.unit ? ` (${question.unit})` : ''}…`
                  : kind === 'confirm' || kind === 'choice'
                    ? 'Or type a custom answer…'
                    : 'Type your answer…'
              }
              className={cx(inputCls, 'h-8 flex-1 py-1 text-[12.5px]')}
              disabled={busy}
            />
            <Button type="submit" size="sm" variant="primary" disabled={busy || !answer.trim()} loading={submit.isPending}>
              Send
            </Button>
          </form>
        </>
      )}

      <ErrorBox error={submit.error || uploadAndAnswer.error} className="mt-2" />
    </div>
  )
}
