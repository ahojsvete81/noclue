import { Link } from 'react-router-dom'
import type { ChangesView } from '../../api/workspace'
import { cx, relTime } from '../../lib'
import { Card, Icon } from '../ui'
import { trendBase } from './common'

/** One glance: who changed what since my last visit, score trend, link to the changes view. */
export function SinceStrip({ changes, firstVisit, changesHref }: { changes: ChangesView; firstVisit: boolean; changesHref: string }) {
  const ai = changes.ai
  const people = changes.people
  const trend = changes.scoreTrend.slice(-6)
  const quiet = ai.changes === 0 && people.changes === 0
  return (
    <Card className="flex flex-wrap items-center gap-x-4 gap-y-2.5 border-violet/25 bg-violet-soft/20 px-5 py-3">
      <span className="font-semibold">
        {firstVisit ? 'Your first visit' : 'Since your last visit'}
        {!firstVisit && changes.since && <span className="font-normal text-muted"> ({relTime(changes.since)})</span>}
      </span>
      {quiet ? (
        <span className="inline-flex items-center gap-1.5 text-[13px] text-muted">
          <Icon name="check" className="size-3.5 text-teal" />
          Nothing changed
        </span>
      ) : (
        <>
          {ai.changes > 0 && (
            <span className="inline-flex items-center gap-1.5 rounded-full bg-violet-soft px-2.5 py-1 text-[12.5px] font-semibold text-violet" title={ai.summary.join(' · ')}>
              <Icon name="sparkle" className="size-3.5" />
              AI · {ai.changes} change{ai.changes > 1 ? 's' : ''}
            </span>
          )}
          {people.changes > 0 && (
            <span className="inline-flex max-w-full items-center gap-1.5 rounded-full bg-teal-soft px-2.5 py-1 text-[12.5px] font-semibold text-teal-strong" title={people.summary.join(' · ')}>
              <Icon name="user" className="size-3.5" />
              <span className="truncate">{people.summary[0] ?? `${people.changes} change${people.changes > 1 ? 's' : ''}`}</span>
              {people.summary.length > 1 && <span className="font-mono text-[11px] opacity-75">+{people.summary.length - 1}</span>}
            </span>
          )}
        </>
      )}
      {trend.length > 1 && (
        <span className="inline-flex items-center gap-2">
          <TrendBars values={trend.map((t) => t.score)} />
          <span className="text-[13px] text-muted">
            score {Math.round(trendBase(changes) ?? trend[0]!.score)} → <span className="font-semibold text-violet">{Math.round(trend[trend.length - 1]!.score)}</span>
          </span>
        </span>
      )}
      <Link to={changesHref} className="ml-auto inline-flex items-center gap-1 text-[13.5px] font-semibold text-violet hover:underline">
        See what changed <Icon name="arrow" className="size-3.5" />
      </Link>
    </Card>
  )
}

export function TrendBars({ values, height = 28, width = 10 }: { values: number[]; height?: number; width?: number }) {
  const max = Math.max(...values, 1)
  const min = Math.min(...values, 0)
  return (
    <span className="inline-flex items-end gap-1" style={{ height }} role="img" aria-label={`Score trend ${values.map((v) => Math.round(v)).join(', ')}`}>
      {values.map((v, i) => (
        <span
          key={i}
          className={cx('rounded-[2px] bg-violet', i === values.length - 1 ? 'opacity-100' : '')}
          style={{ width, height: Math.max(4, ((v - min * 0.6) / (max - min * 0.6)) * height), opacity: i === values.length - 1 ? 1 : 0.3 + (0.5 * i) / values.length }}
        />
      ))}
    </span>
  )
}
