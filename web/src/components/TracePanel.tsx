import { useCallback, useEffect, useLayoutEffect, useRef, useState } from 'react'
import { api } from '../api/client'
import type { AgentEvent, Section } from '../api/types'
import { cx, formatTime } from '../lib'
import { Icon } from './ui'

/** Polls /events?after= — 1.5 s while live, 5 s otherwise. Appends new events. */
export function useAgentEvents(projectId: number, live: boolean) {
  const [events, setEvents] = useState<AgentEvent[]>([])
  const [fresh, setFresh] = useState<Set<number>>(new Set())
  const [error, setError] = useState(false)
  const lastId = useRef(0)
  const liveRef = useRef(live)
  const loadedOnce = useRef(false)
  const poke = useRef<() => void>(() => {})

  useEffect(() => {
    liveRef.current = live
    if (live) poke.current()
  }, [live])

  useEffect(() => {
    let cancelled = false
    let timer: ReturnType<typeof setTimeout> | undefined
    lastId.current = 0
    loadedOnce.current = false
    setEvents([])
    setFresh(new Set())

    const tick = async () => {
      clearTimeout(timer)
      let again = false
      try {
        const batch = await api.events(projectId, lastId.current)
        if (cancelled) return
        setError(false)
        if (batch.length) {
          lastId.current = batch[batch.length - 1]!.id
          setEvents((prev) => [...prev, ...batch].slice(-1500))
          if (loadedOnce.current) setFresh(new Set(batch.map((e) => e.id)))
          again = batch.length >= 200
        }
        loadedOnce.current = true
      } catch {
        if (!cancelled) setError(true)
      }
      if (!cancelled) timer = setTimeout(tick, again ? 50 : liveRef.current ? 1500 : 5000)
    }
    poke.current = () => void tick()
    tick()
    return () => {
      cancelled = true
      clearTimeout(timer)
    }
  }, [projectId])

  const refresh = useCallback(() => poke.current(), [])
  return { events, fresh, error, refresh }
}

const kindStyle: Record<string, { icon: string; cls: string; label: string }> = {
  info: { icon: 'info', cls: 'text-muted', label: 'info' },
  tool: { icon: 'tool', cls: 'text-violet', label: 'tool' },
  result: { icon: 'result', cls: 'text-teal', label: 'result' },
  error: { icon: 'error', cls: 'text-red', label: 'error' },
}

export function TracePanel({
  events,
  fresh,
  live,
  error,
  sections,
  className,
}: {
  events: AgentEvent[]
  fresh: Set<number>
  live: boolean
  error?: boolean
  sections: Section[]
  className?: string
}) {
  const box = useRef<HTMLDivElement>(null)
  const stick = useRef(true)
  const [filter, setFilter] = useState<'all' | 'tool' | 'result' | 'error'>('all')

  useLayoutEffect(() => {
    const el = box.current
    if (el && stick.current) el.scrollTop = el.scrollHeight
  }, [events.length, filter])

  const secById = new Map(sections.map((s) => [s.id, s]))
  const shown = filter === 'all' ? events : events.filter((e) => e.kind === filter)
  const counts = { tool: 0, result: 0, error: 0 } as Record<string, number>
  for (const e of events) counts[e.kind] = (counts[e.kind] ?? 0) + 1

  return (
    <div className={cx('flex flex-col overflow-hidden rounded-xl border bg-surface shadow-card transition-colors', live ? 'border-violet/40' : 'border-line', className)}>
      <div className="flex items-center gap-3 border-b border-line px-4 py-3">
        <Icon name="terminal" className={cx('size-4', live ? 'text-violet' : 'text-muted')} />
        <div className="flex-1">
          <div className="flex items-center gap-2 text-[13.5px] font-semibold">
            Agent trace
            {live ? (
              <span className="inline-flex items-center gap-1.5 rounded-full bg-violet-soft px-2 py-0.5 text-[11px] font-medium text-violet">
                <span className="live-dot size-1.5 rounded-full bg-violet" />
                Live
              </span>
            ) : (
              <span className="text-[11.5px] font-normal text-faint">idle · refresh every 5 s</span>
            )}
          </div>
        </div>
        <div className="flex items-center gap-0.5 rounded-lg bg-sunken p-0.5 text-[11.5px]">
          {(['all', 'tool', 'result', 'error'] as const).map((f) => (
            <button
              key={f}
              onClick={() => setFilter(f)}
              className={cx(
                'cursor-pointer rounded-md px-2 py-0.5 font-medium capitalize transition',
                filter === f ? 'bg-surface text-fg shadow-card' : 'text-muted hover:text-fg',
              )}
            >
              {f}
              {f !== 'all' && counts[f] ? <span className="ml-1 font-mono text-faint">{counts[f]}</span> : null}
            </button>
          ))}
        </div>
      </div>

      <div
        ref={box}
        onScroll={(e) => {
          const el = e.currentTarget
          stick.current = el.scrollHeight - el.scrollTop - el.clientHeight < 40
        }}
        className="scroll-thin relative min-h-0 flex-1 overflow-y-auto bg-sunken/50 py-2 font-mono text-[12px] leading-[1.55]"
      >
        {shown.length === 0 ? (
          <div className="flex h-full min-h-[200px] flex-col items-center justify-center gap-2 px-6 text-center font-sans text-[13px] text-muted">
            <Icon name="terminal" className="size-6 text-faint" />
            {error ? 'Cannot load the trace — retrying…' : live ? 'Waiting for the first agent events…' : 'No agent activity yet. Upload the RFP and press Analyze to watch the agent work.'}
          </div>
        ) : (
          shown.map((e) => {
            const k = kindStyle[e.kind] ?? kindStyle.info!
            const sec = e.sectionId ? secById.get(e.sectionId) : undefined
            return (
              <div
                key={e.id}
                className={cx(
                  'grid grid-cols-[64px_16px_1fr] items-start gap-2 px-4 py-[3px] hover:bg-surface/70',
                  fresh.has(e.id) && 'trace-in',
                  e.kind === 'error' && 'bg-red-soft/50',
                )}
              >
                <span className="text-faint tabular-nums">{formatTime(e.createdAt)}</span>
                <Icon name={k.icon} className={cx('mt-[2px] size-3.5', k.cls)} />
                <span className={cx('min-w-0 break-words', e.kind === 'info' ? 'text-fg/80' : k.cls === 'text-muted' ? '' : k.cls)}>
                  {sec && (
                    <span className="mr-1.5 inline-block rounded bg-surface px-1 py-px text-[10.5px] text-muted ring-1 ring-line" title={sec.title}>
                      §{sec.number === '–' ? '0' : sec.number}
                    </span>
                  )}
                  <span className={e.kind === 'info' ? 'text-fg' : ''}>{e.message}</span>
                </span>
              </div>
            )
          })
        )}
        {live && shown.length > 0 && (
          <div className="grid grid-cols-[64px_16px_1fr] gap-2 px-4 py-1 text-violet">
            <span />
            <span className="mt-[7px] block h-[3px] w-[10px] animate-pulse rounded bg-violet" />
            <span className="flex gap-1">
              <span className="thinking-dot">•</span>
              <span className="thinking-dot">•</span>
              <span className="thinking-dot">•</span>
            </span>
          </div>
        )}
      </div>
    </div>
  )
}
