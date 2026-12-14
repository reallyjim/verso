import { NativeSelect, NativeSelectOption } from '@/components/ui/native-select'
import { sortLabels, type CopySort, type SortDirection } from '@/features/books/labels'

type Order = { sort: CopySort; dir: SortDirection }

// How each direction reads for each sort, e.g. "Title (A to Z)" rather than "Title ascending".
const directionLabels: Record<CopySort, Record<SortDirection, string>> = {
  Relevance: { Desc: '', Asc: '' },
  Title: { Asc: 'A to Z', Desc: 'Z to A' },
  Author: { Asc: 'A to Z', Desc: 'Z to A' },
  Tag: { Asc: 'A to Z', Desc: 'Z to A' },
  PublicationYear: { Desc: 'newest first', Asc: 'oldest first' },
  DateAdded: { Desc: 'newest first', Asc: 'oldest first' },
  DateAcquired: { Desc: 'newest first', Asc: 'oldest first' },
  PageCount: { Desc: 'longest first', Asc: 'shortest first' },
}

const orders = (Object.keys(directionLabels) as CopySort[]).flatMap<Order>((sort) =>
  sort === 'Relevance'
    ? [{ sort, dir: 'Desc' as const }]
    : (Object.keys(directionLabels[sort]) as SortDirection[]).map((dir) => ({ sort, dir })),
)

const valueOf = ({ sort, dir }: Order) => `${sort}:${dir}`
const labelOf = ({ sort, dir }: Order) =>
  sort === 'Relevance' ? sortLabels[sort] : `${sortLabels[sort]} (${directionLabels[sort][dir]})`

interface SortSelectProps {
  value: Order
  /** "Best match" is only offered while searching. */
  searching: boolean
  onChange: (order: Order) => void
  /** Restricts the choices to these sorts (the Needs attention page offers four). Default: all. */
  sorts?: CopySort[]
}

/** One drop-down for sort field and direction together, so a single choice reads as a sentence. */
export function SortSelect({ value, searching, onChange, sorts }: SortSelectProps) {
  const choices = orders.filter((order) =>
    sorts ? sorts.includes(order.sort) : searching || order.sort !== 'Relevance',
  )

  return (
    <div className="flex items-center gap-2">
      <label htmlFor="library-sort" className="text-sm whitespace-nowrap text-muted-foreground">
        Sort by
      </label>
      <NativeSelect
        id="library-sort"
        value={valueOf(value)}
        onChange={(event) => {
          const chosen = orders.find((order) => valueOf(order) === event.target.value)
          if (chosen) onChange(chosen)
        }}
      >
        {choices.map((order) => (
          <NativeSelectOption key={valueOf(order)} value={valueOf(order)}>
            {labelOf(order)}
          </NativeSelectOption>
        ))}
      </NativeSelect>
    </div>
  )
}
