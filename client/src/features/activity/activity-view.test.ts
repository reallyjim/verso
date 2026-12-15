import { describe, expect, it } from 'vitest'
import {
  isFiltered,
  readActivityView,
  toActivityQuery,
  writeActivityView,
} from '@/features/activity/activity-view'

const id = '0193a4d2-0000-7000-8000-000000000001'

describe('the activity view in the URL', () => {
  it('reads every filter and the page', () => {
    const view = readActivityView(
      new URLSearchParams(
        `user=${id}&action=CopyEdited&entityType=Copy&entityId=${id}&from=2026-12-01&to=2026-12-15&page=3`,
      ),
    )

    expect(view).toEqual({
      user: id,
      action: 'CopyEdited',
      entityType: 'Copy',
      entityId: id,
      from: '2026-12-01',
      to: '2026-12-15',
      page: 3,
    })
  })

  it('accepts "system" as the user', () => {
    expect(readActivityView(new URLSearchParams('user=system')).user).toBe('system')
  })

  it('drops anything unknown or malformed, so a bad link shows the whole log', () => {
    const view = readActivityView(
      new URLSearchParams(
        'user=bob&action=Nope&entityType=Cow&entityId=12&from=yesterday&to=2026-1-1&page=-4',
      ),
    )

    expect(view).toEqual({ page: 1 })
    expect(isFiltered(view)).toBe(false)
  })

  it('writes only what is set, and leaves page 1 out', () => {
    expect(writeActivityView({ page: 1 }).toString()).toBe('')
    expect(writeActivityView({ action: 'Exported', from: '2026-12-01', page: 2 }).toString()).toBe(
      'action=Exported&from=2026-12-01&page=2',
    )
  })

  it('round-trips through the URL', () => {
    const view = { user: 'system', entityType: 'User', to: '2026-12-15', page: 4 } as const
    expect(readActivityView(writeActivityView(view))).toEqual(view)
  })

  it('sends the filters and the page size to the API', () => {
    expect(toActivityQuery({ user: 'system', page: 2 })).toMatchObject({
      user: 'system',
      page: 2,
      pageSize: 50,
    })
  })
})
