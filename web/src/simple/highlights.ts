import type { JudgeFinding } from '../api/score'
import type { AnnotationSpan, AnnotationsView } from '../api/workspace'
import { paragraphsOf, splitSegments } from '../components/workspace/paragraphs'

export const PROPOSAL_LANGUAGES = [
  { value: 'English', label: 'English' },
  { value: 'German', label: 'German' },
  { value: 'Czech', label: 'Czech' },
] as const

export const normText = (s: string) => s.replace(/\s+/g, ' ').trim()

/** Kinds we highlight in yellow as incomplete or low-quality. */
export function isYellowSpan(s: AnnotationSpan): boolean {
  if (s.kind === 'tbd' || s.kind === 'unsourced' || s.kind === 'finding') return true
  if (s.kind === 'requirement' && (s.severity === 'warn' || s.severity === 'error')) return true
  return false
}

export function findingKindLabel(kind: string): string {
  switch (kind) {
    case 'missing-fact':
      return 'Missing fact / proof'
    case 'decision':
      return 'Open decision'
    case 'compliance':
      return 'Compliance gap'
    case 'style':
      return 'Style / clarity'
    default:
      return 'Quality issue'
  }
}

/** Extract the inner prompt from `[TBD: go-live date]` -> `go-live date`. */
export function tbdHint(raw: string): string {
  const m = /^\[\s*TBD\s*[:\-–—]?\s*(.*?)\s*\]$/i.exec(raw.trim())
  return m && m[1] ? m[1] : 'Enter value'
}

/**
 * Fallback spans built client-side when backend annotations are not loaded yet or lag a version:
 * matches `[TBD ...]` placeholders and verbatim judge finding quotes in the paragraph text.
 */
export function buildFallbackSpans(text: string, findings: JudgeFinding[]): AnnotationSpan[] {
  const spans: AnnotationSpan[] = []
  let id = 10_000

  for (const m of text.matchAll(/\[TBD[^\]]*\]/gi)) {
    const start = m.index ?? 0
    spans.push({
      id: id++,
      start,
      end: start + m[0].length,
      kind: 'tbd',
      label: 'Missing value (TBD)',
      severity: 'warn',
      detail: m[0],
      questionId: null,
      expectationKey: null,
      findingIndex: null,
    })
  }

  findings.forEach((f, idx) => {
    if (!f.quote) return
    const pos = text.indexOf(f.quote)
    if (pos < 0) return
    spans.push({
      id: id++,
      start: pos,
      end: pos + f.quote.length,
      kind: 'finding',
      label: findingKindLabel(f.kind),
      severity: f.kind === 'compliance' ? 'error' : 'warn',
      detail: f.text,
      questionId: null,
      expectationKey: null,
      findingIndex: idx,
    })
  })

  return spans
}

/**
 * Replace a span `[start, end]` inside a paragraph's markdown.
 * When replacing a `[TBD ...]` wrapped in `**...**`, strips the bold wrapper so the entered value reads naturally.
 */
export function replaceSpanInParagraph(
  paraText: string,
  start: number,
  end: number,
  replacement: string,
  isTbd: boolean,
): string {
  let s = Math.max(0, Math.min(paraText.length, start))
  let e = Math.max(s, Math.min(paraText.length, end))
  if (isTbd && s >= 2 && e + 2 <= paraText.length && paraText.slice(s - 2, s) === '**' && paraText.slice(e, e + 2) === '**') {
    s -= 2
    e += 2
  }
  return paraText.slice(0, s) + replacement + paraText.slice(e)
}

/**
 * Replace one paragraph (by its `splitSegments` index) inside the full section markdown
 * while preserving every other heading, rule, and paragraph verbatim.
 */
export function replaceParagraphInContent(content: string, paraIndex: number, newParaText: string): string {
  const normalized = content.replace(/\r\n?/g, '\n')
  const segments = splitSegments(normalized)
  let cursor = 0

  for (const seg of segments) {
    if (seg.kind === 'rule') continue
    const needle = seg.text
    let pos = normalized.indexOf(needle, cursor)
    if (pos < 0 && seg.kind === 'para') {
      // Lines in the source may have trailing spaces trimmed by splitSegments; fall back to line-start search.
      const firstLine = needle.split('\n')[0] ?? ''
      pos = firstLine ? normalized.indexOf(firstLine, cursor) : -1
    }
    if (seg.kind === 'para' && seg.index === paraIndex) {
      if (pos >= 0 && normalized.slice(pos, pos + needle.length) === needle) {
        return normalized.slice(0, pos) + newParaText + normalized.slice(pos + needle.length)
      }
      // Fallback: reconstruct from segments if trailing spaces prevented an exact slice
      return segments
        .map((s) => (s.kind === 'rule' ? '---' : s.kind === 'para' && s.index === paraIndex ? newParaText : s.text))
        .join('\n\n')
    }
    if (pos >= 0) cursor = pos + needle.length
  }

  return normalized
}

export interface HighlightSummary {
  inlineCount: number
  unanchoredFindings: JudgeFinding[]
  missingGhosts: { key: string; text: string; questionId: string | null }[]
}

export function computeHighlightSummary(
  content: string,
  ann: AnnotationsView | null,
  findings: JudgeFinding[],
): HighlightSummary {
  const segments = splitSegments(content)
  const paras = paragraphsOf(segments)
  let inlineCount = 0
  const anchoredFindingIndices = new Set<number>()

  for (const p of paras) {
    const a = ann?.paragraphs[p.index]
    const matches = a && normText(a.text) === normText(p.text)
    const spans = matches ? a.spans.filter(isYellowSpan) : buildFallbackSpans(p.text, findings)
    inlineCount += spans.length
    for (const s of spans) {
      if (s.findingIndex != null) anchoredFindingIndices.add(s.findingIndex)
    }
  }

  const unanchoredFindings = findings.filter((f, idx) => !anchoredFindingIndices.has(idx) && (!f.quote || !content.includes(f.quote)))
  const missingGhosts = (ann?.ghosts ?? [])
    .filter((g) => g.kind === 'missing' || g.kind === 'decision' || g.kind === 'confirm')
    .map((g) => ({ key: g.key, text: g.text, questionId: g.questionId }))

  return { inlineCount, unanchoredFindings, missingGhosts }
}
