import { ChevronDownIcon, ChevronRightIcon, ChevronLeftIcon } from 'lucide-react'
import { ErrorState } from '@/components/shared/PageStates'
import { Button } from '@/components/ui/button'
import { Skeleton } from '@/components/ui/skeleton'
import { AttentionRow, DuplicateGroupRow } from '@/features/attention/components/AttentionRows'
import { checkInfo, type CheckKey } from '@/features/attention/attention-view'
import { useAttentionCheck } from '@/features/attention/hooks/useAttention'
import type { LibraryView } from '@/features/library/library-view'

interface AttentionCardProps {
  check: CheckKey
  /** The check's count, or undefined while the counts load. */
  count: number | undefined
  /** True when a search or filter narrows the count, so zero reads "No matches". */
  narrowed: boolean
  open: boolean
  page: number
  filters: LibraryView
  onOpenChange: (open: boolean) => void
  onPageChange: (page: number) => void
}

/**
 * One check: its title and count, and (when opened) the books with that gap, ten at a time. The rows are
 * only requested once the card is open (`enabled` in `useAttentionCheck`), so five closed cards cost one
 * request, the counts.
 */
export function AttentionCard({
  check,
  count,
  narrowed,
  open,
  page,
  filters,
  onOpenChange,
  onPageChange,
}: AttentionCardProps) {
  const info = checkInfo[check]
  const rows = useAttentionCheck(check, filters, page, open && count !== 0)
  const empty = count === 0
  const headingId = `attention-${check}`

  return (
    <section aria-labelledby={headingId} className="rounded-lg border bg-card text-card-foreground">
      <h2 id={headingId} className="font-heading text-base font-semibold">
        {/* The heading holds the toggle button, the usual accessible pattern for an expandable section. */}
        <button
          type="button"
          aria-expanded={open}
          aria-controls={`${headingId}-body`}
          disabled={empty}
          onClick={() => {
            onOpenChange(!open)
          }}
          className="flex w-full items-center gap-3 rounded-lg p-4 text-left focus-visible:ring-2 focus-visible:ring-ring focus-visible:outline-none disabled:cursor-default"
        >
          {open ? (
            <ChevronDownIcon className="size-4 shrink-0" aria-hidden="true" />
          ) : (
            <ChevronRightIcon className="size-4 shrink-0" aria-hidden="true" />
          )}
          <span className="flex-1">
            <span className="block">{info.title}</span>
            <span className="block text-sm font-normal text-muted-foreground">{info.explanation}</span>
          </span>
          <span className="shrink-0 text-sm font-normal text-muted-foreground">
            {count === undefined ? '…' : empty ? (narrowed ? 'No matches' : 'Nothing to fix') : count}
          </span>
        </button>
      </h2>
      <div id={`${headingId}-body`} hidden={!open || empty} className="border-t px-4 pb-3">
        {open && !empty && (
          <>
            {rows.isPending ? (
              <div className="flex flex-col gap-3 py-3">
                <Skeleton className="h-12 w-full" />
                <Skeleton className="h-12 w-full" />
              </div>
            ) : rows.isError ? (
              <ErrorState message={rows.error.message} onRetry={() => void rows.refetch()} />
            ) : (
              <>
                <ul className="divide-y">
                  {check === 'possible-duplicates'
                    ? rows.data.groups.map((group) => (
                        <DuplicateGroupRow
                          key={group.editions.map((e) => e.editionId).join()}
                          group={group}
                        />
                      ))
                    : rows.data.copies.map((copy) => (
                        <AttentionRow key={copy.id} check={check} copy={copy} />
                      ))}
                </ul>
                <CardPager
                  page={rows.data.page}
                  total={rows.data.total}
                  pageSize={rows.data.pageSize}
                  title={info.title}
                  onPageChange={onPageChange}
                />
              </>
            )}
          </>
        )}
      </div>
    </section>
  )
}

/** Previous and next for one card. The page is a URL parameter (page.<check>), so the buttons write the URL. */
function CardPager({
  page,
  total,
  pageSize,
  title,
  onPageChange,
}: {
  page: number
  total: number
  pageSize: number
  title: string
  onPageChange: (page: number) => void
}) {
  const pages = Math.max(1, Math.ceil(total / pageSize))
  if (pages <= 1) return null
  return (
    <nav aria-label={`${title} pages`} className="flex items-center justify-center gap-2 pt-3">
      <Button
        variant="outline"
        size="sm"
        disabled={page <= 1}
        onClick={() => {
          onPageChange(page - 1)
        }}
      >
        <ChevronLeftIcon aria-hidden="true" />
        Previous
      </Button>
      <span className="px-2 text-sm text-muted-foreground" aria-current="page">
        Page {page} of {pages}
      </span>
      <Button
        variant="outline"
        size="sm"
        disabled={page >= pages}
        onClick={() => {
          onPageChange(page + 1)
        }}
      >
        Next
        <ChevronRightIcon aria-hidden="true" />
      </Button>
    </nav>
  )
}
