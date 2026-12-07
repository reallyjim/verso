import { Link } from 'react-router'
import { FlagBadges } from '@/components/shared/FlagBadges'
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from '@/components/ui/table'
import type { CopySummary } from '@/features/books/hooks/useCopies'
import { formatLabels, readingStatusLabels } from '@/features/books/labels'

/** The list view: one row per book, for scanning many titles at once. A real <table>, so screen readers can
 * move by row and column and announce the headers. */
export function CopyTable({ copies, busy }: { copies: CopySummary[]; busy: boolean }) {
  return (
    <Table aria-label="Books" aria-busy={busy}>
      <TableHeader>
        <TableRow>
          <TableHead>Title</TableHead>
          <TableHead>Author</TableHead>
          <TableHead>Year</TableHead>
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
