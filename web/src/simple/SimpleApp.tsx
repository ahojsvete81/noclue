import { Link, Route, Routes, useLocation } from 'react-router-dom'
import { ErrorBoundary } from '../components/ErrorBoundary'
import { Avatar, Icon } from '../components/ui'
import { BID_OWNER, usePersona } from '../persona'
import { SimpleStart } from './SimpleStart'
import { SimpleWorkspace } from './SimpleWorkspace'

export function SimpleApp() {
  const loc = useLocation()
  const { persona, setPersona, experts } = usePersona()
  const isDetail = loc.pathname !== '/simple' && loc.pathname !== '/simple/'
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
            {isDetail && (
              <Link to="/simple" className="text-[12.5px] text-muted hover:text-fg">
                ← All proposals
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
            <Route path=":projectId" element={<SimpleWorkspace />} />
          </Routes>
        </ErrorBoundary>
      </main>
    </div>
  )
}
