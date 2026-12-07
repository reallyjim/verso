/**
 * Runs at most `limit` async tasks at a time; the rest wait their turn, first come first served. The bulk-add
 * queue uses it so a pasted list of 100 ISBNs sends 3 lookups at once, not 100 (docs/SPEC.md 8.5.3).
 * Like a SemaphoreSlim(3) around each call in C#.
 */
export function createLimiter(limit: number) {
  let running = 0
  const waiting: (() => void)[] = []

  return async function run<T>(task: () => Promise<T>): Promise<T> {
    if (running >= limit) {
      await new Promise<void>((resolve) => waiting.push(resolve))
    }
    running += 1
    try {
      return await task()
    } finally {
      running -= 1
      waiting.shift()?.()
    }
  }
}
