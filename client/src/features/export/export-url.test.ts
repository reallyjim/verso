import { describe, expect, it } from 'vitest'
import { exportUrl } from '@/features/export/export-url'

describe('exportUrl', () => {
  it('passes the filters and sort with the list API’s names and adds the file format', () => {
    expect(exportUrl({ q: 'le guin', signed: true, yearFrom: 1960, sort: 'Title', dir: 'Desc' }, 'Csv')).toBe(
      '/api/export?q=le+guin&signed=true&yearFrom=1960&sort=Title&dir=Desc&fileFormat=Csv',
    )
  })

  it('leaves out filters that are not set', () => {
    expect(exportUrl({ q: undefined, signed: false, sort: undefined }, 'Json')).toBe(
      '/api/export?signed=false&fileFormat=Json',
    )
  })
})
