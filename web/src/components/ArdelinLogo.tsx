import { useId } from 'react'
import { cx } from '../lib'

const MARK = '348.87,19.54 304.51,97.04 363.79,67.32 391.27,106.23 367.05,57.04 318.04,85.76 360.04,42.38'

// Wordmark glyphs of the original ardelin-logo-full.svg, one entry per letter so they can animate in a stagger.
const LETTERS = [
  'M38.4,96.22l-21.43,71.61h13.64l4.44-14.61h26.42l4.51,14.61h13.64l-21.44-71.61h-19.78ZM38.81,140.85l9.34-31.52,9.49,31.52h-18.83Z',
  'M110.89,115.1c-1.59.11-3.13.39-4.63.83-1.49.44-2.87,1.05-4.14,1.83-1.66.97-3.05,2.21-4.19,3.7-.54.71-1.02,1.46-1.46,2.24v-8.48h-11.69v52.61h13.35v-26.89c0-2.01.28-3.82.83-5.43.55-1.61,1.36-3,2.44-4.19s2.39-2.13,3.95-2.85c1.56-.75,3.3-1.19,5.24-1.34,1.93-.15,3.63,0,5.09.46v-12.37c-1.59-.19-3.18-.23-4.77-.12Z',
  'M154.25,116.99c-3.28-2.11-7.23-3.18-11.89-3.18-5.03,0-9.42,1.2-13.15,3.61-3.74,2.4-6.63,5.69-8.7,9.87-2.06,4.17-3.09,8.94-3.09,14.3s1.01,9.99,3.04,14.18c2.03,4.19,4.86,7.5,8.5,9.94,3.64,2.44,7.88,3.65,12.71,3.65,5.23,0,9.6-1.22,13.11-3.65.39-.27.76-.55,1.12-.84v3.03h11.69v-71.66h-13.35v20.76ZM154.74,149.96c-.78,2.4-2.05,4.27-3.82,5.6-1.77,1.33-4.13,2-7.09,2s-5.2-.71-7.02-2.14c-1.82-1.43-3.17-3.35-4.04-5.77-.88-2.42-1.32-5.11-1.32-8.06s.45-5.59,1.36-8.01c.91-2.42,2.31-4.35,4.21-5.8,1.9-1.44,4.33-2.17,7.28-2.17,2.76,0,4.99.67,6.7,2,1.71,1.33,2.95,3.2,3.73,5.6.78,2.4,1.17,5.2,1.17,8.38s-.39,5.98-1.17,8.38Z',
  'M215.39,116.93c-3.87-2.6-8.56-3.9-14.08-3.9-5.2,0-9.79,1.18-13.79,3.53-3.99,2.36-7.13,5.66-9.4,9.91-2.27,4.25-3.41,9.26-3.41,15,0,5.26,1.16,9.93,3.48,14.01,2.32,4.08,5.54,7.28,9.65,9.6,4.11,2.32,8.86,3.48,14.25,3.48,5.07,0,9.74-1.33,14.01-3.99,4.27-2.66,7.4-6.4,9.38-11.2l-13.25-3.8c-.97,2.14-2.39,3.78-4.24,4.92-1.85,1.14-4.08,1.71-6.67,1.71-4.12,0-7.25-1.34-9.38-4.02-1.56-1.96-2.54-4.52-2.95-7.67h36.93c.55-6.37-.1-11.9-1.95-16.61-1.85-4.71-4.71-8.36-8.57-10.96ZM201.9,124.53c3.86,0,6.65,1.18,8.36,3.53,1.12,1.55,1.86,3.76,2.25,6.6h-23.16c.52-2.43,1.38-4.44,2.6-6.02,2.13-2.74,5.45-4.12,9.96-4.12Z',
  'M234.24 96.22h13.25v71.61h-13.25z',
  'M259.48 96.22h13.25v11.69h-13.25zM259.48 115.22h13.25v52.61h-13.25z',
  'M332.84,134.18c-.13-1.92-.5-4.04-1.12-6.36-.62-2.32-1.65-4.55-3.09-6.7-1.45-2.14-3.47-3.91-6.07-5.31-2.6-1.4-5.96-2.09-10.08-2.09-5.16,0-9.44,1.12-12.84,3.36-1.6,1.05-3,2.27-4.21,3.63v-5.43h-11.79v52.57s13.45,0,13.45,0v-26.65c0-3.28.37-5.91,1.1-7.89.73-1.98,1.66-3.48,2.8-4.51,1.14-1.02,2.35-1.71,3.65-2.07,1.3-.36,2.52-.54,3.65-.54,2.83,0,5.01.63,6.55,1.9s2.66,2.84,3.34,4.73c.68,1.88,1.09,3.76,1.22,5.63.13,1.87.19,3.4.19,4.6v24.8s13.45,0,13.45,0v-29.47c0-.88-.06-2.27-.19-4.19Z',
]

/**
 * Ardelin logo (inline SVG, artwork of ardelin-logo-full.svg).
 * "full" = spark + wordmark, "mark" = spark only. The wordmark follows the theme text colour.
 * Animation (ar-* classes in index.css): the spark pops in, the letters rise one by one,
 * then a soft glint sweeps over the spark every few seconds.
 */
export function ArdelinLogo({
  variant = 'full',
  animated = true,
  className,
}: {
  /** "inline" = full artwork, but the box hugs the wordmark only (spark overflows above) so it centres with adjacent text */
  variant?: 'full' | 'mark' | 'inline'
  animated?: boolean
  className?: string
}) {
  const id = useId().replace(/[^a-zA-Z0-9_-]/g, '')
  const g1 = `arg1${id}`
  const g2 = `arg2${id}`
  const g3 = `arg3${id}`
  const g4 = `arg4${id}`
  const g5 = `arg5${id}`
  const sheen = `arsh${id}`
  const clip = `arcl${id}`
  const full = variant !== 'mark'
  const viewBox = { full: '10 14 390 160', inline: '14 96 380 72', mark: '298 12 100 102' }[variant]

  return (
    <svg
      viewBox={viewBox}
      className={cx('ar-logo', animated && 'ar-anim', className)}
      role="img"
      aria-label="Ardelin"
    >
      <defs>
        <linearGradient id={g1} x1="304.51" y1="62.89" x2="391.27" y2="62.89" gradientUnits="userSpaceOnUse">
          <stop offset="0" stopColor="#febf10" />
          <stop offset=".28" stopColor="#fbbb10" />
          <stop offset=".53" stopColor="#f5b012" />
          <stop offset=".76" stopColor="#ea9f14" />
          <stop offset=".97" stopColor="#dc8618" />
          <stop offset="1" stopColor="#da8319" />
        </linearGradient>
        <linearGradient id={g2} x1="349.76" y1="58.29" x2="304.51" y2="58.29" gradientUnits="userSpaceOnUse">
          <stop offset="0" stopColor="#febf10" />
          <stop offset=".24" stopColor="#fab910" />
          <stop offset=".53" stopColor="#f1aa13" />
          <stop offset=".85" stopColor="#e29016" />
          <stop offset="1" stopColor="#da8319" />
        </linearGradient>
        <linearGradient id={g3} x1="391.27" y1="81.64" x2="365.35" y2="81.64" gradientUnits="userSpaceOnUse" href={`#${g2}`} />
        <linearGradient id={g4} x1="367.05" y1="72.66" x2="315.73" y2="72.66" gradientUnits="userSpaceOnUse" href={`#${g2}`} />
        <linearGradient id={g5} x1="360.04" y1="30.96" x2="348.87" y2="30.96" gradientUnits="userSpaceOnUse" href={`#${g2}`} />
        <linearGradient id={sheen} x1="0" y1="0" x2="1" y2="0">
          <stop offset="0" stopColor="#fff" stopOpacity="0" />
          <stop offset=".5" stopColor="#fff" stopOpacity=".75" />
          <stop offset="1" stopColor="#fff" stopOpacity="0" />
        </linearGradient>
        <clipPath id={clip}>
          <polygon points={MARK} />
        </clipPath>
      </defs>

      {full && (
        <g fill="currentColor" className="ar-word">
          {LETTERS.map((d, i) => (
            <path key={i} d={d} className="ar-letter" style={{ ['--i' as string]: i }} />
          ))}
        </g>
      )}

      <g className="ar-mark">
        <polygon fill={`url(#${g1})`} points={MARK} />
        <polygon fill={`url(#${g2})`} points="348.87 19.54 304.51 97.04 349.76 38.56 348.87 19.54" />
        <polygon fill={`url(#${g3})`} points="391.27 106.23 367.05 57.04 365.35 62.35 391.27 106.23" />
        <polygon fill={`url(#${g4})`} points="315.73 88.28 318.04 85.76 367.05 57.04 365.35 62.35 315.73 88.28" />
        <polygon fill={`url(#${g5})`} points="348.87 19.54 349.76 38.56 360.04 42.38 348.87 19.54" />
        {animated && (
          <g clipPath={`url(#${clip})`}>
            <polygon className="ar-sheen" fill={`url(#${sheen})`} points="292,10 316,10 304,112 280,112" />
          </g>
        )}
      </g>
    </svg>
  )
}
