// DEV ONLY: contract-shaped sample data for the section workspace (?fixture=1 under `vite dev`), so every panel can be
// seen and screenshotted before the W1/W2/W3 backends exist. All names and figures are fictional (demo RFP style).

import type { Expert, FileSummary, SectionDetail } from '../../api/types'
import { GatesBlockedError, type ChangesView, type ExpectationsView, type SectionReviewView } from '../../api/workspace'
import type { WorkspaceSource } from './source'

const ago = (min: number) => new Date(Date.now() - min * 60_000).toISOString()

const experts: Expert[] = [
  { id: 9001, name: 'Alex Morgan', role: 'solution_architect', roleTitle: 'Solution architect', team: 'Delivery', location: 'Remote', email: 'alex@example.test', languages: ['en'], skills: [], allocationPct: 60, availableFrom: null, bio: '' },
  { id: 9002, name: 'Dana Reed', role: 'operations', roleTitle: 'Operations lead', team: 'Operations', location: 'Remote', email: 'dana@example.test', languages: ['en'], skills: [], allocationPct: 85, availableFrom: null, bio: '' },
  { id: 9003, name: 'Sam Patel', role: 'pricing', roleTitle: 'Commercial manager', team: 'Sales', location: 'Remote', email: 'sam@example.test', languages: ['en'], skills: [], allocationPct: 40, availableFrom: null, bio: '' },
]
export const fixtureExperts = experts

const content = `## 4.1 Target architecture

The portal runs on a managed cloud application platform behind a web application firewall. An API layer connects the library management system and the city's identity provider.

## 4.2 Integration

Catalogue, loans and reservations are read through the library system's REST API; nightly batch exports stay as a fallback.

- Single sign-on through the city identity provider (OIDC)
- Fees paid through the city payment gateway
- Event calendar fed from the existing CMS

## 4.3 Security

The solution follows ISO/IEC 27001 controls. Personal data stays in an EU region and is encrypted at rest and in transit.

## 4.4 Availability and operations

Service hours are 07–20 CET on all days with an availability of 99.5 %, measured monthly at the API gateway.

## 4.5 High availability

Both zones run active–passive; failover is tested quarterly and takes under 15 minutes.

## 4.6 Hosting price

Monthly hosting is [TBD: EUR / month] — see the price sheet.`

const LAST_VISIT = ago(17 * 60 + 20)

function makeDetail(id: number): SectionDetail {
  return {
    section: {
      id,
      projectId: 9000,
      configKey: 'solution',
      number: '4',
      order: 4,
      title: 'Proposed solution',
      fillMode: 'contributed',
      ownerExpertId: 9001,
      ownerReason: 'Solution architect with portal references',
      backupExpertIds: [9002],
      status: 'needs_expert',
      readinessPct: 64,
      items: [
        { key: 'arch', text: 'Target architecture', weight: 3, state: 'approved', note: null, sources: [] },
        { key: 'integ', text: 'Integration with the library system', weight: 2, state: 'sourced', note: null, sources: [] },
        { key: 'sla', text: 'Availability and service hours', weight: 2, state: 'drafted', note: 'From the operations lead', sources: [] },
        { key: 'ha', text: 'High availability', weight: 2, state: 'drafted', note: null, sources: [] },
        { key: 'price', text: 'Hosting price', weight: 2, state: 'missing', note: 'Needs the 2026 price sheet', sources: [] },
        { key: 'a11y', text: 'Accessibility (WCAG 2.1 AA)', weight: 1, state: 'missing', note: null, sources: [] },
      ],
      content,
      questions: [
        {
          id: 'q-ha', text: 'Which reference proves high availability?', itemKey: 'ha', status: 'open', answer: null, assigneeExpertId: 9001,
          kind: 'choice', options: ['University library 2023', 'Regional library network 2024'], suggestion: 'Regional library network 2024',
          suggestionSource: { kind: 'kb_project', ref: 'Regional library network 2024', quote: null }, unit: null, points: 18,
        },
        {
          id: 'q-sla', text: 'Availability we commit to in service hours?', itemKey: 'sla', status: 'open', answer: null, assigneeExpertId: 9002,
          kind: 'confirm', options: [], suggestion: '99.5 %', suggestionSource: { kind: 'kb_project', ref: 'Regional library network 2024', quote: 'availability 99.5 % in service hours' }, unit: null, points: 12,
        },
        {
          id: 'q-price', text: 'Hosting price sheet 2026', itemKey: 'price', status: 'open', answer: null, assigneeExpertId: 9003,
          kind: 'upload', options: [], suggestion: null, suggestionSource: null, unit: null, points: 10,
        },
        {
          id: 'q-a11y', text: 'Effort for the accessibility audit', itemKey: 'a11y', status: 'open', answer: null, assigneeExpertId: 9001,
          kind: 'number', options: [], suggestion: '6', suggestionSource: { kind: 'kb_document', ref: 'Accessibility audit method', quote: null }, unit: 'MD', points: 6,
        },
        {
          id: 'q-dc', text: 'Any constraint on the data centre location beyond “EU region”?', itemKey: null, status: 'open', answer: null, assigneeExpertId: 9001,
          kind: 'text', points: 3,
        },
        {
          id: 'q-hours', text: 'Which service hours do we offer?', itemKey: 'sla', status: 'answered', answer: '07–20 CET, all days', assigneeExpertId: 9002,
          answeredBy: 'Dana Reed', answeredAt: ago(15 * 60), agentVerdict: 'used', agentNote: 'Put the service hours into 4.4', patchId: 7001,
        },
      ],
      version: 6,
      updatedAt: ago(40),
      agentState: 'idle',
      agentNote: null,
      included: true,
    },
    config: {
      key: 'solution', number: '4', order: 4, title: 'Proposed solution', content: 'Architecture, integration, security, operations', sourceInProcess: '', filledBy: 'Solution architect',
      fillMode: 'contributed', ownerRole: 'solution_architect', requiredSkills: [], knowledgeTags: [], checklist: [], dependsOn: [],
    },
    owner: experts[0]!,
    backups: [experts[1]!],
    patches: [
      {
        id: 7002, sectionId: id, baseVersion: 6, summary: 'Two style fixes in 4.2 and 4.3 (shorter sentences, active voice)', newContent: content.replace('stay as a fallback', 'remain the fallback'),
        itemUpdates: [], status: 'proposed', createdAt: ago(35), decidedBy: null, decidedAt: null, origin: 'assistant', questionIds: [],
      },
    ],
    messages: [],
    materials: [],
  }
}

function makeExpectations(id: number): ExpectationsView {
  return {
    sectionId: id,
    expectations: [
      { key: 'crit:C1', text: 'Architecture C1', origin: 'criterion', ref: 'C1', points: 22, state: 'done', evidence: [{ kind: 'rfp', ref: 'RFP 5.1', quote: null }], paragraph: 0, action: null, questionId: null, itemKey: 'arch' },
      { key: 'ha', text: 'High availability', origin: 'playbook', ref: null, points: 18, state: 'partial', evidence: [], paragraph: 5, action: 'answer', questionId: 'q-ha', itemKey: 'ha' },
      { key: 'rfp-3', text: 'SLA 99.5 % in service hours', origin: 'client', ref: 'RFP 6.2', points: 12, state: 'partial', evidence: [], paragraph: 4, action: 'answer', questionId: 'q-sla', itemKey: 'sla' },
      { key: 'req:REQ-17', text: 'REQ-17 MUST · WCAG 2.1 AA', origin: 'requirement', ref: 'REQ-17', points: 12, state: 'missing', evidence: [], paragraph: null, action: 'answer', questionId: 'q-a11y', itemKey: 'a11y' },
      { key: 'integ', text: 'Library system integration', origin: 'playbook', ref: null, points: 10, state: 'done', evidence: [], paragraph: 1, action: null, questionId: null, itemKey: 'integ' },
      { key: 'crit:C3', text: 'Security ISO 27001', origin: 'criterion', ref: 'C3', points: 10, state: 'done', evidence: [], paragraph: 3, action: null, questionId: null, itemKey: null },
      { key: 'price', text: 'Hosting price', origin: 'playbook', ref: null, points: 10, state: 'missing', evidence: [], paragraph: 6, action: 'upload', questionId: 'q-price', itemKey: 'price' },
      { key: 'instr', text: 'Bilingual UI (bid manager)', origin: 'instruction', ref: null, points: 6, state: 'decision', evidence: [], paragraph: null, action: 'decide', questionId: null, itemKey: null },
    ],
    gates: [
      { key: 'must', label: 'MUST answered', ok: false, value: '38 / 41', blocking: true },
      { key: 'figures', label: 'Figures without a source', ok: false, value: '1', blocking: true },
      { key: 'tbd', label: 'TBD markers', ok: false, value: '1', blocking: false },
      { key: 'length', label: 'Length', ok: true, value: '4.1 / 5 p.', blocking: false },
      { key: 'decisions', label: 'Decision for the bid manager', ok: false, value: '1', blocking: false },
    ],
    criteria: [
      { id: 'C1', text: 'Technical solution', weightPct: 30, aiScore: 4, aiRationale: 'Clear target architecture tied to the client systems.', aiLosingPoints: ['No sizing for peak loads at semester start'], expertScore: null, expertComment: null },
      { id: 'C2', text: 'Integration', weightPct: 15, aiScore: 3, aiRationale: 'REST and batch fallback named, no error handling.', aiLosingPoints: ['No retry / reconciliation story'], expertScore: null, expertComment: null },
      { id: 'C3', text: 'Security', weightPct: 10, aiScore: 4, aiRationale: null, aiLosingPoints: [], expertScore: null, expertComment: null },
      { id: 'C4', text: 'Operations & SLA', weightPct: 10, aiScore: 2, aiRationale: 'Availability stated, but no support model or reaction times.', aiLosingPoints: ['No reaction times per priority', 'Hosting price open'], expertScore: null, expertComment: null },
    ],
  }
}

function makeChanges(): ChangesView {
  const old = ago(3 * 24 * 60)
  return {
    since: LAST_VISIT,
    until: new Date().toISOString(),
    ai: { changes: 3, summary: ['1 new paragraph (high availability)', '1 figure sent back for a source', '2 style fixes proposed'] },
    people: { changes: 2, summary: ['Dana answered 1 question', 'Alex approved 4.1'] },
    timeline: [
      { at: ago(55), actorKind: 'ai', actor: 'AI', kind: 'revision', what: 'Added 4.5 High availability', why: 'critique: no HA story for criterion C1 (30 %)', revisionId: 6 },
      { at: ago(54), actorKind: 'ai', actor: 'AI', kind: 'check', what: 'Sent “EUR 1,180 / month” back — no source', why: 'figure check: not in the RFP, materials or knowledge base', revisionId: null },
      { at: ago(15 * 60 - 1), actorKind: 'ai', actor: 'AI', kind: 'revision', what: 'Put the service hours and SLA into 4.4', why: 'Dana’s answer, checked against the 2024 reference', revisionId: 5 },
      { at: ago(15 * 60), actorKind: 'person', actor: 'Dana Reed', kind: 'answer', what: 'Answered: service hours 07–20 CET, all days', why: 'question from AI: “Which service hours do we offer?”', revisionId: null },
      { at: ago(17 * 60), actorKind: 'person', actor: 'Alex Morgan', kind: 'approval', what: 'Approved 4.1 Target architecture', why: 'matches the client’s cloud strategy', revisionId: null },
    ],
    paragraphs: [
      {
        index: 4, heading: '4.4 Availability and operations', kind: 'changed',
        before: 'Service hours are [TBD] with an availability of [TBD], measured monthly at the API gateway.',
        after: 'Service hours are 07–20 CET on all days with an availability of 99.5 %, measured monthly at the API gateway.',
        actorKind: 'person', actor: 'Dana Reed', why: 'from Dana’s answer', revisionId: 5,
      },
      {
        index: 5, heading: '4.5 High availability', kind: 'added', before: null, after: 'Both zones run active–passive; failover is tested quarterly and takes under 15 minutes.',
        actorKind: 'ai', actor: 'AI', why: 'critique: no HA story for C1', revisionId: 6,
      },
      // removed paragraphs carry their index in the OLD content
      { index: 5, heading: '4.4 Availability and operations', kind: 'removed', before: 'Support runs on a best-effort basis.', after: null, actorKind: 'ai', actor: 'AI', why: 'contradicted the SLA answer', revisionId: 5 },
    ],
    current: [
      ...[1, 2, 3, 6].map((index) => ({ index, heading: null, actorKind: 'ai' as const, actor: 'AI', at: old, why: 'first draft', revisionId: 1 })),
      { index: 0, heading: '4.1 Target architecture', actorKind: 'person' as const, actor: 'Alex Morgan', at: ago(2 * 24 * 60), why: 'named the client systems', revisionId: 3 },
      { index: 4, heading: '4.4 Availability and operations', actorKind: 'person' as const, actor: 'Dana Reed', at: ago(15 * 60 - 1), why: 'from Dana’s answer', revisionId: 5 },
      { index: 5, heading: '4.5 High availability', actorKind: 'ai' as const, actor: 'AI', at: ago(55), why: 'critique: no HA story for C1', revisionId: 6 },
    ],
    scoreTrend: [
      { at: ago(3 * 24 * 60), score: 52 },
      { at: ago(2 * 24 * 60), score: 58 },
      { at: ago(15 * 60), score: 64 },
      { at: ago(55), score: 72 },
    ],
  }
}

/** In-memory source: answering, scoring and approving change the sample state so the flows can be clicked through. */
export function createFixtureSource(id: number): WorkspaceSource {
  const detail = makeDetail(id)
  const exp = makeExpectations(id)
  let review: SectionReviewView | null = { sectionId: id, author: 'Alex Morgan', scores: [{ criterionId: 'C1', score: 3, comment: null }], verdict: null, comment: null, overriddenGates: [], updatedAt: ago(60) }
  const delay = <T>(v: T) => new Promise<T>((r) => setTimeout(() => r(structuredClone(v)), 120))

  return {
    fixture: true,
    section: () => delay(detail),
    project: () => delay({ name: 'Demo RFP — City library services portal', deadline: new Date(Date.now() + 4 * 86400_000).toISOString().slice(0, 10) }),
    expectations: () => delay(exp),
    review: () => delay(review),
    putReview: async (_id, req) => {
      const scores = [...(review?.scores ?? [])]
      for (const s of req.scores ?? []) {
        const i = scores.findIndex((x) => x.criterionId === s.criterionId)
        if (s.score == null) {
          if (i >= 0) scores.splice(i, 1)
          continue
        }
        const v = { criterionId: s.criterionId, score: s.score, comment: s.comment ?? null }
        if (i >= 0) scores[i] = v
        else scores.push(v)
      }
      if (req.verdict === 'approve') {
        const failing = exp.gates.filter((g) => g.blocking && !g.ok)
        if (failing.length && !(req.override && req.comment?.trim())) {
          await delay(null)
          throw new GatesBlockedError('Blocking gates are not met.', failing)
        }
        detail.section.status = 'approved'
      }
      if (req.verdict === 'return') detail.section.status = 'needs_expert'
      review = {
        sectionId: id,
        author: req.author,
        scores,
        verdict: req.verdict ?? review?.verdict ?? null,
        comment: req.comment ?? review?.comment ?? null,
        overriddenGates: req.override ? exp.gates.filter((g) => g.blocking && !g.ok).map((g) => g.key) : (review?.overriddenGates ?? []),
        updatedAt: new Date().toISOString(),
      }
      return delay(review)
    },
    visit: () => delay({ previousVisitAt: LAST_VISIT }),
    changes: () => delay(makeChanges()),
    answer: async (_id, qid, answer, author) => {
      const q = detail.section.questions.find((x) => x.id === qid)
      if (q) Object.assign(q, { status: 'answered', answer, answeredBy: author, answeredAt: new Date().toISOString(), agentVerdict: 'pending' })
      return delay(detail.section)
    },
    upload: async (_id, file, author) => {
      const f: FileSummary = { id: Date.now(), projectId: 9000, sectionId: id, kind: 'material', fileName: file.name, contentType: file.type, sizeBytes: file.size, pageCount: 0, textLength: 0, uploadedBy: author, createdAt: new Date().toISOString() }
      detail.materials.push(f)
      return delay(f)
    },
    approveLegacy: async () => {
      detail.section.status = 'approved'
      return delay(detail.section)
    },
    // W5 / W6 are not in the fixture: the text renders without annotations and the AI score / improve are hidden
    annotations: () => delay(null),
    score: () => delay(null),
    rescore: async () => {
      throw new Error('Not in the dev fixture.')
    },
    improveRounds: () => delay([]),
    improve: async () => {
      throw new Error('Not in the dev fixture.')
    },
  }
}
