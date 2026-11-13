import { diffWords } from 'diff'
import { useMemo } from 'react'
import Markdown from 'react-markdown'
import remarkGfm from 'remark-gfm'
import { cx } from '../../lib'
import { InlineDiff } from './InlineDiff'
import { plain } from './paragraphs'

// WS-02: a paragraph diff that keeps markdown tables as tables (changed cells marked, added rows teal, removed rows
// struck) instead of raw `|` text. Other paragraphs use the inline word diff.

const isTableLine = (l: string) => l.trimStart().startsWith('|')
const isSeparator = (l: string) => /^\|?\s*:?-{2,}:?\s*(\|\s*:?-{2,}:?\s*)*\|?$/.test(l.trim())
export const isTable = (text: string | null | undefined) => {
  const lines = (text ?? '').split('\n').filter((l) => l.trim())
  return lines.length > 0 && lines.every(isTableLine)
}

function cells(line: string): string[] {
  let t = line.trim()
  if (t.startsWith('|')) t = t.slice(1)
  if (t.endsWith('|') && !t.endsWith('\\|')) t = t.slice(0, -1)
  return t.split(/(?<!\\)\|/).map((c) => c.trim())
}

function parse(text: string): { head: string[] | null; rows: string[][] } {
  const lines = text.split('\n').filter((l) => l.trim() && isTableLine(l))
  const sep = lines.findIndex(isSeparator)
  if (sep === 1) return { head: cells(lines[0]!), rows: lines.slice(2).filter((l) => !isSeparator(l)).map(cells) }
  return { head: null, rows: lines.filter((l) => !isSeparator(l)).map(cells) }
}

const norm = (s: string) => s.replace(/\*\*|__|`/g, '').replace(/\s+/g, ' ').trim()
const cellText = (s: string) => s.replace(/\*\*|__/g, '').replace(/<br\s*\/?>/gi, ' ')

type Row = { kind: 'same' | 'changed' | 'added' | 'removed'; before: string[] | null; after: string[] | null }

/** Rows matched by their first cell (the requirement ID / key), else by position among the unmatched. */
function matchRows(before: string[][], after: string[][]): Row[] {
  const used = new Set<number>()
  const out: Row[] = []
  const key = (r: string[]) => norm(r[0] ?? '').toLowerCase()
  const pairs = after.map((r) => {
    const k = key(r)
    const i = k ? before.findIndex((b, j) => !used.has(j) && key(b) === k) : -1
    if (i >= 0) used.add(i)
    return i
  })
  // unmatched after rows: take the unmatched before row at the same position when it looks alike
  after.forEach((r, n) => {
    if (pairs[n]! >= 0) return
    if (n < before.length && !used.has(n) && similar(before[n]!, r)) {
      used.add(n)
      pairs[n] = n
    }
  })
  let bi = 0
  after.forEach((r, n) => {
    const i = pairs[n]!
    if (i >= 0) {
      // removed rows before this one keep their place
      for (; bi < i; bi++) if (!pairs.includes(bi)) out.push({ kind: 'removed', before: before[bi]!, after: null })
      bi = Math.max(bi, i + 1)
      const same = r.length === before[i]!.length && r.every((c, x) => norm(c) === norm(before[i]![x] ?? ''))
      out.push({ kind: same ? 'same' : 'changed', before: before[i]!, after: r })
    } else out.push({ kind: 'added', before: null, after: r })
  })
  for (; bi < before.length; bi++) if (!pairs.includes(bi)) out.push({ kind: 'removed', before: before[bi]!, after: null })
  return out
}

function similar(a: string[], b: string[]) {
  const wa = new Set(norm(a.join(' ')).toLowerCase().split(' '))
  const wb = norm(b.join(' ')).toLowerCase().split(' ')
  const common = wb.filter((w) => wa.has(w)).length
  return common * 2 >= Math.min(wa.size, wb.length)
}

function CellDiff({ before, after }: { before: string; after: string }) {
  const parts = useMemo(() => diffWords(cellText(before), cellText(after)), [before, after])
  return (
    <>
      {parts.map((p, i) =>
        p.added ? (
          <ins key={i} className="rounded-[3px] bg-teal-soft px-0.5 text-teal-strong no-underline">
            {p.value}
          </ins>
        ) : p.removed ? (
          <del key={i} className="rounded-[3px] bg-red-soft px-0.5 text-red line-through decoration-red/60">
            {p.value}
          </del>
        ) : (
          <span key={i}>{p.value}</span>
        ),
      )}
    </>
  )
}

export function TableDiff({ before, after, onlyChanged }: { before: string; after: string; onlyChanged?: boolean }) {
  const b = useMemo(() => parse(before), [before])
  const a = useMemo(() => parse(after), [after])
  const rows = useMemo(() => matchRows(b.rows, a.rows), [b, a])
  const head = a.head ?? b.head
  const shown = onlyChanged ? rows.filter((r) => r.kind !== 'same') : rows
  const hidden = rows.length - shown.length
  return (
    <div className="scroll-thin overflow-x-auto">
      <table className="w-full border-collapse text-[13px] leading-[1.5]">
        {head && (
          <thead>
            <tr>
              {head.map((h, i) => (
                <th key={i} className="border border-line bg-sunken/70 px-2 py-1 text-left font-semibold">
                  {cellText(h)}
                </th>
              ))}
            </tr>
          </thead>
        )}
        <tbody>
          {shown.map((r, n) => {
            const cols = Math.max(r.after?.length ?? 0, r.before?.length ?? 0)
            return (
              <tr key={n} className={cx(r.kind === 'added' && 'bg-teal-soft/50', r.kind === 'removed' && 'bg-red-soft/50 text-red line-through decoration-red/50')}>
                {Array.from({ length: cols }, (_, x) => {
                  const bc = r.before?.[x] ?? ''
                  const ac = r.after?.[x] ?? ''
                  const changed = r.kind === 'changed' && norm(bc) !== norm(ac)
                  return (
                    <td key={x} className={cx('border border-line px-2 py-1 align-top', changed && 'bg-amber-soft/45')}>
                      {changed ? <CellDiff before={bc} after={ac} /> : cellText(r.kind === 'removed' ? bc : ac)}
                    </td>
                  )
                })}
              </tr>
            )
          })}
        </tbody>
      </table>
      {hidden > 0 && <div className="mt-1 text-[11.5px] text-muted">{hidden} unchanged row{hidden === 1 ? '' : 's'} not shown</div>}
    </div>
  )
}

/** Diff of one paragraph: a table stays a table; other text gets the inline word diff. */
export function MarkdownDiff({ before, after, className, onlyChanged }: { before: string; after: string; className?: string; onlyChanged?: boolean }) {
  if (isTable(before) && isTable(after)) return <TableDiff before={before} after={after} onlyChanged={onlyChanged} />
  return <InlineDiff before={plain(before)} after={plain(after)} className={className} />
}

/** A whole paragraph added or removed: tables render as tables, tinted. */
export function MarkdownBlock({ text, tone }: { text: string; tone: 'added' | 'removed' }) {
  return (
    <div className={cx('md scroll-thin overflow-x-auto rounded-md px-2 py-1.5 text-[14px]', tone === 'added' ? 'bg-teal-soft/60' : 'bg-red-soft/60 text-red line-through decoration-red/50')}>
      <Markdown remarkPlugins={[remarkGfm]}>{text}</Markdown>
    </div>
  )
}
