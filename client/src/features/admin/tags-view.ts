import type { components } from '@/api/generated/schema'

type TagSummary = components['schemas']['TagSummary']

/**
 * The Tags page's view state (docs/SPEC.md 12.10), kept in the URL like every other list's: a search and a
 * sort. The server sends every tag (a library has at most a few hundred), so the view is applied here with
 * plain functions, which are tested without rendering anything.
 */
export type TagSort = 'name' | 'most' | 'least'

export const tagSortLabels: Record<TagSort, string> = {
  name: 'Name',
  most: 'Most books',
  least: 'Fewest books',
}

export const tagSortKeys = Object.keys(tagSortLabels) as TagSort[]

export interface TagsView {
  q: string
  sort: TagSort
}

/** Reads the view from the URL; anything unknown means the default (all tags, by name). */
export function readTagsView(params: URLSearchParams): TagsView {
  const sort = params.get('sort')
  return {
    q: params.get('q')?.trim() ?? '',
    sort: tagSortKeys.find((s) => s === sort) ?? 'name',
  }
}

/** Writes the view back, leaving out the defaults so URLs stay short. */
export function writeTagsView(view: TagsView): URLSearchParams {
  const params = new URLSearchParams()
  if (view.q) params.set('q', view.q)
  if (view.sort !== 'name') params.set('sort', view.sort)
  return params
}

/** The tags that match the search (ignoring case), in the chosen order. Ties are broken by name. */
export function applyTagsView(tags: TagSummary[], view: TagsView): TagSummary[] {
  const needle = view.q.toLowerCase()
  const byName = (a: TagSummary, b: TagSummary) =>
    a.name.localeCompare(b.name, undefined, { sensitivity: 'base' })
  const compare: Record<TagSort, (a: TagSummary, b: TagSummary) => number> = {
    name: byName,
    most: (a, b) => b.books - a.books || byName(a, b),
    least: (a, b) => a.books - b.books || byName(a, b),
  }
  return tags.filter((t) => t.name.toLowerCase().includes(needle)).sort(compare[view.sort])
}
