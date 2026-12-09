import { useQueryClient } from '@tanstack/react-query'
import { createContext, useCallback, useContext, useEffect, useState, type FormEvent, type ReactNode } from 'react'
import { api, UNAUTHORIZED } from '../api/client'
import { ArdelinLogo } from './ArdelinLogo'
import { Spinner } from './ui'

type State = 'checking' | 'in' | 'out'
const AuthCtx = createContext<{ enabled: boolean; signOut: () => void }>({ enabled: false, signOut: () => {} })
export const useAuth = () => useContext(AuthCtx)

/** Shows the sign-in screen until the API accepts the shared access password (see Endpoints/AccessGate.cs). */
export function AuthGate({ children }: { children: ReactNode }) {
  const qc = useQueryClient()
  const [state, setState] = useState<State>('checking')
  const [enabled, setEnabled] = useState(false)

  useEffect(() => {
    api
      .authMe()
      .then((r) => {
        setEnabled(r.enabled)
        setState(r.authenticated ? 'in' : 'out')
      })
      .catch(() => setState('in')) // API down: let the app show its usual "cannot reach the API" errors
    const onUnauthorized = () => setState('out')
    window.addEventListener(UNAUTHORIZED, onUnauthorized)
    return () => window.removeEventListener(UNAUTHORIZED, onUnauthorized)
  }, [])

  const signOut = useCallback(() => {
    api.logout().finally(() => {
      qc.clear()
      setState('out')
    })
  }, [qc])

  if (state === 'checking')
    return (
      <div className="grid min-h-screen place-items-center text-faint">
        <Spinner className="size-6" />
      </div>
    )
  if (state === 'out')
    return (
      <SignIn
        onSignedIn={() => {
          qc.clear()
          setState('in')
        }}
      />
    )
  return <AuthCtx.Provider value={{ enabled, signOut }}>{children}</AuthCtx.Provider>
}

function SignIn({ onSignedIn }: { onSignedIn: () => void }) {
  const [password, setPassword] = useState('')
  const [show, setShow] = useState(false)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)

  async function submit(e: FormEvent) {
    e.preventDefault()
    if (!password || busy) return
    setBusy(true)
    setError(null)
    try {
      await api.login(password)
      onSignedIn()
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Sign-in failed.')
      setPassword('')
    } finally {
      setBusy(false)
    }
  }

  return (
    <div className="signin-bg relative grid min-h-screen place-items-center overflow-hidden px-4 py-10">
      <div aria-hidden className="signin-orb signin-orb-a" />
      <div aria-hidden className="signin-orb signin-orb-b" />

      <form
        onSubmit={submit}
        className="signin-card relative w-full max-w-[400px] overflow-hidden rounded-2xl border border-line bg-surface px-8 pb-6 pt-9 shadow-[0_24px_60px_-20px_rgba(15,23,42,0.35)]"
      >
        <div aria-hidden className="absolute inset-x-0 top-0 h-1 bg-gradient-to-r from-teal via-violet to-amber" />

        <div className="flex flex-col items-center text-center">
          <ArdelinLogo className="w-44" />
          <div className="mt-4 text-[22px] font-semibold tracking-[-0.02em]">
            Proposal <span className="text-amber">Manager</span>
          </div>
          <p className="mt-1 text-[13.5px] text-muted">AI and expert proposal workbench</p>
        </div>

        <label htmlFor="access-password" className="mt-8 block text-[13px] font-medium">
          Access password
        </label>
        <div className="relative mt-1.5">
          <input
            id="access-password"
            type={show ? 'text' : 'password'}
            autoFocus
            autoComplete="current-password"
            value={password}
            onChange={(e) => {
              setPassword(e.target.value)
              setError(null)
            }}
            aria-invalid={!!error}
            className={
              'h-11 w-full rounded-xl border bg-sunken px-3.5 pr-11 text-[14px] outline-none transition focus:bg-surface focus:ring-4 ' +
              (error ? 'border-red focus:ring-red/15' : 'border-line focus:border-teal focus:ring-teal/15')
            }
          />
          <button
            type="button"
            onClick={() => setShow((s) => !s)}
            aria-label={show ? 'Hide password' : 'Show password'}
            className="absolute inset-y-0 right-0 grid w-11 place-items-center text-faint transition hover:text-fg"
          >
            <EyeIcon off={show} />
          </button>
        </div>
        <div className="mt-1.5 min-h-[18px] text-[12.5px] text-red" role="alert">
          {error}
        </div>

        <button
          type="submit"
          disabled={!password || busy}
          className="mt-2 flex h-11 w-full cursor-pointer items-center justify-center gap-2 rounded-xl bg-teal text-[14.5px] font-semibold text-white shadow-card transition hover:bg-teal-strong active:scale-[0.99] disabled:cursor-not-allowed disabled:opacity-60 dark:text-[#06201c]"
        >
          {busy && <Spinner className="size-4" />}
          Sign in
        </button>

        <div className="mt-6 flex items-center justify-center gap-1.5 border-t border-line pt-4 text-[12.5px] text-faint">
          <svg viewBox="0 0 24 24" className="size-3.5" fill="none" stroke="currentColor" strokeWidth="1.8" strokeLinecap="round" aria-hidden>
            <rect x="5" y="11" width="14" height="9" rx="2" />
            <path d="M8 11V8a4 4 0 0 1 8 0v3" />
          </svg>
          Private preview. Ask the bid team for access.
        </div>
      </form>
    </div>
  )
}

function EyeIcon({ off }: { off: boolean }) {
  return (
    <svg viewBox="0 0 24 24" className="size-[18px]" fill="none" stroke="currentColor" strokeWidth="1.8" strokeLinecap="round" strokeLinejoin="round" aria-hidden>
      <path d="M2.5 12S6 5.5 12 5.5 21.5 12 21.5 12 18 18.5 12 18.5 2.5 12 2.5 12z" />
      <circle cx="12" cy="12" r="2.8" />
      {off && <path d="M4 4l16 16" />}
    </svg>
  )
}
