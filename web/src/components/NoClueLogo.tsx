import { useId } from 'react'
import { cx } from '../lib'

const NAVY = '#1d2b4c'
const LINE = '#2a2c3d'
const YELLOW = '#fcd02a'
const FONT = "Nunito, 'Arial Rounded MT Bold', 'Segoe UI', sans-serif"
const GLASS = 'M84 128C84 117 70 108 70 87a27 27 0 0 1 54 0c0 21-14 30-14 41z'
const ARM = 'M71.5 99c-4 9-3 19 4 22s12-2 14-6'

/**
 * Vector NoClue logo (thinking light bulb). Same artwork as public/noclue-logo.svg.
 * "full" = badge with the wordmark, "mark" = badge only (header, favicon sizes).
 * Animation classes (nc-*) live in index.css.
 */
export function NoClueLogo({
  variant = 'full',
  animated = true,
  className,
}: {
  variant?: 'full' | 'mark'
  animated?: boolean
  className?: string
}) {
  const id = useId().replace(/[^a-zA-Z0-9_-]/g, '')
  const bulb = `ncb${id}`
  const glow = `ncg${id}`
  const full = variant === 'full'

  return (
    <svg viewBox="0 0 200 200" className={cx(animated && 'nc-anim', className)} role="img" aria-label="NoClue">
      <defs>
        <radialGradient id={bulb} cx="40%" cy="32%" r="75%">
          <stop offset="0" stopColor="#ffe680" />
          <stop offset=".55" stopColor={YELLOW} />
          <stop offset="1" stopColor="#f2b200" />
        </radialGradient>
        <radialGradient id={glow}>
          <stop offset="0" stopColor="#ffe066" stopOpacity=".95" />
          <stop offset=".5" stopColor="#ffd23f" stopOpacity=".45" />
          <stop offset="1" stopColor="#ffd23f" stopOpacity="0" />
        </radialGradient>
      </defs>

      <circle cx="100" cy="100" r="90" fill="#f2f3f7" stroke={NAVY} strokeWidth={full ? 8 : 11} />

      <g transform={full ? 'translate(15.6 11.8) scale(.86)' : 'translate(8 8) scale(.94)'}>
        <circle className="nc-glow" cx="97" cy="87" r="46" fill={`url(#${glow})`} />
        <g className="nc-rays" fill="none" stroke="#f5b800" strokeWidth="3.4" strokeLinecap="round">
          <path d="M97 53v-8M73 63l-5.5-5.5M63 87h-8" />
        </g>

        <g className="nc-bulb">
          <path d={GLASS} fill={`url(#${bulb})`} />
          <path className="nc-shine" d={GLASS} fill="#fff4b0" fillOpacity=".7" />
          <path d={GLASS} fill="none" stroke={LINE} strokeWidth="2.6" strokeLinejoin="round" />
          <path d="M77 80a21 21 0 0 1 11-14" fill="none" stroke="#fff" strokeWidth="3.5" strokeLinecap="round" opacity=".85" />

          <g stroke={LINE} strokeWidth="2" strokeLinejoin="round">
            <rect x="82" y="127" width="30" height="6" rx="2.5" fill="#b9c0cc" />
            <rect x="84" y="133" width="26" height="6" rx="3" fill="#e1e5ec" />
            <rect x="84" y="139" width="26" height="6" rx="3" fill="#e1e5ec" />
            <rect x="86" y="145" width="22" height="5" rx="2.5" fill="#e1e5ec" />
            <path d="M91 150h12q-2 6-6 6t-6-6z" fill="#4b5470" />
          </g>

          <g fill="none" stroke={NAVY} strokeLinecap="round">
            <path d="M80 75q5-4 11-1.5M103 76.5q5-1.5 10 1" strokeWidth="2.2" />
            <path d="M77.5 86.5 71 84.5M116.5 86.5l6.5-2M95 87q2-2.5 4 0" strokeWidth="2.4" />
            <circle cx="86" cy="88" r="9" fill="#fff" fillOpacity=".6" strokeWidth="2.6" />
            <circle cx="108" cy="88" r="9" fill="#fff" fillOpacity=".6" strokeWidth="2.6" />
            <path d="M92 102.5q4-1.8 9 .6" strokeWidth="2.2" />
          </g>
          <g className="nc-look" fill={NAVY}>
            <circle className="nc-eye" cx="87" cy="89" r="2.9" />
            <circle className="nc-eye" cx="107" cy="89" r="2.9" />
          </g>

          <path d={ARM} fill="none" stroke={LINE} strokeWidth="7.6" strokeLinecap="round" />
          <path d={ARM} fill="none" stroke={YELLOW} strokeWidth="3.6" strokeLinecap="round" />
          <rect x="85" y="106" width="15" height="12" rx="5.5" fill={YELLOW} stroke={LINE} strokeWidth="2.2" />
          <path d="M88.5 110.5h7M88.5 114h6" stroke={LINE} strokeWidth="1.6" strokeLinecap="round" />
        </g>

        <g fill="#fff" stroke={NAVY} strokeWidth="2.4">
          <circle className="nc-dot1" cx="125" cy="69" r="2.3" />
          <circle className="nc-dot2" cx="132" cy="61" r="3.5" />
          <g className="nc-bubble">
            <circle cx="148" cy="48" r="15" strokeWidth="2.6" />
            <text className="nc-q" x="148" y="55.5" textAnchor="middle" fontFamily={FONT} fontSize="21" fontWeight="900" fill={NAVY} stroke="none">
              ?
            </text>
          </g>
        </g>
      </g>

      {full && (
        <text x="100" y="170" textAnchor="middle" fontFamily={FONT} fontSize="26" fontWeight="900" letterSpacing="-.5">
          <tspan fill={NAVY}>No</tspan>
          <tspan fill="#f5b800">Clue</tspan>
        </text>
      )}
    </svg>
  )
}
