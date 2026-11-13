import { useQuery } from '@tanstack/react-query'
import { Link } from 'react-router-dom'
import { request } from '../api/client'
import { Card, Chip, Empty, ErrorBox, Skeleton } from '../components/ui'

/** One line per case of an eval run (GET /api/eval/runs, see docs/api.md "Evaluation loop"). */
type EvalCaseLine = {
  caseId: string
  status: string
  stage: string | null
  projectId: number | null
  truthPct: number | null
  contradicted: number | null
  unsourcedFigures: number | null
  flaggedFigures: number | null
  tbdLeft: number | null
  questions: number | null
  unknown: number | null
  judgePct: number | null
  outlinePct: number | null
  unrequestedOfSize: number | null
  traps: string | null
  readinessAfterAnalysis: number | null
  readinessFinal: number | null
  durationS: number | null
  llmCalls: number
  error: string | null
}
type EvalRunLine = { id: string; status: string; startedAt: string; finishedAt: string | null; model: string; rounds: number; cases: EvalCaseLine[] }

const v = (x: number | string | null | undefined, unit = '') => (x === null || x === undefined ? '–' : `${x}${unit}`)

/** Read-only list of evaluation runs and their scores. Runs are started through the API (POST /api/eval/runs). */
export default function Eval() {
  const q = useQuery({ queryKey: ['eval-runs'], queryFn: () => request<EvalRunLine[]>('GET', '/eval/runs'), refetchInterval: 15_000 })
  return (
    <div className="mx-auto max-w-[1280px]">
      <h1 className="mb-1 text-[26px] font-semibold tracking-[-0.02em]">Evaluation runs</h1>
      <p className="mb-5 text-muted">
        Cases with a hidden truth: outline → analysis → simulated expert answers → answer review → accepted patches → scores.
        Start a run with <code>POST /api/eval/runs</code>; the markdown summary is at <code>/api/eval/runs/&lt;id&gt;/summary</code>.
      </p>
      {q.isLoading && <Skeleton className="h-40" />}
      {q.error && <ErrorBox error={q.error} />}
      {q.data && q.data.length === 0 && <Empty title="No eval runs yet" />}
      <div className="space-y-4">
        {q.data?.map((r) => (
          <Card key={r.id} className="overflow-x-auto p-4">
            <div className="mb-3 flex flex-wrap items-center gap-3">
              <span className="font-semibold">Run {r.id}</span>
              <Chip tone={r.status === 'done' ? 'teal' : r.status === 'failed' ? 'red' : 'amber'} pulse={r.status === 'running'}>
                {r.status}
              </Chip>
              <span className="text-muted text-sm">
                {r.model} · {r.rounds} answer round(s) · <a className="text-violet underline" href={`/api/eval/runs/${r.id}/summary`}>summary</a>
              </span>
            </div>
            <table className="w-full text-left text-sm">
              <thead className="text-muted">
                <tr>
                  {['Case', 'Status', 'Truth', 'Contradicted', 'Unsourced fig.', 'Flagged fig.', '[TBD] left', 'Questions (unknown)', 'Judge', 'Outline', 'Unrequested', 'Traps', 'Readiness', 'LLM calls'].map((h) => (
                    <th key={h} className="pb-2 pr-3 font-medium">{h}</th>
                  ))}
                </tr>
              </thead>
              <tbody>
                {r.cases.map((c) => (
                  <tr key={c.caseId} className="border-t border-line">
                    <td className="py-2 pr-3 font-medium">
                      {c.projectId ? <Link className="text-violet underline" to={`/projects/${c.projectId}`}>{c.caseId}</Link> : c.caseId}
                    </td>
                    <td className="py-2 pr-3">{c.status === 'running' ? c.stage ?? 'running' : c.error ? `${c.status}: ${c.error}` : c.status}</td>
                    <td className="py-2 pr-3">{v(c.truthPct, ' %')}</td>
                    <td className="py-2 pr-3">{v(c.contradicted)}</td>
                    <td className="py-2 pr-3">{v(c.unsourcedFigures)}</td>
                    <td className="py-2 pr-3">{v(c.flaggedFigures)}</td>
                    <td className="py-2 pr-3">{v(c.tbdLeft)}</td>
                    <td className="py-2 pr-3">{c.questions === null ? '–' : `${c.questions} (${c.unknown ?? 0})`}</td>
                    <td className="py-2 pr-3">{v(c.judgePct, ' %')}</td>
                    <td className="py-2 pr-3">{v(c.outlinePct, ' %')}</td>
                    <td className="py-2 pr-3">{v(c.unrequestedOfSize)}</td>
                    <td className="py-2 pr-3">{v(c.traps)}</td>
                    <td className="py-2 pr-3">{c.readinessFinal === null ? '–' : `${c.readinessAfterAnalysis ?? '–'} → ${c.readinessFinal} %`}</td>
                    <td className="py-2 pr-3">{c.llmCalls}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </Card>
        ))}
      </div>
    </div>
  )
}
