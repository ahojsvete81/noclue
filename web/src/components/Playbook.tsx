import { useQuery } from '@tanstack/react-query'
import Markdown from 'react-markdown'
import remarkGfm from 'remark-gfm'
import { api } from '../api/client'
import type { ChecklistItem, Playbook, RoutingRule } from '../api/types'
import { cx, humanize } from '../lib'
import { Chip, Icon } from './ui'

const preferLabel: Record<string, string> = {
  same_industry: 'Same industry',
  same_technology: 'Same technology',
  free_capacity: 'Free capacity',
  rfp_language: 'Speaks the RFP language',
}

export const DECISION_TIP = 'Needs an expert decision; an RFP quote alone is not enough'

export function usePlaybook(key: string | undefined) {
  return useQuery({
    queryKey: ['playbook', key],
    queryFn: () => api.playbook(key!),
    enabled: !!key,
    staleTime: 30_000,
  })
}

/** Small violet "decision" badge with a hover tooltip. */
export function DecisionBadge() {
  return (
    <span className="group/dec relative inline-flex" tabIndex={0} aria-label={DECISION_TIP}>
      <span className="inline-flex h-[18px] cursor-help items-center gap-1 rounded-full border border-amber/35 bg-amber-soft px-1.5 text-[10.5px] font-semibold uppercase tracking-[0.04em] text-amber">
        <Icon name="user" className="size-2.5" strokeWidth={2.4} />
        decision
      </span>
      <span
        role="tooltip"
        className="pointer-events-none absolute bottom-full left-1/2 z-20 mb-1.5 w-[220px] -translate-x-1/2 rounded-lg bg-ink px-2.5 py-1.5 text-[11.5px] font-normal normal-case leading-snug tracking-normal text-ink-fg opacity-0 shadow-pop transition group-hover/dec:opacity-100 group-focus/dec:opacity-100"
      >
        {DECISION_TIP}
      </span>
    </span>
  )
}

function SkillList({ skills }: { skills: Record<string, number> }) {
  const entries = Object.entries(skills ?? {})
  if (!entries.length) return <span className="text-faint">any</span>
  return (
    <span className="flex flex-wrap gap-1">
      {entries.map(([s, l]) => (
        <span key={s} className="inline-flex items-center gap-1 rounded bg-sunken px-1.5 py-0.5 font-mono text-[11px] ring-1 ring-line">
          {s}
          <span className="text-faint">≥{l}</span>
        </span>
      ))}
    </span>
  )
}

function Roles({ rule }: { rule: RoutingRule }) {
  return (
    <span className="flex flex-wrap gap-1">
      {rule.roles.map((r) => (
        <Chip key={r} tone="amber">
          {humanize(r)}
        </Chip>
      ))}
      {rule.fallbackRoles.map((r) => (
        <Chip key={r} title="Fallback role">
          {humanize(r)} <span className="text-faint">fallback</span>
        </Chip>
      ))}
      {rule.roles.length + rule.fallbackRoles.length === 0 && <span className="text-faint">any role</span>}
    </span>
  )
}

function Row({ label, children }: { label: string; children: React.ReactNode }) {
  return (
    <div className="flex items-start gap-2">
      <span className="w-[88px] shrink-0 pt-0.5 text-faint">{label}</span>
      <div className="min-w-0 flex-1">{children}</div>
    </div>
  )
}

/** Compact routing card: owner rule, contributors with their items and why, decision items, inputs, learnedFrom. */
export function RoutingSummary({ pb, checklist, className }: { pb: Playbook; checklist?: ChecklistItem[]; className?: string }) {
  const itemText = (k: string) => checklist?.find((i) => i.key === k)?.text ?? k
  return (
    <div className={cx('space-y-3 text-[12.5px]', className)}>
      <div className="rounded-lg border border-line bg-sunken/40 p-3">
        <div className="mb-2 flex items-center gap-1.5 text-[11px] font-semibold uppercase tracking-[0.06em] text-muted">
          <Icon name="user" className="size-3.5" /> Owner
        </div>
        <div className="space-y-1.5">
          <Row label="Roles">
            <Roles rule={pb.owner} />
          </Row>
          <Row label="Skills">
            <SkillList skills={pb.owner.skills} />
          </Row>
          {pb.owner.prefer.length > 0 && (
            <Row label="Prefers">
              <span className="text-muted">{pb.owner.prefer.map((x) => preferLabel[x] ?? humanize(x)).join(' · ')}</span>
            </Row>
          )}
          <Row label="Load">
            <span className="text-muted">max {pb.owner.maxSectionsPerExpert} sections per expert</span>
          </Row>
        </div>
      </div>

      {pb.contributors.length > 0 && (
        <div className="rounded-lg border border-line bg-sunken/40 p-3">
          <div className="mb-2 flex items-center gap-1.5 text-[11px] font-semibold uppercase tracking-[0.06em] text-muted">
            <Icon name="chat" className="size-3.5" /> Contributors
          </div>
          <ul className="space-y-2.5">
            {pb.contributors.map((c, i) => (
              <li key={i} className="space-y-1.5">
                <Row label="Roles">
                  <Roles rule={c} />
                </Row>
                <Row label="Skills">
                  <SkillList skills={c.skills} />
                </Row>
                <Row label="Answers">
                  <span className="flex flex-wrap gap-1">
                    {c.items.map((k) => (
                      <span key={k} className="rounded bg-violet-soft px-1.5 py-0.5 text-[11.5px] text-violet" title={k}>
                        {itemText(k)}
                      </span>
                    ))}
                  </span>
                </Row>
                {c.why && (
                  <Row label="Why">
                    <span className="italic text-fg/80">{c.why}</span>
                  </Row>
                )}
              </li>
            ))}
          </ul>
        </div>
      )}

      <div className="space-y-1.5 px-1">
        {pb.decisionItems.length > 0 && (
          <Row label="Decisions">
            <span className="flex flex-wrap gap-1" title={DECISION_TIP}>
              {pb.decisionItems.map((k) => (
                <span key={k} className="rounded border border-amber/30 bg-amber-soft px-1.5 py-0.5 text-[11.5px] text-amber">
                  {itemText(k)}
                </span>
              ))}
            </span>
          </Row>
        )}
        {pb.inputs.rfp.length > 0 && (
          <Row label="RFP signals">
            <span className="flex flex-wrap gap-1">
              {pb.inputs.rfp.map((s) => (
                <span key={s} className="rounded bg-teal-soft px-1.5 py-0.5 font-mono text-[10.5px] text-teal-strong">
                  {s}
                </span>
              ))}
            </span>
          </Row>
        )}
        {(pb.inputs.kb.length > 0 || pb.inputs.pastProjects) && (
          <Row label="Knowledge">
            <span className="text-muted">
              {[pb.inputs.kb.length ? `KB: ${pb.inputs.kb.join(', ')}` : null, pb.inputs.pastProjects ? 'comparable past projects' : null]
                .filter(Boolean)
                .join(' · ')}
            </span>
          </Row>
        )}
        {pb.inputs.sections.length > 0 && (
          <Row label="Reads first">
            <span className="font-mono text-[11.5px] text-muted">{pb.inputs.sections.join(', ')}</span>
          </Row>
        )}
        {pb.learnedFrom && (
          <Row label="Learned from">
            <span className="text-muted">{pb.learnedFrom}</span>
          </Row>
        )}
      </div>
    </div>
  )
}

export function PlaybookBody({ pb }: { pb: Playbook }) {
  return (
    <div className="md">
      <Markdown remarkPlugins={[remarkGfm]}>{pb.body}</Markdown>
    </div>
  )
}
