import { Link, useNavigate } from 'react-router'
import { Bar, BarChart, CartesianGrid, LabelList, Rectangle, XAxis, type BarShapeProps } from 'recharts'
import { type ChartConfig, ChartContainer } from '@/components/ui/chart'
import { SummaryCard } from '@/features/summary/components/SummaryCard'
import { eraLabel, eraLink } from '@/features/summary/links'
import type { Summary } from '@/features/summary/hooks/useSummary'
import type { QueryState } from '@/features/summary/query-state'

// The bar colour is a theme variable, so it follows the theme and dark mode (no colour is written here).
const chartConfig = { copies: { label: 'Copies', color: 'var(--chart-1)' } } satisfies ChartConfig

/**
 * A bar's colour: one warm ramp from ochre (the oldest decade) to oxblood (the newest), mixed from two theme
 * variables so it follows the theme and dark mode. One hue family keeps the chart varied without becoming a
 * rainbow, and the shift reads as "older to newer" (CLAUDE.md, frontend rule 11: no hard-coded colours).
 */
function eraColor(index: number, count: number) {
  const share = count <= 1 ? 0 : Math.round((index / (count - 1)) * 100)
  return `color-mix(in oklch, var(--chart-2) ${String(share)}%, var(--chart-3))`
}

/**
 * Section 3: copies per decade of publication year, as a column chart with the count on each bar. Empty
 * decades between the first and last show as zero, so gaps are visible.
 *
 * The chart is for sighted mouse users (clicking a bar opens the library for that decade). Everything it
 * says is repeated below as a list of real links, which is what keyboard and screen-reader users get; the
 * SVG itself is hidden from them so the numbers are not read twice.
 */
export function EraCard({ summary, query }: { summary: Summary | undefined; query: QueryState }) {
  const navigate = useNavigate()
  const left = summary && summary.editionsWithYear < summary.editionsTotal
  const data = (summary?.eras ?? []).map((era) => ({ ...era, label: eraLabel(era) }))
  return (
    <SummaryCard
      title="Books by era"
      description={
        <>
          Copies per decade of the edition’s publication year.
          {summary &&
            left &&
            ` Based on ${String(summary.editionsWithYear)} of ${String(summary.editionsTotal)} editions that have a year.`}
        </>
      }
      status={query.status}
      error={query.error}
      onRetry={query.retry}
      empty={summary && summary.eras.length === 0 && 'No edition has a publication year yet.'}
      className="md:col-span-2"
    >
      {summary && (
        <div className="flex flex-col gap-3">
          <ChartContainer config={chartConfig} className="aspect-auto h-56 w-full" aria-hidden="true">
            <BarChart accessibilityLayer={false} data={data} margin={{ top: 20 }} barCategoryGap="18%">
              <CartesianGrid vertical={false} />
              <XAxis dataKey="label" tickLine={false} axisLine={false} interval="preserveStartEnd" />
              <Bar
                dataKey="copies"
                fill="var(--color-copies)"
                radius={[6, 6, 0, 0]}
                // Each bar draws itself in its own colour from the ramp (Recharts 3 replaces <Cell> with `shape`).
                shape={(bar: BarShapeProps) => <Rectangle {...bar} fill={eraColor(bar.index, data.length)} />}
                className="cursor-pointer"
                onClick={(bar: { payload?: (typeof data)[number] }) => {
                  if (bar.payload) void navigate(eraLink(bar.payload))
                }}
              >
                <LabelList dataKey="copies" position="top" className="fill-foreground" />
              </Bar>
            </BarChart>
          </ChartContainer>
          <ul aria-label="Copies by decade" className="flex flex-wrap gap-1.5">
            {data.map((era) => (
              <li key={era.label}>
                <Link
                  to={eraLink(era)}
                  className="inline-flex rounded-md border px-2 py-0.5 text-xs hover:bg-muted focus-visible:ring-2 focus-visible:ring-ring focus-visible:outline-none"
                >
                  {era.label}: {era.copies}
                </Link>
              </li>
            ))}
          </ul>
        </div>
      )}
    </SummaryCard>
  )
}
