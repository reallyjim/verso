import { Link } from 'react-router'

export interface ShareBar {
  key: string
  label: string
  /** The figure the bar's length shows. */
  value: number
  /** Printed beside the label, e.g. "12 copies · 40%". */
  detail: string
  to: string
}

/**
 * A list of links with a bar behind each one, like a bar chart that is also its own legend. Every row says
 * its number in words, so colour and length are never the only carrier of meaning, and each row is a real
 * link (keyboard, middle-click, screen reader). The bar is a decoration: `aria-hidden`.
 */
export function ShareBars({ bars, label }: { bars: ShareBar[]; label: string }) {
  const max = Math.max(...bars.map((bar) => bar.value), 1)
  return (
    <ul aria-label={label} className="flex flex-col gap-1">
      {bars.map((bar) => (
        <li key={bar.key}>
          <Link
            to={bar.to}
            className="relative flex items-center justify-between gap-3 rounded-md px-2 py-1.5 hover:bg-muted focus-visible:ring-2 focus-visible:ring-ring focus-visible:outline-none"
          >
            <span
              aria-hidden="true"
              className="absolute inset-y-0 left-0 rounded-md bg-chart-1/25"
              style={{ width: `${String((bar.value / max) * 100)}%` }}
            />
            <span className="relative min-w-0 truncate font-medium">{bar.label}</span>
            <span className="relative shrink-0 text-muted-foreground tabular-nums">{bar.detail}</span>
          </Link>
        </li>
      ))}
    </ul>
  )
}
