import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useEffect, useMemo, useRef, useState } from 'react'
import { outlineApi, type OutlineEditRow, type OutlineSection, type OutlineView } from '../api/outline'
import { cx } from '../lib'
import { Button, Card, CardHeader, Chip, ErrorBox, Icon, inputCls, Mono, Skeleton } from './ui'

type Row = OutlineEditRow & { key: string; typeTitle: string; origin: string; reason: string | null; rfpRef: string | null; hasContent: boolean }

const statusChip: Record<string, { tone: 'neutral' | 'violet' | 'amber' | 'teal'; label: string }> = {
  none: { tone: 'neutral', label: 'Default outline' },
  planning: { tone: 'violet', label: 'Proposing…' },
  proposed: { tone: 'amber', label: 'Proposed – confirm' },
  confirmed: { tone: 'teal', label: 'Confirmed' },
}

const originLabel: Record<string, string> = { rfp: 'from RFP', user: 'edited', default: 'default' }

function toRows(v: OutlineView): Row[] {
  return v.sections.map((s: OutlineSection) => ({
    key: `s${s.id}`,
    id: s.id,
    configKey: s.configKey,
    title: s.title,
    included: s.included,
    instructions: s.instructions,
    typeTitle: s.typeTitle,
    origin: s.origin,
    reason: s.outlineReason,
    rfpRef: s.rfpRef,
    hasContent: s.hasContent,
    checklist: (s.extraChecklist ?? []).map((i) => (i.weight > 1 ? `!${i.text}` : i.text)),
  }))
}

/**
 * Outline step of a project: NoClue proposes the parts of this proposal from the RFP; the bid manager ticks, reorders,
 * renames, adds custom parts or gives instructions, then confirms. Only included parts are drafted.
 */
export function OutlinePanel({
  projectId,
  hasRfp,
  analyzed,
  author,
  onChanged,
}: {
  projectId: number
  hasRfp: boolean
  analyzed: boolean
  author: string
  onChanged: () => void
}) {
  const qc = useQueryClient()
  const q = useQuery({
    queryKey: ['outline', projectId],
    queryFn: () => outlineApi.get(projectId),
    refetchInterval: (query) => ((query.state.data as OutlineView | undefined)?.running || (query.state.data as OutlineView | undefined)?.status === 'planning' ? 2000 : false),
  })
  const v = q.data
  const [rows, setRows] = useState<Row[]>([])
  const [dirty, setDirty] = useState(false)
  const [instructions, setInstructions] = useState('')
  const [open, setOpen] = useState<boolean | null>(null)
  const [addType, setAddType] = useState('custom')
  const [expanded, setExpanded] = useState<string | null>(null)
  const wasRunning = useRef(false)

  // Server state → local rows, unless the user is editing.
  useEffect(() => {
    if (!v) return
    if (!dirty) setRows(toRows(v))
    if (!dirty && instructions === '' && v.instructions) setInstructions(v.instructions)
    if (wasRunning.current && !v.running && v.status !== 'planning') onChanged()
    wasRunning.current = v.running || v.status === 'planning'
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [v])

  const running = !!v && (v.running || v.status === 'planning')
  const propose = useMutation({
    mutationFn: () => outlineApi.propose(projectId, instructions.trim() || null, author),
    onSuccess: () => {
      setDirty(false)
      qc.invalidateQueries({ queryKey: ['outline', projectId] })
      onChanged()
    },
  })

  // First visit with an RFP and nothing decided yet: propose automatically.
  const autoProposed = useRef(false)
  useEffect(() => {
    if (!v || autoProposed.current) return
    if (v.status === 'none' && hasRfp && !analyzed && !v.running) {
      autoProposed.current = true
      propose.mutate()
    }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [v, hasRfp, analyzed])

  const save = useMutation({
    mutationFn: (confirm: boolean) =>
      outlineApi.save(
        projectId,
        rows.map(({ id, configKey, title, included, instructions, checklist }) => ({ id, configKey, title, included, instructions: instructions?.trim() || null, checklist })),
        confirm,
        instructions.trim() || null,
        author,
      ),
    onSuccess: (view, confirm) => {
      setDirty(false)
      setRows(toRows(view))
      qc.setQueryData(['outline', projectId], view)
      onChanged()
      if (confirm) setOpen(false)
    },
  })

  const included = useMemo(() => rows.filter((r) => r.included), [rows])
  const excluded = useMemo(() => rows.filter((r) => !r.included), [rows])
  const sectionTitle = (id: number | null) => (id == null ? null : rows.find((r) => r.id === id)?.title ?? null)

  if (q.isLoading) return <Skeleton className="h-[220px]" />
  if (q.error || !v) return <ErrorBox error={q.error ?? 'Could not load the outline'} />

  const isOpen = open ?? v.status !== 'confirmed'
  const chip = statusChip[running ? 'planning' : v.status] ?? statusChip.none!

  const update = (key: string, patch: Partial<Row>) => {
    setRows((rs) => rs.map((r) => (r.key === key ? { ...r, ...patch } : r)))
    setDirty(true)
  }
  const move = (key: string, dir: -1 | 1) => {
    setRows((rs) => {
      const inc = rs.filter((r) => r.included)
      const i = inc.findIndex((r) => r.key === key)
      const j = i + dir
      if (i < 0 || j < 0 || j >= inc.length) return rs
      ;[inc[i], inc[j]] = [inc[j]!, inc[i]!]
      return [...inc, ...rs.filter((r) => !r.included)]
    })
    setDirty(true)
  }
  const toggle = (key: string, on: boolean) => {
    setRows((rs) => {
      const r = rs.find((x) => x.key === key)
      if (!r) return rs
      const rest = rs.filter((x) => x.key !== key)
      const moved = { ...r, included: on }
      return on ? [...rest.filter((x) => x.included), moved, ...rest.filter((x) => !x.included)] : [...rest.filter((x) => x.included), moved, ...rest.filter((x) => !x.included)]
    })
    setDirty(true)
  }
  const removeCustom = (key: string) => {
    setRows((rs) => rs.filter((r) => r.key !== key))
    setDirty(true)
  }
  const add = () => {
    const t = v.types.find((x) => x.key === addType)
    if (!t) return
    const existing = rows.find((r) => r.configKey === addType && addType !== 'custom')
    if (existing) {
      toggle(existing.key, true)
      return
    }
    const key = `new${Date.now()}`
    setRows((rs) => [
      ...rs.filter((r) => r.included),
      { key, id: null, configKey: t.key, title: t.key === 'custom' ? 'New part' : t.title, included: true, instructions: null, typeTitle: t.title, origin: 'user', reason: null, rfpRef: null, hasContent: false, checklist: [] },
      ...rs.filter((r) => !r.included),
    ])
    setExpanded(key)
    setDirty(true)
  }
  const addable = v.types.filter((t) => t.key === 'custom' || !rows.some((r) => r.configKey === t.key && r.included))

  return (
    <Card className="overflow-hidden">
      <CardHeader
        title="Proposal outline"
        icon="tasks"
        sub={
          v.status === 'confirmed'
            ? `${included.length} parts confirmed · only these are drafted and exported`
            : 'What this client asks for: tick, reorder, rename or add parts, then confirm'
        }
        right={
          <div className="flex items-center gap-2">
            <Chip tone={chip.tone} dot pulse={running}>
              {chip.label}
            </Chip>
            <Button size="sm" variant="ghost" icon={isOpen ? 'x' : 'edit'} onClick={() => setOpen(!isOpen)}>
              {isOpen ? 'Collapse' : 'Edit outline'}
            </Button>
          </div>
        }
      />

      {!isOpen ? (
        <div className="flex flex-wrap gap-1.5 px-4 py-3">
          {included.map((r, i) => (
            <span key={r.key} className="rounded-md border border-line bg-sunken/50 px-2 py-1 text-[12.5px]">
              <Mono className="mr-1 text-faint">{v.sections.find((s) => s.id === r.id)?.number || i + 1}</Mono>
              {r.title}
            </span>
          ))}
        </div>
      ) : (
        <div className="grid grid-cols-1 gap-0 lg:grid-cols-[minmax(0,7fr)_minmax(0,4fr)]">
          {/* ---------- parts ---------- */}
          <div className="border-line p-4 lg:border-r">
            {running && (
              <div className="mb-3 flex items-center gap-2 rounded-lg border border-violet/25 bg-violet-soft px-3 py-2 text-[13px] text-violet">
                <Icon name="sparkle" className="size-4" />
                Reading the RFP and proposing the outline… this takes about a minute.
              </div>
            )}
            {v.plan?.notes && !running && (
              <div className="mb-3 flex items-start gap-2 rounded-lg border border-line bg-sunken/50 px-3 py-2 text-[13px] text-muted">
                <Icon name="info" className="mt-0.5 size-4 shrink-0" />
                <span>{v.plan.notes}</span>
              </div>
            )}

            <ol className="space-y-1.5">
              {included.map((r, i) => (
                <li key={r.key} className={cx('rounded-lg border border-line bg-surface', expanded === r.key && 'border-violet/40')}>
                  <div className="flex items-start gap-2 px-2.5 py-2">
                    <input type="checkbox" checked onChange={() => toggle(r.key, false)} className="mt-2 accent-violet" title="Remove from this proposal" />
                    <Mono className="mt-2 w-5 shrink-0 text-right text-[12px] text-faint">{r.configKey === 'cover-letter' ? '–' : included.filter((x, k) => k <= i && x.configKey !== 'cover-letter').length}</Mono>
                    <div className="min-w-0 flex-1">
                      <input
                        value={r.title}
                        onChange={(e) => update(r.key, { title: e.target.value })}
                        className="w-full rounded-md border border-transparent bg-transparent px-1.5 py-1 text-[13.5px] font-medium outline-none hover:border-line focus:border-violet"
                      />
                      <div className="flex flex-wrap items-center gap-x-2 gap-y-0.5 px-1.5 text-[11.5px] text-muted">
                        <span className="text-faint">{r.typeTitle}</span>
                        <span className="text-faint">·</span>
                        <span>{originLabel[r.origin] ?? r.origin}</span>
                        {r.rfpRef && (
                          <>
                            <span className="text-faint">·</span>
                            <span className="truncate" title={r.rfpRef}>
                              {/^rfp\b/i.test(r.rfpRef) ? r.rfpRef : `RFP: ${r.rfpRef}`}
                            </span>
                          </>
                        )}
                        {(r.checklist?.length ?? 0) > 0 && (
                          <>
                            <span className="text-faint">·</span>
                            <span className="text-teal-strong" title={r.checklist!.map((c) => c.replace(/^!/, '• ')).join('\n')}>
                              +{r.checklist!.length} client item{r.checklist!.length > 1 ? 's' : ''}
                            </span>
                          </>
                        )}
                        {r.instructions && expanded !== r.key && (
                          <>
                            <span className="text-faint">·</span>
                            <span className="truncate text-violet" title={r.instructions}>
                              {r.instructions}
                            </span>
                          </>
                        )}
                      </div>
                      {r.reason && expanded !== r.key && <div className="line-clamp-1 px-1.5 text-[11.5px] text-faint" title={r.reason}>{r.reason}</div>}
                      {expanded === r.key && (
                        <div className="mt-1.5 space-y-1.5 px-1.5 pb-1">
                          {r.reason && <div className="text-[12px] text-muted">{r.reason}</div>}
                          <textarea
                            value={r.instructions ?? ''}
                            onChange={(e) => update(r.key, { instructions: e.target.value })}
                            rows={2}
                            placeholder={r.configKey === 'custom' ? 'Required: what this part must contain (scope, format, length)…' : 'Optional instructions for the writer: scope, length, format, focus…'}
                            className={cx(inputCls, 'text-[12.5px]')}
                          />
                          <div className="text-[11px] font-medium text-muted">What this client asks for here (checklist, one per line, “!” = mandatory)</div>
                          <textarea
                            value={(r.checklist ?? []).join('\n')}
                            onChange={(e) => update(r.key, { checklist: e.target.value.split('\n') })}
                            rows={Math.max(2, Math.min(6, (r.checklist?.length ?? 0) + 1))}
                            placeholder="e.g. !Revenue 2024 and 2025"
                            className={cx(inputCls, 'font-mono text-[12px]')}
                          />
                        </div>
                      )}
                    </div>
                    <div className="flex shrink-0 items-center">
                      <button className="cursor-pointer rounded p-1 text-faint hover:bg-sunken hover:text-fg disabled:opacity-30" disabled={i === 0} onClick={() => move(r.key, -1)} title="Move up">
                        <Icon name="chevron" className="size-3.5 -rotate-90" />
                      </button>
                      <button className="cursor-pointer rounded p-1 text-faint hover:bg-sunken hover:text-fg disabled:opacity-30" disabled={i === included.length - 1} onClick={() => move(r.key, 1)} title="Move down">
                        <Icon name="chevron" className="size-3.5 rotate-90" />
                      </button>
                      <button className="cursor-pointer rounded p-1 text-faint hover:bg-sunken hover:text-fg" onClick={() => setExpanded(expanded === r.key ? null : r.key)} title="Instructions">
                        <Icon name="edit" className="size-3.5" />
                      </button>
                      {r.configKey === 'custom' && !r.hasContent && (
                        <button className="cursor-pointer rounded p-1 text-faint hover:bg-red-soft hover:text-red" onClick={() => removeCustom(r.key)} title="Delete this part">
                          <Icon name="trash" className="size-3.5" />
                        </button>
                      )}
                    </div>
                  </div>
                </li>
              ))}
            </ol>

            <div className="mt-3 flex flex-wrap items-center gap-2">
              <select value={addType} onChange={(e) => setAddType(e.target.value)} className={cx(inputCls, 'w-auto py-1.5 text-[13px]')}>
                {addable.map((t) => (
                  <option key={t.key} value={t.key}>
                    {t.key === 'custom' ? 'Custom part (with instructions)' : t.title}
                  </option>
                ))}
              </select>
              <Button size="sm" icon="plus" onClick={add}>
                Add part
              </Button>
            </div>

            {excluded.length > 0 && (
              <div className="mt-4">
                <div className="mb-1.5 text-[11px] font-medium uppercase tracking-[0.06em] text-faint">Not in this proposal</div>
                <div className="flex flex-wrap gap-1.5">
                  {excluded.map((r) => (
                    <label key={r.key} className="inline-flex cursor-pointer items-center gap-1.5 rounded-md border border-dashed border-line px-2 py-1 text-[12.5px] text-muted hover:border-line-strong hover:text-fg" title={v.types.find((t) => t.key === r.configKey)?.summary}>
                      <input type="checkbox" checked={false} onChange={() => toggle(r.key, true)} className="accent-violet" />
                      {r.title}
                      {r.hasContent && <span className="text-faint">(has work)</span>}
                    </label>
                  ))}
                </div>
              </div>
            )}
          </div>

          {/* ---------- what the RFP asks for + instructions ---------- */}
          <div className="flex flex-col gap-4 bg-sunken/30 p-4">
            <div>
              <div className="mb-1.5 text-[11px] font-medium uppercase tracking-[0.06em] text-faint">What the RFP asks for</div>
              {!v.plan || v.plan.requestedParts.length === 0 ? (
                <p className="text-[12.5px] text-faint">{hasRfp ? 'Propose the outline to see what the RFP asks to be submitted.' : 'Upload the RFP first.'}</p>
              ) : (
                <ul className="space-y-1">
                  {v.plan.requestedParts.map((p, i) => {
                    const t = sectionTitle(p.sectionId)
                    return (
                      <li key={i} className="flex items-start gap-2 text-[12.5px]">
                        <Icon name={t ? 'check' : 'info'} className={cx('mt-0.5 size-3.5 shrink-0', t ? 'text-teal-strong' : 'text-amber')} />
                        <span className="min-w-0">
                          <span className="text-fg">{p.part}</span>
                          {p.rfpRef && <span className="text-faint"> · {p.rfpRef}</span>}
                          <span className="block text-muted">{t ? `→ ${t}` : p.note ? `not covered: ${p.note}` : 'not covered'}</span>
                        </span>
                      </li>
                    )
                  })}
                </ul>
              )}
            </div>

            <div>
              <div className="mb-1.5 text-[11px] font-medium uppercase tracking-[0.06em] text-faint">Instructions for the outline</div>
              <textarea
                value={instructions}
                onChange={(e) => {
                  setInstructions(e.target.value)
                  setDirty(true)
                }}
                rows={3}
                placeholder="e.g. indicative offer only, max 10 pages, no legal part, presentation for the workshop…"
                className={cx(inputCls, 'text-[12.5px]')}
              />
              <Button className="mt-2" size="sm" variant="violet" icon="sparkle" loading={propose.isPending || running} disabled={!hasRfp} onClick={() => propose.mutate()} title={hasRfp ? undefined : 'Upload the RFP first'}>
                {v.plan ? 'Propose again from the RFP' : 'Propose from the RFP'}
              </Button>
            </div>

            <ErrorBox error={propose.error || save.error} />
            {propose.data && propose.data.started === false && <div className="text-[12.5px] text-amber">{propose.data.reason}</div>}

            <div className="mt-auto flex flex-wrap items-center justify-end gap-2 border-t border-line pt-3">
              {dirty && <span className="mr-auto text-[12px] text-amber">Unsaved changes</span>}
              <Button size="sm" disabled={!dirty || running} loading={save.isPending && save.variables === false} onClick={() => save.mutate(false)}>
                Save
              </Button>
              <Button size="sm" variant="teal" icon="check" disabled={running || included.length === 0} loading={save.isPending && save.variables === true} onClick={() => save.mutate(true)}>
                Confirm outline
              </Button>
            </div>
          </div>
        </div>
      )}
    </Card>
  )
}
