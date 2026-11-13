// W6: puts the backend's annotation spans into a paragraph's markdown so react-markdown renders them in place.
// Each covered piece of text becomes a link `[piece](#ann-3.7)` (ids of the spans covering it); the page's `a`
// renderer turns such links into highlights. Pieces are cut at markdown syntax (emphasis, code ticks, table pipes,
// line breaks), so a span that crosses `**` or a table cell never breaks the markdown. Spans inside inline code are
// dropped (a link there would show as literal text).

import type { AnnotationSpan } from '../../api/workspace'

export const ANN_PREFIX = '#ann-'

/** Ids of the spans a highlight link stands for, or null for an ordinary link. */
export function annIds(href: string | undefined | null): number[] | null {
  if (!href || !href.startsWith(ANN_PREFIX)) return null
  return href
    .slice(ANN_PREFIX.length)
    .split('.')
    .map(Number)
    .filter((n) => Number.isFinite(n))
}

const esc = (s: string) => s.replace(/([\\[\]])/g, '\\$1')

/** Cut at markdown syntax; syntax pieces pass through unchanged, text pieces become links. */
function wrap(seg: string, ids: string): string {
  const parts = seg.split(/(\*\*|__|\*|`|\n|\\\||\|)/)
  let out = ''
  for (const p of parts) {
    if (!p) continue
    if (/^(\*\*|__|\*|`|\n|\\\||\|)$/.test(p) || !p.trim()) {
      out += p
      continue
    }
    const lead = p.match(/^\s*/)![0]
    const trail = p.match(/\s*$/)![0]
    const core = p.slice(lead.length, p.length - trail.length)
    out += `${lead}[${esc(core)}](${ANN_PREFIX}${ids})${trail}`
  }
  return out
}

export function annotateMarkdown(text: string, spans: AnnotationSpan[]): string {
  if (!spans.length) return text
  const code: [number, number][] = []
  for (const m of text.matchAll(/`[^`\n]+`/g)) code.push([m.index!, m.index! + m[0].length])
  const ok = spans
    .map((s) => ({ ...s, start: Math.max(0, Math.min(text.length, s.start)), end: Math.max(0, Math.min(text.length, s.end)) }))
    .filter((s) => s.end > s.start && !code.some(([a, b]) => s.start < b && s.end > a))
  if (!ok.length) return text
  const bounds = [...new Set([0, text.length, ...ok.flatMap((s) => [s.start, s.end])])].sort((a, b) => a - b)
  let out = ''
  for (let i = 0; i + 1 < bounds.length; i++) {
    const a = bounds[i]!
    const b = bounds[i + 1]!
    const seg = text.slice(a, b)
    const cover = ok.filter((s) => s.start <= a && s.end >= b)
    out += cover.length ? wrap(seg, cover.map((s) => s.id).join('.')) : seg
  }
  return out
}

/** Which span decides the look of a highlight covering several: blocking first. */
const rank: Record<string, number> = { unsourced: 0, requirement: 1, tbd: 2, finding: 3, changed: 4 }
export function leadSpan(list: AnnotationSpan[]): AnnotationSpan | undefined {
  return [...list].sort((a, b) => (rank[a.kind] ?? 9) - (rank[b.kind] ?? 9) || (a.end - a.start) - (b.end - b.start))[0]
}

/** Minutes a closed-form question takes (for "Confirm the region · 1 min"). */
export function minutesFor(kind: string | undefined) {
  return kind === 'confirm' || kind === 'choice' || kind === 'number' ? 1 : kind === 'upload' ? 2 : 3
}

/** Verb for the next step on a question. */
export function verbFor(kind: string | undefined) {
  return kind === 'confirm' ? 'Confirm' : kind === 'choice' ? 'Choose' : kind === 'number' ? 'Give' : kind === 'upload' ? 'Upload' : 'Answer'
}

/** A question as a short imperative: "Which region pair should …?" → "the region pair …". Keeps it short. */
export function shortQuestion(text: string, max = 70) {
  const t = text.replace(/\s+/g, ' ').trim()
  return t.length <= max ? t : t.slice(0, max - 1).trimEnd() + '…'
}
