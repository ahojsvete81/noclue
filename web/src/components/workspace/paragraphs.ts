// Port of the shared paragraph rule (src/NoClue.Api/Data/Paragraphs.cs, W1): the content is split on blank lines;
// heading lines (# … ######) end a paragraph and are NOT paragraphs, they become the `heading` of the paragraphs
// below; a table (lines starting with |) or a list (-, *, +, 1.) is one paragraph even when its rows / items are
// separated by blank lines; a fenced code block is one paragraph; a horizontal rule (---) separates like a blank line.
// `index` counts paragraphs only — it must line up with changes.current[] and expectation.paragraph from the API.
// Headings and rules are kept as their own segments so the page can still render the whole text.

export interface Para {
  kind: 'para'
  index: number
  heading: string | null
  text: string
  /** text | list | table | code */
  pkind: 'text' | 'list' | 'table' | 'code'
}
export type Segment = Para | { kind: 'heading'; text: string; title: string } | { kind: 'rule' }

const headingRx = /^\s{0,3}(#{1,6})\s+(.*?)\s*#*\s*$/
const listRx = /^\s{0,3}([-*+]|\d{1,3}[.)])\s+/
const ruleRx = /^\s{0,3}(-{3,}|\*{3,}|_{3,})\s*$/
const fenceRx = /^\s{0,3}(```|~~~)/

export function splitSegments(content: string | null | undefined): Segment[] {
  const out: Segment[] = []
  if (!content || !content.trim()) return out
  const lines = content.replace(/\r\n?/g, '\n').split('\n')
  let heading: string | null = null
  let block: string[] = []
  let inFence = false
  let mergeable = false // the last emitted paragraph is directly above (only blank lines between)
  let last: Para | null = null
  let index = 0

  const flush = () => {
    if (block.length === 0) return
    const text = block.join('\n').trimEnd()
    block = []
    if (!text.trim()) return
    const first = text.trimStart()
    const pkind: Para['pkind'] = fenceRx.test(first) ? 'code' : first.startsWith('|') ? 'table' : listRx.test(first) ? 'list' : 'text'
    if (mergeable && last && (pkind === 'list' || pkind === 'table') && last.pkind === pkind && last.heading === heading) {
      last.text = `${last.text}\n\n${text}`
    } else {
      last = { kind: 'para', index: index++, heading, text, pkind }
      out.push(last)
    }
    mergeable = true
  }

  for (const raw of lines) {
    const line = raw.trimEnd()
    if (inFence) {
      block.push(line)
      if (fenceRx.test(line)) {
        inFence = false
        flush()
      }
      continue
    }
    if (fenceRx.test(line)) {
      flush()
      block.push(line)
      inFence = true
      continue
    }
    const h = headingRx.exec(line)
    if (h) {
      flush()
      heading = (h[2] ?? '').trim()
      out.push({ kind: 'heading', text: line, title: heading })
      mergeable = false
      continue
    }
    if (!line.trim()) {
      flush()
      continue
    }
    if (ruleRx.test(line)) {
      flush()
      out.push({ kind: 'rule' })
      continue
    }
    // a table row directly under text (or text under a table) starts a new paragraph
    if (block.length > 0 && block[0]!.trimStart().startsWith('|') !== line.trimStart().startsWith('|')) flush()
    block.push(line)
  }
  flush()
  return out
}

export const paragraphsOf = (segments: Segment[]) => segments.filter((s): s is Para => s.kind === 'para')

/** "[TBD …]" markers the drafter leaves for missing facts. */
export const hasTbd = (text: string) => /\[\s*TBD\b/i.test(text)

/** Markdown heading hashes off, for diffs shown as running text. */
export const plain = (text: string) => text.replace(/^\s{0,3}#{1,6}\s+/gm, '')
