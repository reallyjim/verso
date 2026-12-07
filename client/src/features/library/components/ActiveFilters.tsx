import { XIcon } from 'lucide-react'
import { Button } from '@/components/ui/button'
import { chipsFor } from '@/features/library/active-filters'
import type { LibraryView } from '@/features/library/library-view'

interface ActiveFiltersProps {
  view: LibraryView
  onChange: (changes: Partial<LibraryView>) => void
}

/** The filters in effect, each removable with one click, plus "Clear filters" when there are several. */
export function ActiveFilters({ view, onChange }: ActiveFiltersProps) {
  const chips = chipsFor(view)
  if (chips.length === 0) return null

  return (
    <div className="flex flex-wrap items-center gap-2">
      <ul aria-label="Active filters" className="flex flex-wrap gap-2">
        {chips.map(({ label, clear }) => (
          <li key={label}>
            <Button
              type="button"
              variant="secondary"
              size="sm"
              aria-label={`Remove filter: ${label}`}
              onClick={() => onChange(clear)}
            >
              {label}
              <XIcon aria-hidden="true" />
            </Button>
          </li>
        ))}
      </ul>
      {chips.length > 1 && (
        <Button
          type="button"
          variant="link"
          size="sm"
          onClick={() =>
            onChange(chips.reduce<Partial<LibraryView>>((all, c) => ({ ...all, ...c.clear }), {}))
          }
        >
          Clear filters
        </Button>
      )}
    </div>
  )
}
