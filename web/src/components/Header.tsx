import { NavLink } from 'react-router-dom'
import { cx } from '../lib'
import { BID_OWNER, usePersona } from '../persona'
import { Avatar, Icon } from './ui'

function Logo() {
  return (
    <svg viewBox="0 0 32 32" className="size-7" aria-hidden>
      <rect width="32" height="32" rx="8" className="fill-ink" />
      <rect x="7" y="9" width="18" height="3" rx="1.5" fill="var(--teal)" />
      <rect x="7" y="14.5" width="12" height="3" rx="1.5" fill="var(--violet)" />
      <rect x="7" y="20" width="7" height="3" rx="1.5" fill="var(--amber)" />
    </svg>
  )
}

const nav = [
  { to: '/', label: 'Projects', icon: 'grid', end: true },
  { to: '/tasks', label: 'My tasks', icon: 'tasks' },
  { to: '/knowledge', label: 'Knowledge', icon: 'book' },
]

export function Header() {
  const { persona, setPersona, experts } = usePersona()
  const value = persona.expertId ? String(persona.expertId) : 'owner'

  return (
    <header className="sticky top-0 z-30 border-b border-line bg-surface/85 backdrop-blur-md">
      <div className="mx-auto flex h-14 max-w-[1440px] items-center gap-3 sm:gap-6 px-4 sm:px-6">
        <NavLink to="/" className="flex items-center gap-2.5">
          <Logo />
          <span className="text-[17px] font-semibold tracking-[-0.02em]">
            No<span className="text-violet">Clue</span>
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
        </div>
      </div>
    </header>
  )
}
