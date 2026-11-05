import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useMemo, useState } from 'react'
import { Link } from 'react-router-dom'
import { api } from '../api/client'
import type { TaskView } from '../api/types'
import { Avatar, Button, Card, Chip, Empty, ErrorBox, Icon, Mono, Skeleton } from '../components/ui'
import { cx, daysLeft, formatDate } from '../lib'
import { usePersona } from '../persona'

export default function Tasks() {
  const { persona } = usePersona()
  const qc = useQueryClient()
  const [showDone, setShowDone] = useState(false)
  const q = useQuery({ queryKey: ['tasks', persona.expertId], queryFn: () => api.tasks(persona.expertId), refetchInterval: 10_000 })
  const done = useMutation({ mutationFn: (id: number) => api.taskDone(id), onSuccess: () => qc.invalidateQueries({ queryKey: ['tasks'] }) })

  const all = q.data ?? []
  const visible = showDone ? all : all.filter((t) => t.task.status !== 'done')
  const groups = useMemo(() => {
    const m = new Map<string, { projectId: number; name: string; tasks: TaskView[] }>()
    for (const t of visible) {
      const k = String(t.task.projectId)
      if (!m.has(k)) m.set(k, { projectId: t.task.projectId, name: t.projectName, tasks: [] })
      m.get(k)!.tasks.push(t)
    }
    return [...m.values()]
  }, [visible])
  const openCount = all.filter((t) => t.task.status !== 'done').length

  return (
    <div className="mx-auto max-w-[980px]">
      <div className="mb-5 flex flex-wrap items-end justify-between gap-4">
        <div>
          <h1 className="text-[26px] font-semibold tracking-[-0.02em]">My tasks</h1>
          <p className="text-muted">
            {persona.expertId ? (
              <>
                Sections waiting for <span className="font-medium text-fg">{persona.name}</span>.
              </>
            ) : (
              <>All expert tasks across projects (you act as the bid owner). Switch persona in the header to see one expert’s queue.</>
            )}
          </p>
        </div>
        <div className="flex items-center gap-3">
          {q.data && <Mono className="text-sm text-faint">{openCount} open</Mono>}
          <label className="flex cursor-pointer items-center gap-2 text-[13px] text-muted">
            <input type="checkbox" checked={showDone} onChange={(e) => setShowDone(e.target.checked)} className="accent-[var(--violet)]" />
            Show done
          </label>
        </div>
      </div>

      <ErrorBox error={q.error || done.error} className="mb-4" />

      {q.isLoading ? (
        <div className="space-y-3">
          <Skeleton className="h-24" />
          <Skeleton className="h-24" />
        </div>
      ) : groups.length === 0 ? (
        <Card>
          <Empty icon="check" title="Nothing waiting for you">
            When the agent finishes a project analysis it creates one task per section that still needs its expert.
          </Empty>
        </Card>
      ) : (
        <div className="space-y-5">
          {groups.map((g) => (
            <Card key={g.projectId} className="overflow-hidden">
              <div className="flex items-center gap-2 border-b border-line bg-sunken/50 px-4 py-2.5">
                <Link to={`/projects/${g.projectId}`} className="font-semibold hover:text-violet">
                  {g.name}
                </Link>
                <Mono className="text-xs text-faint">{g.tasks.length}</Mono>
                <Link to={`/projects/${g.projectId}`} className="ml-auto inline-flex items-center gap-1 text-xs text-muted hover:text-fg">
                  Board <Icon name="arrow" className="size-3.5" />
                </Link>
              </div>
              <ul className="divide-y divide-line">
                {g.tasks.map((t) => {
                  const dl = daysLeft(t.task.dueDate)
                  const isDone = t.task.status === 'done'
                  return (
                    <li key={t.task.id} className={cx('fade-in flex items-start gap-3 px-4 py-3', isDone && 'opacity-60')}>
                      <div className={cx('mt-0.5 grid size-7 shrink-0 place-items-center rounded-full', isDone ? 'bg-teal-soft text-teal' : 'bg-amber-soft text-amber')}>
                        <Icon name={isDone ? 'check' : 'question'} className="size-3.5" />
                      </div>
                      <div className="min-w-0 flex-1">
                        <Link to={`/sections/${t.task.sectionId}`} className="text-[14px] font-medium hover:text-violet">
                          {t.task.title || t.sectionTitle}
                        </Link>
                        <div className="mt-0.5 flex flex-wrap items-center gap-x-2 text-[12.5px] text-muted">
                          <span>{t.sectionTitle}</span>
                          {!persona.expertId && (
                            <span className="inline-flex items-center gap-1">
                              · <Avatar name={t.expertName} className="size-4 text-[8px]" /> {t.expertName}
                            </span>
                          )}
                        </div>
                        {t.task.description && <p className="mt-1 line-clamp-2 text-[13px] text-fg/80">{t.task.description}</p>}
                      </div>
                      <div className="flex shrink-0 flex-col items-end gap-1.5">
                        {t.task.dueDate && (
                          <Chip tone={dl !== null && dl < 0 ? 'red' : dl !== null && dl <= 3 ? 'amber' : 'neutral'}>
                            <Icon name="calendar" className="size-3" />
                            {formatDate(t.task.dueDate)}
                          </Chip>
                        )}
                        <div className="flex gap-1.5">
                          {!isDone && (
                            <Button size="sm" variant="ghost" icon="check" loading={done.isPending && done.variables === t.task.id} onClick={() => done.mutate(t.task.id)}>
                              Done
                            </Button>
                          )}
                          <Link to={`/sections/${t.task.sectionId}`} className="inline-flex h-7 items-center gap-1 rounded-lg bg-ink px-2.5 text-[12.5px] font-medium text-ink-fg hover:opacity-90">
                            Open <Icon name="arrow" className="size-3.5" />
                          </Link>
                        </div>
                      </div>
                    </li>
                  )
                })}
              </ul>
            </Card>
          ))}
        </div>
      )}
    </div>
  )
}
