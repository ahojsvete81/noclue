import { useState } from 'react'
import type { JudgeFinding } from '../../api/score'
import type { CriterionView } from '../../api/workspace'
import { cx, errorText } from '../../lib'
import { Card, Icon, Spinner } from '../ui'

/** Score by criterion: AI marker per row, the expert clicks 1–5 (their score is the verdict, AI's is advice). */
export function CriteriaScore({
  criteria,
  scores,
  onScore,
  busy,
  error,
  editable,
  findings = [],
  anchored = new Set<number>(),
}: {
  criteria: CriterionView[]
  scores: Record<string, number>
  onScore: (criterionId: string, score: number) => void
  busy: string | null
  error: unknown
  editable: boolean
  /** the AI judge's findings (W5); those not anchored in the text are listed here */
  findings?: JudgeFinding[]
  anchored?: Set<number>
}) {
  const [open, setOpen] = useState<string | null>(null)
  const loose = findings.filter((_, i) => !anchored.has(i))
  if (criteria.length === 0) return null
  return (
    <Card className="px-4 py-3.5">
      <div className="flex flex-wrap items-baseline justify-between gap-x-3 gap-y-1">
        <span className="text-[16px] font-semibold tracking-[-0.01em]">Score by criterion</span>
        <span className="text-[12px] text-muted">
          {criteria.some((c) => c.aiScore != null) ? (
            <>
              <span className="text-violet">●</span> AI{' '}
            </>
          ) : (
            <span className="text-faint">AI not scored yet · </span>
          )}
          <span className="ml-1.5 text-teal">◆</span> you{editable ? ' — click to score, again to clear' : ''}
        </span>
      </div>
      <div className="mt-3 space-y-3">
        {criteria.map((c) => {
          const mine = scores[c.id]
          const ai = c.aiScore == null ? null : Math.min(5, Math.max(1, Math.round(c.aiScore)))
          const gap = mine != null && c.aiScore != null && Math.abs(mine - c.aiScore) >= 1
          const hasWhy = !!c.aiRationale || c.aiLosingPoints.length > 0
          return (
            <div key={c.id} className="space-y-1.5">
              <div className="flex items-center justify-between gap-2 text-[13px]">
                <button
                  type="button"
                  disabled={!hasWhy}
                  onClick={() => setOpen((x) => (x === c.id ? null : c.id))}
                  className={cx('flex min-w-0 items-center gap-1 text-left font-semibold', hasWhy && 'cursor-pointer hover:text-violet')}
                  title={hasWhy ? 'Why the AI scores it so' : undefined}
                >
                  {hasWhy && <Icon name="chevron" className={cx('size-3 text-faint transition', open === c.id && 'rotate-90')} />}
                  <span className="truncate">{c.text}</span>
                  {c.weightPct != null && <span className="font-normal text-muted">{c.weightPct} %</span>}
                </button>
                {busy === c.id ? <Spinner className="size-3.5 text-teal" /> : gap && <span className="shrink-0 text-[12px] text-amber">AI and you disagree</span>}
              </div>
              <div className="grid grid-cols-5 gap-1" role="radiogroup" aria-label={`Your score for ${c.text}`}>
                {[1, 2, 3, 4, 5].map((n) => {
                  const isAi = n === ai
                  const isMe = n === mine
                  return (
                    <button
                      key={n}
                      type="button"
                      role="radio"
                      aria-checked={isMe}
                      aria-label={`Score ${n} for ${c.text}${isAi ? ' (AI)' : ''}`}
                      disabled={!editable || busy != null}
                      onClick={() => onScore(c.id, n)}
                      className={cx(
                        'h-8 rounded-md border font-mono text-[12.5px] font-semibold transition disabled:cursor-default',
                        editable && 'cursor-pointer',
                        isMe ? 'border-teal bg-teal text-white dark:text-[#06201c]' : isAi ? 'border-violet/40 bg-violet-soft text-violet' : 'border-line bg-sunken/70 text-muted hover:border-line-strong',
                      )}
                    >
                      {isAi && isMe ? '●◆' : isAi ? '●' : isMe ? '◆' : n}
                    </button>
                  )
                })}
              </div>
              {open === c.id && (
                <div className="fade-in rounded-lg bg-violet-soft/40 px-3 py-2 text-[12.5px]">
                  {c.aiRationale && <div className="text-fg/85">{c.aiRationale}</div>}
                  {c.aiLosingPoints.length > 0 && (
                    <ul className="mt-1 space-y-0.5 text-muted">
                      {c.aiLosingPoints.map((p, i) => (
                        <li key={i} className="flex gap-1.5">
                          <span className="text-red">−</span>
                          {p}
                        </li>
                      ))}
                    </ul>
                  )}
                </div>
              )}
            </div>
          )
        })}
      </div>
      {loose.length > 0 && (
        <div className="mt-3 border-t border-line pt-2.5">
          <div className="mb-1 text-[11px] font-semibold uppercase tracking-[0.05em] text-muted">Where we lose points · not tied to a passage</div>
          <ul className="space-y-1 text-[12.5px]">
            {loose.map((f, i) => (
              <li key={i} className="flex gap-1.5">
                <span className={f.kind === 'compliance' || f.kind === 'missing-fact' ? 'text-red' : 'text-amber'}>−</span>
                <span className="min-w-0 text-fg/85">{f.text}</span>
              </li>
            ))}
          </ul>
        </div>
      )}
      {!!error && <div className="mt-2 text-[12.5px] text-red">{errorText(error)}</div>}
    </Card>
  )
}
