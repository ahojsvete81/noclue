import type { ItemState, SectionItem } from './api/types'

export const isDone = (s: string) => s === 'sourced' || s === 'approved'

export interface Breakdown {
  /** weight fractions 0..1 */
  sourced: number
  drafted: number
  missing: number
  counts: Record<ItemState, number>
  total: number
}

export function breakdown(items: SectionItem[]): Breakdown {
  let s = 0
  let d = 0
  let m = 0
  const counts: Record<ItemState, number> = { missing: 0, drafted: 0, sourced: 0, approved: 0 }
  for (const i of items) {
    const w = Math.max(1, i.weight || 1)
    const st = (i.state in counts ? i.state : 'missing') as ItemState
    counts[st]++
    if (isDone(st)) s += w
    else if (st === 'drafted') d += w
    else m += w
  }
  const total = s + d + m
  if (total === 0) return { sourced: 0, drafted: 0, missing: 1, counts, total: 0 }
  return { sourced: s / total, drafted: d / total, missing: m / total, counts, total: items.length }
}

/** Mean of per-section breakdowns, so the overall bar matches the mean of readinessPct. */
export function meanBreakdown(list: Breakdown[]): Breakdown {
  const counts: Record<ItemState, number> = { missing: 0, drafted: 0, sourced: 0, approved: 0 }
  if (list.length === 0) return { sourced: 0, drafted: 0, missing: 1, counts, total: 0 }
  let s = 0
  let d = 0
  let total = 0
  for (const b of list) {
    s += b.sourced
    d += b.drafted
    total += b.total
    for (const k of Object.keys(counts) as ItemState[]) counts[k] += b.counts[k]
  }
  s /= list.length
  d /= list.length
  return { sourced: s, drafted: d, missing: Math.max(0, 1 - s - d), counts, total }
}

export function formatDate(d: string | null | undefined) {
  if (!d) return '—'
  const dt = new Date(d.length === 10 ? d + 'T00:00:00' : d)
  if (isNaN(dt.getTime())) return d
  return dt.toLocaleDateString('en-GB', { day: 'numeric', month: 'short', year: 'numeric' })
}

export function formatTime(d: string) {
  const dt = new Date(d)
  if (isNaN(dt.getTime())) return ''
  return dt.toLocaleTimeString('en-GB', { hour: '2-digit', minute: '2-digit', second: '2-digit' })
}

export function relTime(d: string | null | undefined) {
  if (!d) return ''
  const dt = new Date(d)
  const diff = (Date.now() - dt.getTime()) / 1000
  if (isNaN(diff)) return ''
  if (diff < 45) return 'just now'
  if (diff < 3600) return `${Math.round(diff / 60)} min ago`
  if (diff < 86400) return `${Math.round(diff / 3600)} h ago`
  return formatDate(d)
}

export function daysLeft(d: string | null | undefined): number | null {
  if (!d) return null
  const dt = new Date(d + 'T00:00:00')
  if (isNaN(dt.getTime())) return null
  const today = new Date()
  today.setHours(0, 0, 0, 0)
  return Math.round((dt.getTime() - today.getTime()) / 86400000)
}

export function formatBytes(n: number) {
  if (n < 1024) return `${n} B`
  if (n < 1024 * 1024) return `${(n / 1024).toFixed(0)} KB`
  return `${(n / 1024 / 1024).toFixed(1)} MB`
}

export function initials(name: string) {
  return name
    .split(/\s+/)
    .filter(Boolean)
    .slice(0, 2)
    .map((p) => p[0]!.toUpperCase())
    .join('')
}

export function humanize(s: string) {
  return s.replace(/[_.-]+/g, ' ').replace(/^\w/, (c) => c.toUpperCase())
}

export function errorText(e: unknown) {
  if (!e) return ''
  if (e instanceof Error) return e.message
  return String(e)
}

export function cx(...c: (string | false | null | undefined)[]) {
  return c.filter(Boolean).join(' ')
}
