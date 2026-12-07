import { zodResolver } from '@hookform/resolvers/zod'
import { FilterIcon } from 'lucide-react'
import { useState } from 'react'
import { useForm } from 'react-hook-form'
import { SelectField } from '@/components/shared/SelectField'
import { TextField } from '@/components/shared/TextField'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import {
  Sheet,
  SheetContent,
  SheetDescription,
  SheetFooter,
  SheetHeader,
  SheetTitle,
  SheetTrigger,
} from '@/components/ui/sheet'
import { useFacets, type Facets } from '@/features/books/hooks/useCopies'
import { conditionLabels, formatLabels, optionsOf, readingStatusLabels } from '@/features/books/labels'
import { chipsFor } from '@/features/library/active-filters'
import type { LibraryView } from '@/features/library/library-view'
import {
  filterFormSchema,
  noFilters,
  toFilters,
  toFormValues,
  type FilterFormValues,
} from '@/features/library/schemas'

interface FiltersSheetProps {
  view: LibraryView
  onApply: (filters: Partial<LibraryView>) => void
}

/**
 * The "Filters" button and the side panel it opens. Whether the panel is open is ephemeral UI state, so it
 * lives in useState (CLAUDE.md rule 3); the filters themselves only change when the form is applied, and
 * then they go into the URL.
 */
export function FiltersSheet({ view, onApply }: FiltersSheetProps) {
  const [open, setOpen] = useState(false)
  const active = chipsFor(view).length

  return (
    <Sheet open={open} onOpenChange={setOpen}>
      <SheetTrigger asChild>
        {/* The label says how many filters are on; the badge shows the same number to sighted users. */}
        <Button variant="outline" aria-label={active > 0 ? `Filters (${String(active)} active)` : undefined}>
          <FilterIcon aria-hidden="true" />
          Filters
          {active > 0 && <Badge>{active}</Badge>}
        </Button>
      </SheetTrigger>
      <SheetContent className="overflow-y-auto">
        <SheetHeader>
          <SheetTitle>Filters</SheetTitle>
          <SheetDescription>Show only the books that match all of these.</SheetDescription>
        </SheetHeader>
        {/* The panel's content is only mounted while it is open, so the form starts from the URL each time. */}
        <FiltersForm
          view={view}
          onApply={(filters) => {
            onApply(filters)
            setOpen(false)
          }}
        />
      </SheetContent>
    </Sheet>
  )
}

const yesNoOptions = [
  { value: 'yes', label: 'Yes' },
  { value: 'no', label: 'No' },
]

/** Facet values as options, e.g. "Frank Herbert (3)", keeping a value from the URL even if no book has it now. */
function facetOptions(values: Facets['authors'] | undefined, current: string | undefined) {
  const options = (values ?? []).map(({ value, count }) => ({ value, label: `${value} (${String(count)})` }))
  if (current && !options.some((option) => option.value.toLowerCase() === current.toLowerCase())) {
    options.unshift({ value: current, label: current })
  }
  return options
}

function FiltersForm({ view, onApply }: FiltersSheetProps) {
  const facets = useFacets()
  const form = useForm<FilterFormValues>({
    resolver: zodResolver(filterFormSchema),
    defaultValues: toFormValues(view),
  })

  const formats = (facets.data?.formats ?? []).flatMap(({ value, count }) =>
    value ? [{ value, label: `${formatLabels[value]} (${String(count)})` }] : [],
  )
  if (view.format && !formats.some((option) => option.value === view.format)) {
    formats.unshift({ value: view.format, label: formatLabels[view.format] })
  }

  return (
    <form
      noValidate
      aria-label="Filters"
      onSubmit={(event) => void form.handleSubmit((values) => onApply(toFilters(values)))(event)}
      className="flex flex-1 flex-col gap-4"
    >
      <div className="flex flex-col gap-4 px-4">
        {facets.isPending && (
          <p role="status" className="text-sm text-muted-foreground">
            Loading choices…
          </p>
        )}
        {facets.isError && (
          <p role="alert" className="text-sm text-destructive">
            The authors, tags and locations could not be loaded.{' '}
            <Button type="button" variant="link" className="h-auto p-0" onClick={() => void facets.refetch()}>
              Try again
            </Button>
          </p>
        )}
        <SelectField
          form={form}
          name="author"
          label="Author"
          emptyLabel="Any author"
          options={facetOptions(facets.data?.authors, view.author)}
        />
        <SelectField
          form={form}
          name="tag"
          label="Tag"
          emptyLabel="Any tag"
          options={facetOptions(facets.data?.tags, view.tag)}
        />
        <SelectField form={form} name="format" label="Format" emptyLabel="Any format" options={formats} />
        <SelectField
          form={form}
          name="location"
          label="Location"
          emptyLabel="Anywhere"
          options={facetOptions(facets.data?.locations, view.location)}
        />
        <SelectField
          form={form}
          name="readingStatus"
          label="Reading status"
          emptyLabel="Any"
          options={optionsOf(readingStatusLabels)}
        />
        <SelectField
          form={form}
          name="condition"
          label="Condition"
          emptyLabel="Any"
          options={optionsOf(conditionLabels)}
        />
        <SelectField form={form} name="signed" label="Signed" emptyLabel="Any" options={yesNoOptions} />
        <SelectField
          form={form}
          name="firstEdition"
          label="First edition"
          emptyLabel="Any"
          options={yesNoOptions}
        />
        <SelectField
          form={form}
          name="rare"
          label="Rare or collectible"
          emptyLabel="Any"
          options={yesNoOptions}
        />
        <fieldset className="grid grid-cols-2 gap-3">
          <legend className="mb-2 text-sm font-medium">Published</legend>
          <TextField form={form} name="yearFrom" label="From year" inputMode="numeric" />
          <TextField form={form} name="yearTo" label="To year" inputMode="numeric" />
        </fieldset>
        <fieldset className="grid grid-cols-2 gap-3">
          <legend className="mb-2 text-sm font-medium">Acquired</legend>
          <TextField form={form} name="acquiredFrom" label="From date" type="date" />
          <TextField form={form} name="acquiredTo" label="To date" type="date" />
        </fieldset>
      </div>
      <SheetFooter className="mt-auto flex-row justify-end gap-2">
        <Button type="button" variant="outline" onClick={() => form.reset(noFilters)}>
          Reset
        </Button>
        <Button type="submit">Show results</Button>
      </SheetFooter>
    </form>
  )
}
