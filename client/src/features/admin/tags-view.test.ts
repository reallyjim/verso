import { describe, expect, it } from 'vitest'
import { applyTagsView, readTagsView, writeTagsView } from '@/features/admin/tags-view'

const tags = [
  { id: '1', name: 'Sci-Fi', books: 3 },
  { id: '2', name: 'classics', books: 7 },
  { id: '3', name: 'Fantasy', books: 3 },
  { id: '4', name: 'Unused', books: 0 },
]
const names = (view: Parameters<typeof applyTagsView>[1]) => applyTagsView(tags, view).map((t) => t.name)

describe('the Tags page view', () => {
  it('reads the search and sort from the URL, dropping anything unknown', () => {
    expect(readTagsView(new URLSearchParams('q=%20sci%20&sort=most'))).toEqual({ q: 'sci', sort: 'most' })
    expect(readTagsView(new URLSearchParams('sort=sideways'))).toEqual({ q: '', sort: 'name' })
    expect(readTagsView(new URLSearchParams())).toEqual({ q: '', sort: 'name' })
  })

  it('writes only what differs from the default', () => {
    expect(writeTagsView({ q: '', sort: 'name' }).toString()).toBe('')
    expect(writeTagsView({ q: 'sci', sort: 'least' }).toString()).toBe('q=sci&sort=least')
  })

  it('sorts by name ignoring case, then by how many books use each tag', () => {
    expect(names({ q: '', sort: 'name' })).toEqual(['classics', 'Fantasy', 'Sci-Fi', 'Unused'])
    expect(names({ q: '', sort: 'most' })).toEqual(['classics', 'Fantasy', 'Sci-Fi', 'Unused'])
    expect(names({ q: '', sort: 'least' })).toEqual(['Unused', 'Fantasy', 'Sci-Fi', 'classics'])
  })

  it('searches the name, ignoring case', () => {
    expect(names({ q: 'SCI', sort: 'name' })).toEqual(['Sci-Fi'])
    expect(names({ q: 'zzz', sort: 'name' })).toEqual([])
  })
})
