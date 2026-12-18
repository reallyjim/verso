import { useSearchParams } from 'react-router'
import { ErrorState, LoadingState } from '@/components/shared/PageStates'
import { Input } from '@/components/ui/input'
import { NativeSelect, NativeSelectOption } from '@/components/ui/native-select'
import { TagTable } from '@/features/admin/components/TagTable'
import { useAdminTagList } from '@/features/admin/hooks/useAdminTags'
import {
  applyTagsView,
  readTagsView,
  tagSortKeys,
  tagSortLabels,
  writeTagsView,
  type TagSort,
} from '@/features/admin/tags-view'

/** Tags (route "/admin/tags", docs/SPEC.md 12.10): rename, merge and delete the library's tags. */
export function AdminTagsPage() {
  // The search and sort live in the URL, so a reload or a shared link shows the same view (CLAUDE.md rule 3).
  const [searchParams, setSearchParams] = useSearchParams()
  const view = readTagsView(searchParams)
  const tags = useAdminTagList()

  const shown = tags.data ? applyTagsView(tags.data, view) : []

  return (
    <section aria-labelledby="tags-heading" className="flex max-w-4xl flex-col gap-4">
      <div>
        <h1 id="tags-heading" className="font-heading text-2xl font-semibold">
          Tags
        </h1>
        <p className="text-sm text-muted-foreground">
          The tags of your library. Rename a tag to fix its spelling, merge two that mean the same thing, or
          delete one nobody needs. Changes apply to every book that has the tag.
        </p>
      </div>
      <div className="flex flex-wrap items-end gap-3">
        <div className="flex flex-col gap-1">
          <label htmlFor="tag-search" className="text-sm font-medium">
            Search tags
          </label>
          <Input
            id="tag-search"
            type="search"
            value={view.q}
            onChange={(event) =>
              setSearchParams(writeTagsView({ ...view, q: event.target.value }), { replace: true })
            }
            className="w-64"
          />
        </div>
        <div className="flex flex-col gap-1">
          <label htmlFor="tag-sort" className="text-sm font-medium">
            Sort by
          </label>
          <NativeSelect
            id="tag-sort"
            value={view.sort}
            onChange={(event) => {
              const sort = tagSortKeys.find((s) => s === event.target.value) ?? 'name'
              setSearchParams(writeTagsView({ ...view, sort }))
            }}
          >
            {tagSortKeys.map((sort: TagSort) => (
              <NativeSelectOption key={sort} value={sort}>
                {tagSortLabels[sort]}
              </NativeSelectOption>
            ))}
          </NativeSelect>
        </div>
      </div>
      {tags.isPending ? (
        <LoadingState />
      ) : tags.isError ? (
        <ErrorState message={tags.error.message} onRetry={() => void tags.refetch()} />
      ) : tags.data.length === 0 ? (
        <p className="text-muted-foreground">
          There are no tags yet. They appear here when a book is given one.
        </p>
      ) : shown.length === 0 ? (
        <p className="text-muted-foreground">No tags match “{view.q}”.</p>
      ) : (
        <TagTable tags={shown} allTags={tags.data} />
      )}
    </section>
  )
}
