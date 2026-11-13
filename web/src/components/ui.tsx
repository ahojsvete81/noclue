import { useEffect, useRef, useState, type ButtonHTMLAttributes, type ReactNode } from 'react'
import type { ItemState, ProjectStatus, SectionStatus } from '../api/types'
import { cx, initials, type Breakdown } from '../lib'

// ---------- Icons (inline, stroke-based) ----------

const paths: Record<string, ReactNode> = {
  info: <><circle cx="12" cy="12" r="9" /><path d="M12 11v5M12 8h.01" /></>,
  tool: <path d="M14.7 6.3a4 4 0 0 0-5.4 5.4L4 17l3 3 5.3-5.3a4 4 0 0 0 5.4-5.4l-2.5 2.5-2.4-.6-.6-2.4z" />,
  result: <><circle cx="12" cy="12" r="9" /><path d="m8 12.5 2.6 2.5L16 9.5" /></>,
  error: <><circle cx="12" cy="12" r="9" /><path d="m9 9 6 6M15 9l-6 6" /></>,
  upload: <><path d="M12 16V4M7 9l5-5 5 5" /><path d="M4 16v3a1 1 0 0 0 1 1h14a1 1 0 0 0 1-1v-3" /></>,
  download: <><path d="M12 4v12M7 11l5 5 5-5" /><path d="M4 16v3a1 1 0 0 0 1 1h14a1 1 0 0 0 1-1v-3" /></>,
  file: <><path d="M14 3H6a1 1 0 0 0-1 1v16a1 1 0 0 0 1 1h12a1 1 0 0 0 1-1V8z" /><path d="M14 3v5h5" /></>,
  trash: <><path d="M4 7h16M10 11v6M14 11v6" /><path d="M6 7l1 13h10l1-13M9 7V4h6v3" /></>,
  sparkle: <path d="M12 3v4M12 17v4M3 12h4M17 12h4M6 6l2.5 2.5M15.5 15.5 18 18M6 18l2.5-2.5M15.5 8.5 18 6" />,
  play: <path d="M7 5v14l11-7z" />,
  check: <path d="m5 12.5 4.5 4.5L19 7.5" />,
  x: <path d="M6 6l12 12M18 6 6 18" />,
  edit: <><path d="M4 20h4L19 9l-4-4L4 16z" /><path d="m13.5 6.5 4 4" /></>,
  chat: <path d="M4 5h16v11H9l-5 4z" />,
  send: <path d="M4 12 20 4l-6 16-3-7z" />,
  question: <><circle cx="12" cy="12" r="9" /><path d="M9.5 9.5a2.5 2.5 0 1 1 3.5 2.3c-.6.3-1 .9-1 1.6v.6M12 17h.01" /></>,
  user: <><circle cx="12" cy="8" r="4" /><path d="M4 21a8 8 0 0 1 16 0" /></>,
  refresh: <><path d="M20 11a8 8 0 0 0-14.3-4.9L4 8" /><path d="M4 4v4h4M4 13a8 8 0 0 0 14.3 4.9L20 16" /><path d="M20 20v-4h-4" /></>,
  arrow: <path d="M5 12h14M13 6l6 6-6 6" />,
  back: <path d="M19 12H5M11 6l-6 6 6 6" />,
  plus: <path d="M12 5v14M5 12h14" />,
  calendar: <><rect x="4" y="5" width="16" height="15" rx="2" /><path d="M4 10h16M9 3v4M15 3v4" /></>,
  link: <path d="M10 14a4 4 0 0 0 5.7 0l3-3a4 4 0 0 0-5.7-5.7l-1 1M14 10a4 4 0 0 0-5.7 0l-3 3a4 4 0 0 0 5.7 5.7l1-1" />,
  quote: <path d="M7 7h4v4c0 3-2 5-4 6M14 7h4v4c0 3-2 5-4 6" />,
  terminal: <><rect x="3" y="4" width="18" height="16" rx="2" /><path d="m7 9 3 3-3 3M13 15h4" /></>,
  book: <><path d="M4 5a2 2 0 0 1 2-2h13v16H6a2 2 0 0 0-2 2z" /><path d="M4 19V5" /></>,
  tasks: <><path d="M9 6h11M9 12h11M9 18h11" /><path d="m3.5 6 1.5 1.5L7.5 5M3.5 12l1.5 1.5L7.5 11M3.5 18l1.5 1.5L7.5 17" /></>,
  grid: <><rect x="4" y="4" width="7" height="7" rx="1.5" /><rect x="13" y="4" width="7" height="7" rx="1.5" /><rect x="4" y="13" width="7" height="7" rx="1.5" /><rect x="13" y="13" width="7" height="7" rx="1.5" /></>,
  chevron: <path d="m9 6 6 6-6 6" />,
  logout: <><path d="M14 4h4a2 2 0 0 1 2 2v12a2 2 0 0 1-2 2h-4" /><path d="M10 16l-4-4 4-4M6 12h10" /></>,
}

export function Icon({ name, className = '', strokeWidth = 1.8 }: { name: keyof typeof paths | string; className?: string; strokeWidth?: number }) {
  // keep the default size when the caller only passes colour/spacing classes, otherwise the svg fills its container
  const sized = /(^|\s|:)(size|w|h)-/.test(className)
  return (
    <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth={strokeWidth} strokeLinecap="round" strokeLinejoin="round" className={cx('shrink-0', !sized && 'size-4', className)} aria-hidden>
      {paths[name] ?? paths.info}
    </svg>
  )
}

// ---------- Buttons ----------

type BtnVariant = 'primary' | 'secondary' | 'ghost' | 'teal' | 'violet' | 'danger'
const btnStyles: Record<BtnVariant, string> = {
  primary: 'bg-ink text-ink-fg hover:opacity-90 shadow-card',
  secondary: 'bg-surface text-fg border border-line hover:border-line-strong hover:bg-sunken shadow-card',
  ghost: 'text-muted hover:text-fg hover:bg-sunken',
  teal: 'bg-teal text-white hover:bg-teal-strong shadow-card dark:text-[#06201c]',
  violet: 'bg-violet text-white hover:opacity-90 shadow-card dark:text-[#120d2b]',
  danger: 'text-red hover:bg-red-soft',
}

export function Button({
  variant = 'secondary',
  size = 'md',
  loading,
  icon,
  children,
  className,
  disabled,
  ...rest
}: ButtonHTMLAttributes<HTMLButtonElement> & { variant?: BtnVariant; size?: 'sm' | 'md'; loading?: boolean; icon?: string }) {
  return (
    <button
      {...rest}
      disabled={disabled || loading}
      className={cx(
        'inline-flex items-center justify-center gap-1.5 rounded-lg font-medium transition-all duration-150 select-none whitespace-nowrap',
        'disabled:opacity-50 disabled:cursor-not-allowed cursor-pointer active:scale-[0.98]',
        size === 'sm' ? 'h-7 px-2.5 text-[12.5px]' : 'h-9 px-3.5 text-[13.5px]',
        btnStyles[variant],
        className,
      )}
    >
      {loading ? <Spinner className="size-3.5" /> : icon ? <Icon name={icon} className={size === 'sm' ? 'size-3.5' : 'size-4'} /> : null}
      {children}
    </button>
  )
}

export function Spinner({ className = 'size-4' }: { className?: string }) {
  return (
    <svg viewBox="0 0 24 24" className={cx('animate-spin', className)} aria-hidden>
      <circle cx="12" cy="12" r="9" fill="none" stroke="currentColor" strokeOpacity="0.2" strokeWidth="3" />
      <path d="M21 12a9 9 0 0 0-9-9" fill="none" stroke="currentColor" strokeWidth="3" strokeLinecap="round" />
    </svg>
  )
}

// ---------- Surfaces ----------

export function Card({ children, className, ...rest }: { children: ReactNode; className?: string } & React.HTMLAttributes<HTMLDivElement>) {
  return (
    <div {...rest} className={cx('rounded-xl border border-line bg-surface shadow-card', className)}>
      {children}
    </div>
  )
}

export function CardHeader({ title, icon, right, sub }: { title: ReactNode; icon?: string; right?: ReactNode; sub?: ReactNode }) {
  return (
    <div className="flex items-center gap-3 border-b border-line px-4 py-3">
      {icon && <Icon name={icon} className="size-4 text-muted" />}
      <div className="min-w-0 flex-1">
        <div className="text-[13.5px] font-semibold tracking-[-0.005em]">{title}</div>
        {sub && <div className="text-xs text-muted">{sub}</div>}
      </div>
      {right}
    </div>
  )
}

export function Empty({ icon = 'info', art, title, children, className }: { icon?: string; art?: ReactNode; title: string; children?: ReactNode; className?: string }) {
  return (
    <div className={cx('flex flex-col items-center justify-center gap-2 px-6 py-10 text-center', className)}>
      {art ?? (
        <div className="grid size-10 place-items-center rounded-full bg-sunken text-faint">
          <Icon name={icon} className="size-5" />
        </div>
      )}
      <div className="font-medium">{title}</div>
      {children && <div className="max-w-sm text-[13px] text-muted">{children}</div>}
    </div>
  )
}

export function Skeleton({ className }: { className?: string }) {
  return <div className={cx('skeleton', className)} />
}

export function ErrorBox({ error, className }: { error: unknown; className?: string }) {
  if (!error) return null
  const msg = error instanceof Error ? error.message : String(error)
  return (
    <div className={cx('flex items-start gap-2 rounded-lg border border-red/30 bg-red-soft px-3 py-2 text-[13px] text-red', className)}>
      <Icon name="error" className="mt-0.5 size-4" />
      <span className="min-w-0 break-words">{msg}</span>
    </div>
  )
}

export function Avatar({ name, className, tone = 'neutral' }: { name: string; className?: string; tone?: 'neutral' | 'amber' | 'violet' | 'teal' }) {
  const tones = {
    neutral: 'bg-sunken text-muted border-line',
    amber: 'bg-amber-soft text-amber border-amber/30',
    violet: 'bg-violet-soft text-violet border-violet/30',
    teal: 'bg-teal-soft text-teal-strong border-teal/30',
  }
  return (
    <span className={cx('inline-grid size-7 shrink-0 place-items-center rounded-full border text-[11px] font-semibold', tones[tone], className)}>
      {initials(name) || '?'}
    </span>
  )
}

export function Mono({ children, className }: { children: ReactNode; className?: string }) {
  return <span className={cx('font-mono text-[0.92em] tabular-nums', className)}>{children}</span>
}

// ---------- Chips ----------

type Tone = 'neutral' | 'teal' | 'violet' | 'amber' | 'red' | 'tealSolid'
const toneStyles: Record<Tone, string> = {
  neutral: 'bg-sunken text-muted border-line',
  teal: 'bg-teal-soft text-teal-strong border-teal/25',
  tealSolid: 'bg-teal text-white border-teal dark:text-[#06201c]',
  violet: 'bg-violet-soft text-violet border-violet/25',
  amber: 'bg-amber-soft text-amber border-amber/30',
  red: 'bg-red-soft text-red border-red/30',
}

export function Chip({ tone = 'neutral', children, dot, pulse, className, title }: { tone?: Tone; children: ReactNode; dot?: boolean; pulse?: boolean; className?: string; title?: string }) {
  return (
    <span title={title} className={cx('inline-flex h-[22px] items-center gap-1.5 whitespace-nowrap rounded-full border px-2 text-[11.5px] font-medium', toneStyles[tone], className)}>
      {dot && <span className={cx('size-1.5 rounded-full bg-current', pulse && 'live-dot')} />}
      {children}
    </span>
  )
}

const sectionStatusMap: Record<SectionStatus, { tone: Tone; label: string }> = {
  pending: { tone: 'neutral', label: 'Pending' },
  drafting: { tone: 'violet', label: 'Drafting' },
  needs_expert: { tone: 'amber', label: 'Needs expert' },
  ready_for_review: { tone: 'teal', label: 'Ready for review' },
  approved: { tone: 'tealSolid', label: 'Approved' },
  failed: { tone: 'red', label: 'Failed' },
}

export function SectionStatusChip({ status }: { status: SectionStatus }) {
  const s = sectionStatusMap[status] ?? { tone: 'neutral' as Tone, label: status }
  return (
    <Chip tone={s.tone} dot pulse={status === 'drafting'}>
      {status === 'approved' && <Icon name="check" className="-ml-1 size-3" strokeWidth={2.6} />}
      {s.label}
    </Chip>
  )
}

const projectStatusMap: Record<ProjectStatus, { tone: Tone; label: string }> = {
  new: { tone: 'neutral', label: 'New' },
  analyzing: { tone: 'violet', label: 'Analyzing' },
  analyzed: { tone: 'teal', label: 'Analyzed' },
  failed: { tone: 'red', label: 'Failed' },
}

export function ProjectStatusChip({ status }: { status: ProjectStatus }) {
  const s = projectStatusMap[status] ?? { tone: 'neutral' as Tone, label: status }
  return (
    <Chip tone={s.tone} dot pulse={status === 'analyzing'}>
      {s.label}
    </Chip>
  )
}

const itemStateMap: Record<ItemState, { tone: Tone; label: string }> = {
  missing: { tone: 'amber', label: 'Missing' },
  drafted: { tone: 'violet', label: 'Drafted' },
  sourced: { tone: 'teal', label: 'Sourced' },
  approved: { tone: 'tealSolid', label: 'Approved' },
}

export function ItemStateChip({ state }: { state: ItemState | string }) {
  const s = itemStateMap[state as ItemState] ?? { tone: 'neutral' as Tone, label: state }
  return (
    <Chip tone={s.tone} className="w-[76px] justify-center">
      {s.label}
    </Chip>
  )
}

export const fillModeLabel: Record<string, string> = {
  generated: 'Generated',
  contributed: 'Contributed',
  computed: 'Computed',
}

export function FillModeTag({ mode }: { mode: string }) {
  const icon = mode === 'generated' ? 'sparkle' : mode === 'computed' ? 'grid' : 'user'
  return (
    <span className="inline-flex items-center gap-1.5 text-[12.5px] text-muted">
      <Icon name={icon} className="size-3.5 text-faint" />
      {fillModeLabel[mode] ?? mode}
    </span>
  )
}

// ---------- Readiness bar ----------

export function ReadinessBar({
  b,
  pct,
  size = 'md',
  live,
  showPct = true,
  className,
}: {
  b: Breakdown
  pct: number
  size?: 'sm' | 'md' | 'lg'
  live?: boolean
  showPct?: boolean
  className?: string
}) {
  const prev = useRef(pct)
  const [delta, setDelta] = useState<{ v: number; k: number } | null>(null)
  useEffect(() => {
    const d = pct - prev.current
    prev.current = pct
    if (d !== 0) {
      setDelta({ v: d, k: Date.now() })
      const t = setTimeout(() => setDelta(null), 1900)
      return () => clearTimeout(t)
    }
  }, [pct])

  const h = size === 'lg' ? 'h-3.5' : size === 'md' ? 'h-2.5' : 'h-2'
  const pctW = size === 'lg' ? 'text-2xl w-[72px]' : 'text-[13px] w-[42px]'
  const sourcedW = `${(b.sourced * 100).toFixed(2)}%`
  const draftedW = `${(b.drafted * 100).toFixed(2)}%`

  return (
    <div className={cx('flex items-center gap-3', className)}>
      <div
        className={cx('relative flex flex-1 overflow-hidden rounded-full bg-track', h)}
        role="progressbar"
        aria-valuenow={pct}
        aria-valuemin={0}
        aria-valuemax={100}
        title={`Sourced or approved ${Math.round(b.sourced * 100)}% · Drafted ${Math.round(b.drafted * 100)}% · Missing ${Math.round(b.missing * 100)}%`}
      >
        <div className="seg h-full bg-teal" style={{ width: sourcedW }} />
        <div className={cx('seg seg-drafted h-full', live && 'seg-live')} style={{ width: draftedW }} />
      </div>
      {showPct && (
        <div className={cx('relative text-right font-mono font-semibold tabular-nums', pctW)}>
          {pct}
          <span className="text-[0.7em] font-medium text-faint">%</span>
          {delta && (
            <span
              key={delta.k}
              className={cx(
                'delta-pop pointer-events-none absolute -top-4 right-0 rounded px-1 text-[10.5px] font-semibold',
                delta.v > 0 ? 'bg-teal-soft text-teal-strong' : 'bg-red-soft text-red',
              )}
            >
              {delta.v > 0 ? '+' : ''}
              {delta.v}
            </span>
          )}
        </div>
      )}
    </div>
  )
}

export function ReadinessLegend({ className }: { className?: string }) {
  return (
    <div className={cx('flex flex-wrap items-center gap-x-4 gap-y-1 text-xs text-muted', className)}>
      <span className="inline-flex items-center gap-1.5"><span className="h-2 w-3.5 rounded-sm bg-teal" />Sourced / approved</span>
      <span className="inline-flex items-center gap-1.5"><span className="seg-drafted h-2 w-3.5 rounded-sm" />Drafted</span>
      <span className="inline-flex items-center gap-1.5"><span className="h-2 w-3.5 rounded-sm bg-track border border-line" />Missing</span>
    </div>
  )
}

// ---------- Form bits ----------

export const inputCls =
  'w-full rounded-lg border border-line bg-surface px-3 py-2 text-[13.5px] text-fg placeholder:text-faint outline-none transition focus:border-violet focus:ring-3 focus:ring-violet/15'

export function Field({ label, children, hint }: { label: string; children: ReactNode; hint?: string }) {
  return (
    <label className="block">
      <span className="mb-1 block text-xs font-medium text-muted">{label}</span>
      {children}
      {hint && <span className="mt-1 block text-[11.5px] text-faint">{hint}</span>}
    </label>
  )
}
