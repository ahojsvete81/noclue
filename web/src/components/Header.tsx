import { NavLink } from 'react-router-dom'
import { cx } from '../lib'
import { BID_OWNER, usePersona } from '../persona'
import { ArdelinLogo } from './ArdelinLogo'
import { useAuth } from './AuthGate'
import { Avatar, Icon } from './ui'

const nav = [
  { to: '/', label: 'Projects', icon: 'grid', end: true },
  { to: '/tasks', label: 'My tasks', icon: 'tasks' },
  { to: '/knowledge', label: 'Knowledge', icon: 'book' },
  { to: '/simple', label: 'Simple UI', icon: 'sparkle' },
]

export function Header() {
  const { persona, setPersona, experts } = usePersona()
  const auth = useAuth()
  const value = persona.expertId ? String(persona.expertId) : 'owner'

  return (
    <header className="sticky top-0 z-30 border-b border-line bg-surface/85 backdrop-blur-md">
      <div className="mx-auto flex h-14 max-w-[1440px] items-center gap-3 sm:gap-6 px-4 sm:px-6">
        <NavLink to="/" className="flex items-center gap-4" aria-label="Proposal Manager by Ardelin">
          <ArdelinLogo variant="inline" className="h-[15px] w-auto" />
          <span className="hidden border-l border-line pl-4 whitespace-nowrap text-[17px] leading-5 font-semibold tracking-[-0.02em] sm:inline">
            Proposal <span className="text-amber">Manager</span>
          </span>
        </NavLink>

        <nav className="flex items-center gap-1">
          {nav.map((n) => (
            <NavLink
              key={n.to}
              to={n.to}
              end={n.end}
              className={({ isActive }) =>
                cx(
                  'inline-flex h-8 items-center gap-1.5 rounded-lg px-2.5 text-[13.5px] font-medium transition',
                  isActive ? 'bg-sunken text-fg' : 'text-muted hover:bg-sunken/70 hover:text-fg',
                )
              }
            >
              <Icon name={n.icon} className="size-4 opacity-70" />
              <span className="hidden sm:inline">{n.label}</span>
            </NavLink>
          ))}
        </nav>

        <div className="ml-auto flex items-center gap-2">
          <span className="hidden text-xs text-faint md:inline">Acting as</span>
          <label className="relative flex h-9 items-center gap-2 rounded-full border border-line bg-surface py-1 pl-1 pr-8 shadow-card transition hover:border-line-strong">
            <Avatar name={persona.name} tone={persona.expertId ? 'teal' : 'amber'} />
            <span className="hidden max-w-[160px] truncate text-[13px] font-medium sm:inline">{persona.name}</span>
            <Icon name="chevron" className="pointer-events-none absolute right-2.5 size-3.5 rotate-90 text-faint" />
            <select
              aria-label="Persona"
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
              {persona.expertId && !experts.some((e) => e.id === persona.expertId) && (
                <option value={String(persona.expertId)}>{persona.name}</option>
              )}
              <optgroup label="Experts">
                {experts.map((e) => (
                  <option key={e.id} value={e.id}>
                    {e.name} — {e.roleTitle || e.role}
                  </option>
                ))}
              </optgroup>
            </select>
          </label>
          {auth.enabled && (
            <button
              type="button"
              onClick={auth.signOut}
              title="Sign out"
              aria-label="Sign out"
              className="grid size-9 cursor-pointer place-items-center rounded-full text-faint transition hover:bg-sunken hover:text-fg"
            >
              <Icon name="logout" />
            </button>
          )}
        </div>
      </div>
    </header>
  )
}
