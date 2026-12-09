import { describe, expect, it } from 'vitest'
import { effectiveSort, isNarrowed, readView, toListQuery, writeView } from '@/features/library/library-view'

const read = (query: string) => readView(new URLSearchParams(query))

describe('library view in the URL', () => {
  it('reads every parameter with its type', () => {
    expect(
      read(
        'q=dune&author=Frank+Herbert&tag=sf&format=Paperback&condition=Good&readingStatus=Read&signed=true' +
          '&firstEdition=false&rare=true&location=Study&yearFrom=1960&yearTo=1970&acquiredFrom=2024-01-01' +
          '&acquiredTo=2024-12-31&sort=Title&dir=Desc&page=3&view=list',
      ),
    ).toEqual({
      q: 'dune',
      author: 'Frank Herbert',
      tag: 'sf',
      format: 'Paperback',
      condition: 'Good',
      readingStatus: 'Read',
      signed: true,
      firstEdition: false,
      rare: true,
      location: 'Study',
      yearFrom: 1960,
      yearTo: 1970,
      acquiredFrom: '2024-01-01',
      acquiredTo: '2024-12-31',
      sort: 'Title',
      dir: 'Desc',
      page: 3,
      view: 'list',
    })
  })

  it('ignores unknown parameters and bad values instead of failing', () => {
    const view = read(
      'q=++&format=Scroll&signed=yes&yearFrom=abc&acquiredFrom=2024-13-45&page=0&view=cards&utm=x',
    )

    expect(writeView(view).toString()).toBe('')
  })

  it('drops the end of an inverted range', () => {
    expect(read('yearFrom=2000&yearTo=1990')).toMatchObject({ yearFrom: 2000, yearTo: undefined })
    expect(read('acquiredFrom=2024-02-01&acquiredTo=2024-01-01')).toMatchObject({ acquiredTo: undefined })
  })

  it('writes only what differs from the defaults, and reads back what it wrote', () => {
    const view = read('q=dune&signed=false&yearFrom=1960&view=list&page=2')

    expect(writeView(view).toString()).toBe('q=dune&signed=false&yearFrom=1960&page=2&view=list')
    expect(readView(writeView(view))).toEqual(view)
    expect(writeView(read('view=grid')).toString()).toBe('')
  })

  it('knows when the list is narrowed by a search or a filter', () => {
    expect(isNarrowed(read('sort=Title&page=2&view=list'))).toBe(false)
    expect(isNarrowed(read('q=dune'))).toBe(true)
    expect(isNarrowed(read('rare=false'))).toBe(true)
  })

  it('shows the sort the API applies by default', () => {
    expect(effectiveSort(read(''))).toEqual({ sort: 'DateAdded', dir: 'Desc' })
    expect(effectiveSort(read('q=dune'))).toEqual({ sort: 'Relevance', dir: 'Desc' })
    expect(effectiveSort(read('sort=Relevance'))).toEqual({ sort: 'DateAdded', dir: 'Desc' })
    expect(effectiveSort(read('sort=Author'))).toEqual({ sort: 'Author', dir: 'Asc' })
    expect(effectiveSort(read('sort=Tag'))).toEqual({ sort: 'Tag', dir: 'Asc' })
    expect(effectiveSort(read('sort=PageCount&dir=Asc'))).toEqual({ sort: 'PageCount', dir: 'Asc' })
  })

  it('asks the API for the filters and page, but not the grid or list choice', () => {
    expect(toListQuery(read('q=dune&view=list'))).toEqual({ q: 'dune', page: 1, pageSize: 24 })
  })
})
