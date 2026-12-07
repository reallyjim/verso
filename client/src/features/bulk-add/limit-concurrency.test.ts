import { describe, expect, it } from 'vitest'
import { createLimiter } from '@/features/bulk-add/limit-concurrency'

describe('createLimiter', () => {
  it('runs at most the limit at once, in order, and passes results and errors through', async () => {
    const run = createLimiter(3)
    let active = 0
    let peak = 0
    const started: number[] = []
    const task = (n: number) => async () => {
      started.push(n)
      active += 1
      peak = Math.max(peak, active)
      await new Promise((resolve) => setTimeout(resolve, 5))
      active -= 1
      if (n === 4) throw new Error('four')
      return n * 10
    }

    const results = await Promise.allSettled([1, 2, 3, 4, 5, 6, 7].map((n) => run(task(n))))

    expect(peak).toBe(3)
    expect(started).toEqual([1, 2, 3, 4, 5, 6, 7])
    expect(results.map((r) => (r.status === 'fulfilled' ? r.value : 'failed'))).toEqual([
      10,
      20,
      30,
      'failed',
      50,
      60,
      70,
    ])
  })
})
