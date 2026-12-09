import { QueryClient } from '@tanstack/react-query'
import { describe, expect, it } from 'vitest'
import {
  COVER_POLL_INTERVAL_MS,
  COVER_POLL_MAX_ANSWERS,
  coverPollInterval,
  restartCoverPolling,
} from '@/features/books/cover-polling'

describe('coverPollInterval', () => {
  it('asks again every 2 seconds while a cover is pending', () => {
    expect(coverPollInterval(true, 1)).toBe(COVER_POLL_INTERVAL_MS)
    expect(COVER_POLL_INTERVAL_MS).toBe(2000)
  })

  it('stops as soon as nothing is pending', () => {
    expect(coverPollInterval(false, 1)).toBe(false)
  })

  it('gives up after 30 seconds of answers', () => {
    expect(COVER_POLL_MAX_ANSWERS * COVER_POLL_INTERVAL_MS).toBe(30_000)
    expect(coverPollInterval(true, COVER_POLL_MAX_ANSWERS)).toBe(COVER_POLL_INTERVAL_MS)
    expect(coverPollInterval(true, COVER_POLL_MAX_ANSWERS + 1)).toBe(false)
  })

  it('can start a new window for the queries it is told about, leaving their data alone', () => {
    const queryClient = new QueryClient()
    queryClient.setQueryData(['copies', 'detail', 'a'], { title: 'Dune' })
    queryClient.setQueryData(['tags'], ['Fantasy'])
    const detail = queryClient.getQueryCache().find({ queryKey: ['copies', 'detail', 'a'] })
    const tags = queryClient.getQueryCache().find({ queryKey: ['tags'] })
    detail?.setState({ dataUpdateCount: 40 })
    tags?.setState({ dataUpdateCount: 40 })

    restartCoverPolling(queryClient, ['copies'])

    expect(detail?.state.dataUpdateCount).toBe(0)
    expect(detail?.state.data).toEqual({ title: 'Dune' })
    expect(tags?.state.dataUpdateCount).toBe(40)
  })
})
