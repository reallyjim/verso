import { Link } from 'react-router'
import type { components } from '@/api/generated/schema'
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from '@/components/ui/table'
import { actionLabels } from '@/features/activity/labels'

type Entry = components['schemas']['ActivityEntryDto']
type FieldChange = components['schemas']['FieldChange']

const formatTime = (iso: string) =>
  new Intl.DateTimeFormat(undefined, { dateStyle: 'medium', timeStyle: 'short' }).format(new Date(iso))

export function ActivityTable({ items }: { items: Entry[] }) {
  return (
    <Table aria-label="Activity log">
      <TableHeader>
        <TableRow>
          <TableHead>When</TableHead>
          <TableHead>Who</TableHead>
          <TableHead>What happened</TableHead>
        </TableRow>
      </TableHeader>
      <TableBody>
        {items.map((entry) => (
          <TableRow key={entry.id}>
            <TableCell className="align-top whitespace-nowrap">
              <time dateTime={entry.occurredAt}>{formatTime(entry.occurredAt)}</time>
            </TableCell>
            {/* No user means an automatic action (docs/SPEC.md 12.9). */}
            <TableCell className="align-top">
              {entry.userEmail ?? <span className="text-muted-foreground italic">System</span>}
            </TableCell>
            <TableCell className="align-top whitespace-normal">
              <span className="sr-only">{actionLabels[entry.action]}: </span>
              <span>{entry.summary}</span> <EntryLink entry={entry} />
              <Changes changes={entry.details?.changes ?? []} />
            </TableCell>
          </TableRow>
        ))}
      </TableBody>
    </Table>
  )
}

/** A link to the book if it is still in the library, or to the Trash if it is there (docs/SPEC.md 12.9). */
function EntryLink({ entry }: { entry: Entry }) {
  if (entry.entityType !== 'Copy' || entry.entityId === null) return null
  if (entry.copyPlace === 'InLibrary') {
    return (
      <Link to={`/books/${entry.entityId}`} className="text-sm underline underline-offset-4">
        View book
      </Link>
    )
  }
  if (entry.copyPlace === 'InTrash') {
    return (
      <Link to="/trash" className="text-sm underline underline-offset-4">
        In the Trash
      </Link>
    )
  }
  return null
}

/** What changed, one line per field. Long fields (notes) have no values: the log never keeps their text. */
function Changes({ changes }: { changes: FieldChange[] }) {
  const withValues = changes.filter((c) => c.old !== null || c.new !== null)
  if (withValues.length === 0) return null
  return (
    <ul className="mt-1 space-y-0.5 text-sm text-muted-foreground">
      {withValues.map((change) => (
        <li key={change.field}>
          <span className="font-medium">{change.field}:</span> {change.old ?? 'empty'} →{' '}
          {change.new ?? 'empty'}
        </li>
      ))}
    </ul>
  )
}
