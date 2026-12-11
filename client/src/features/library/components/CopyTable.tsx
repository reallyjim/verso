import { ArrowDownIcon, ArrowUpDownIcon, ArrowUpIcon } from 'lucide-react'
import { Link } from 'react-router'
import { FlagBadges } from '@/components/shared/FlagBadges'
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from '@/components/ui/table'
import type { CopySummary } from '@/features/books/hooks/useCopies'
import { formatLabels, readingStatusLabels, type CopySort, type SortDirection } from '@/features/books/labels'
import { defaultDirection } from '@/features/library/library-view'

type Order = { sort: CopySort; dir: SortDirection }

/** A header that sorts the list. The sorted column shows its direction; the others show a neutral icon. */
function SortableHead({
  label,
  sort,
  order,
  onSort,
  className,
}: {
  label: string
  sort: CopySort
  order: Order
  onSort: (order: Order) => void
  className?: string
}) {
  const active = order.sort === sort
  const Icon = !active ? ArrowUpDownIcon : order.dir === 'Asc' ? ArrowUpIcon : ArrowDownIcon
  return (
    // aria-sort tells screen readers which column is sorted and how; only the active column has it.
    <TableHead
      className={className}
      aria-sort={active ? (order.dir === 'Asc' ? 'ascending' : 'descending') : undefined}
    >
      <button
        type="button"
        className="-mx-1 inline-flex items-center gap-1 rounded px-1 font-medium hover:text-foreground focus-visible:ring-2 focus-visible:ring-ring focus-visible:outline-none"
        // A new column starts in its natural direction; clicking the active one reverses it.
        onClick={() =>
          onSort({ sort, dir: active ? (order.dir === 'Asc' ? 'Desc' : 'Asc') : defaultDirection(sort) })
        }
      >
        {label}
        <Icon aria-hidden="true" className={active ? 'size-3.5' : 'size-3.5 opacity-40'} />
      </button>
    </TableHead>
  )
}

/** The list view: one row per book, for scanning many titles at once. A real <table>, so screen readers can
 * move by row and column and announce the headers. */
export function CopyTable({
  copies,
  busy,
  order,
  onSort,
}: {
  copies: CopySummary[]
  busy: boolean
  order: Order
  onSort: (order: Order) => void
}) {
  return (
    <Table aria-label="Books" aria-busy={busy}>
      <TableHeader>
        <TableRow>
          <SortableHead label="Title" sort="Title" order={order} onSort={onSort} />
          <SortableHead label="Author" sort="Author" order={order} onSort={onSort} />
          <SortableHead label="Year" sort="PublicationYear" order={order} onSort={onSort} />
          <TableHead className="hidden md:table-cell">Format</TableHead>
          <TableHead className="hidden md:table-cell">Status</TableHead>
          <TableHead className="hidden lg:table-cell">Flags</TableHead>
        </TableRow>
      </TableHeader>
      <TableBody>
        {copies.map((copy) => (
          <TableRow key={copy.id}>
            <TableCell className="max-w-xs font-medium whitespace-normal">
              <Link to={`/books/${copy.id}`} className="underline-offset-4 hover:underline">
                {copy.title}
              </Link>
            </TableCell>
            <TableCell className="max-w-48 truncate">{copy.authors}</TableCell>
            <TableCell>{copy.publicationYear}</TableCell>
            <TableCell className="hidden md:table-cell">
              {copy.format ? formatLabels[copy.format] : null}
            </TableCell>
            <TableCell className="hidden md:table-cell">{readingStatusLabels[copy.readingStatus]}</TableCell>
            <TableCell className="hidden lg:table-cell">
              <FlagBadges {...copy} />
            </TableCell>
          </TableRow>
        ))}
      </TableBody>
    </Table>
  )
}
