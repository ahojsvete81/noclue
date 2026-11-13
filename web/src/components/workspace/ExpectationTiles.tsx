import type { Expectation } from '../../api/workspace'
import { cx } from '../../lib'
import { Card } from '../ui'

const stateStyle: Record<string, string> = {
  done: 'bg-teal text-white dark:text-[#06201c]',
  partial: 'bg-amber text-white dark:text-[#2a1d05]',
  missing: 'bg-red text-white dark:text-[#2b0d0d]',
  decision: 'border-2 border-dashed border-amber bg-amber-soft text-amber',
}
const stateLabel: Record<string, string> = { done: 'done', partial: 'partial', missing: 'missing', decision: 'decision' }
const actionLabel: Record<string, string> = { answer: 'answer a question', upload: 'upload a file', kb: 'add to the knowledge base', decide: 'decide', ai: 'let AI close it' }
const originLabel: Record<string, string> = { playbook: 'Playbook', client: 'Client', requirement: 'Requirement', criterion: 'Criterion', instruction: 'Bid manager' }

/** Size by points: big tiles are what the client cares about most. */
function span(points: number) {
  if (points >= 20) return 'col-span-3 row-span-2'
  if (points >= 12) return 'col-span-3'
  return 'col-span-2'
}

/** "What the client expects": tiles sized by points, coloured by state; click → paragraph or the next action. */
export function ExpectationTiles({ items, onOpen }: { items: Expectation[]; onOpen: (e: Expectation) => void }) {
  if (items.length === 0) return null
  const sorted = [...items].sort((a, b) => b.points - a.points)
  const done = items.filter((e) => e.state === 'done').reduce((a, e) => a + e.points, 0)
  const total = items.reduce((a, e) => a + e.points, 0) || 1
  return (
    <Card className="px-4 py-3.5">
      <div className="flex items-baseline justify-between gap-3">
        <span className="text-[16px] font-semibold tracking-[-0.01em]">What the client expects</span>
        <span className="text-[12.5px] text-muted">
          <span className="font-mono font-semibold text-teal-strong">{Math.round((done / total) * 100)}</span> of 100 points done · size = points
        </span>
      </div>
      <div className="mt-3 grid grid-flow-dense auto-rows-[52px] grid-cols-6 gap-1.5">
        {sorted.map((e) => {
          const clickable = e.paragraph != null || !!e.action
          const tip = [
            e.text,
            `${originLabel[e.origin] ?? e.origin}${e.ref ? ` ${e.ref}` : ''} · ${e.points} points · ${stateLabel[e.state] ?? e.state}`,
            e.paragraph != null ? 'Click: show the paragraph' : e.action ? `Click: ${actionLabel[e.action] ?? e.action}` : '',
            e.evidence.length ? `${e.evidence.length} source${e.evidence.length > 1 ? 's' : ''}` : '',
          ]
            .filter(Boolean)
            .join('\n')
          return (
            <button
              key={e.key}
              type="button"
              title={tip}
              disabled={!clickable}
              onClick={() => onOpen(e)}
              className={cx(
                'flex min-w-0 flex-col justify-between overflow-hidden rounded-lg px-2 py-1.5 text-left transition',
                span(e.points),
                stateStyle[e.state] ?? 'bg-sunken text-muted',
                clickable ? 'cursor-pointer hover:opacity-90 hover:ring-2 hover:ring-line-strong' : 'cursor-default',
              )}
            >
              <span className={cx('text-[12px] font-semibold leading-tight', e.points >= 20 ? 'line-clamp-3' : 'line-clamp-1')}>{e.text}</span>
              <span className="flex items-center justify-between gap-1 text-[10.5px] opacity-85">
                <span className="truncate">{stateLabel[e.state] ?? e.state}</span>
                <span className="font-mono">{e.points}</span>
              </span>
            </button>
          )
        })}
      </div>
      <div className="mt-2.5 flex flex-wrap gap-x-3.5 gap-y-1 text-[12px] text-muted">
        <Legend cls="bg-teal" label="done" />
        <Legend cls="bg-amber" label="partial" />
        <Legend cls="bg-red" label="missing" />
        <Legend cls="border border-dashed border-amber bg-amber-soft" label="decision" />
      </div>
    </Card>
  )
}

function Legend({ cls, label }: { cls: string; label: string }) {
  return (
    <span className="inline-flex items-center gap-1.5">
      <span className={cx('size-2.5 rounded-[3px]', cls)} />
      {label}
    </span>
  )
}
