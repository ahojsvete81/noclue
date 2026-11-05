import { useQuery } from '@tanstack/react-query'
import { createContext, useCallback, useContext, useMemo, useState, type ReactNode } from 'react'
import { api } from './api/client'
import type { Expert } from './api/types'

export const BID_OWNER = 'Bid owner'
const STORAGE_KEY = 'noclue.persona'

export interface Persona {
  name: string
  expertId: number | null
}

interface PersonaCtx {
  persona: Persona
  setPersona: (p: Persona) => void
  experts: Expert[]
  expertsLoading: boolean
  expertById: (id: number | null | undefined) => Expert | undefined
}

const Ctx = createContext<PersonaCtx | null>(null)

function load(): Persona {
  try {
    const raw = localStorage.getItem(STORAGE_KEY)
    if (raw) {
      const p = JSON.parse(raw) as Persona
      if (p && typeof p.name === 'string') return { name: p.name, expertId: p.expertId ?? null }
    }
  } catch {
    /* storage blocked */
  }
  return { name: BID_OWNER, expertId: null }
}

export function PersonaProvider({ children }: { children: ReactNode }) {
  const [persona, setState] = useState<Persona>(load)
  const expertsQ = useQuery({ queryKey: ['experts'], queryFn: api.experts, staleTime: 60_000 })
  const experts = useMemo(() => expertsQ.data ?? [], [expertsQ.data])

  const setPersona = useCallback((p: Persona) => {
    setState(p)
    try {
      localStorage.setItem(STORAGE_KEY, JSON.stringify(p))
    } catch {
      /* storage blocked */
    }
  }, [])

  const expertById = useCallback(
    (id: number | null | undefined) => (id == null ? undefined : experts.find((e) => e.id === id)),
    [experts],
  )

  // A persona saved in the browser can point at an expert that no longer exists (after a DB reset).
  const stale = persona.expertId != null && expertsQ.isSuccess && !experts.some((e) => e.id === persona.expertId)
  const effective = useMemo<Persona>(() => (stale ? { name: BID_OWNER, expertId: null } : persona), [stale, persona])

  const value = useMemo(
    () => ({ persona: effective, setPersona, experts, expertsLoading: expertsQ.isLoading, expertById }),
    [effective, setPersona, experts, expertsQ.isLoading, expertById],
  )
  return <Ctx.Provider value={value}>{children}</Ctx.Provider>
}

export function usePersona() {
  const c = useContext(Ctx)
  if (!c) throw new Error('usePersona outside PersonaProvider')
  return c
}
