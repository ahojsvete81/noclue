import { Link, Route, Routes, useLocation } from 'react-router-dom'
import { ErrorBoundary } from '../components/ErrorBoundary'
import { Avatar, Icon } from '../components/ui'
import { BID_OWNER, usePersona } from '../persona'
import { useQuery } from '@tanstack/react-query'
import { kbApi } from '../api/knowledge'
import { cx } from '../lib'
import { SimpleKnowledge } from './SimpleKnowledge'
import { SimpleKnowledgeReview } from './SimpleKnowledgeReview'
import { SimpleStart } from './SimpleStart'
import { SimpleWorkspace } from './SimpleWorkspace'

export function SimpleApp() {
  const loc = useLocation()
  const { persona, setPersona, experts } = usePersona()
  const path = loc.pathname.replace(/\/+$/, '')
  const inKnowledge = path === '/simple/knowledge' || path.startsWith('/simple/knowledge/')
  // a detail page (one proposal, one uploaded document) links back to its list
  const back = inKnowledge
    ? path === '/simple/knowledge' ? null : { to: '/simple/knowledge', label: '← Knowledge base' }
    : path === '/simple' ? null : { to: '/simple', label: '← All proposals' }
  // how many AI suggestions wait for a person; shown on the Knowledge base tab
  const overviewQ = useQuery({ queryKey: ['kb-overview'], queryFn: kbApi.overview, staleTime: 30_000 })
  const toReview = overviewQ.data?.toReview ?? 0
  const tabs = [
    { to: '/simple', label: 'Proposals', active: !inKnowledge, badge: 0 },
    { to: '/simple/knowledge', label: 'Knowledge base', active: inKnowledge, badge: toReview },
  ]
  const value = persona.expertId ? String(persona.expertId) : 'owner'

  return (
    <div className="min-h-screen bg-bg text-fg">
      <header className="sticky top-0 z-30 border-b border-line bg-surface/90 backdrop-blur-md">
        <div className="mx-auto flex h-13 max-w-[1440px] items-center justify-between gap-4 px-4 sm:px-6">
          <div className="flex items-center gap-3">
            <Link to="/simple" className="flex items-center gap-2 text-[15px] font-semibold tracking-[-0.01em] text-fg">
              <span className="inline-block size-2.5 rounded-full bg-yellow-400 ring-2 ring-yellow-500/40" />
              <span>Proposal Studio</span>
              <span className="rounded-full bg-sunken px-2 py-0.5 text-[11px] font-medium text-muted">Simple</span>
            </Link>
            <nav className="flex items-center gap-1" aria-label="Simple mode">
              {tabs.map((t) => (
                <Link
                  key={t.to}
                  to={t.to}
                  aria-current={t.active ? 'page' : undefined}
                  className={cx(
                    'flex items-center gap-1.5 rounded-lg px-2.5 py-1 text-[13px] font-medium transition',
                    t.active ? 'bg-sunken text-fg' : 'text-muted hover:bg-sunken/60 hover:text-fg',
                  )}
                >
                  {t.label}
                  {t.badge > 0 && (
                    <span className="rounded-full bg-amber-soft px-1.5 text-[11px] font-semibold text-amber" title={`${t.badge} suggestions to review`}>
                      {t.badge}
                    </span>
                  )}
                </Link>
              ))}
            </nav>
            {back && (
              <Link to={back.to} className="hidden text-[12.5px] text-muted hover:text-fg sm:inline">
                {back.label}
              </Link>
            )}
          </div>

          <div className="flex items-center gap-3">
            <label className="relative flex h-8 items-center gap-2 rounded-full border border-line bg-surface py-0.5 pl-1 pr-7 text-[12.5px] shadow-card transition hover:border-line-strong">
              <Avatar name={persona.name} tone={persona.expertId ? 'teal' : 'amber'} />
              <span className="hidden max-w-[150px] truncate font-medium sm:inline">{persona.name}</span>
              <Icon name="chevron" className="pointer-events-none absolute right-2 size-3 rotate-90 text-faint" />
              <select
                aria-label="Acting as"
                className="absolute inset-0 cursor-pointer opacity-0"
                value={value}
                onChange={(e) => {
                  if (e.target.value === 'owner') setPersona({ name: BID_OWNER, expertId: null })
                  else {
                    const ex = experts.find((x) => String(x.id) === e.target.value)
                    if (ex) setPersona({ name: ex.name, expertId: ex.id })
                  }
                }}
              >
                <option value="owner">{BID_OWNER} (project owner)</option>
                <optgroup label="Experts">
                  {experts.map((e) => (
                    <option key={e.id} value={e.id}>
                      {e.name} — {e.roleTitle || e.role}
                    </option>
                  ))}
                </optgroup>
              </select>
            </label>

            <Link
              to="/"
              className="rounded-lg border border-line px-2.5 py-1 text-[12px] font-medium text-muted transition hover:bg-sunken hover:text-fg"
            >
              Full app
            </Link>
          </div>
        </div>
      </header>

      <main className="mx-auto max-w-[1440px] px-4 pb-16 pt-5 sm:px-6">
        <ErrorBoundary resetKey={loc.pathname}>
          <Routes>
            <Route index element={<SimpleStart />} />
            <Route path="knowledge" element={<SimpleKnowledge />} />
            <Route path="knowledge/:sourceId" element={<SimpleKnowledgeReview />} />
            <Route path=":projectId" element={<SimpleWorkspace />} />
          </Routes>
        </ErrorBoundary>
      </main>
    </div>
  )
}
