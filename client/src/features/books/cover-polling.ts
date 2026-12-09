import type { QueryClient, QueryKey } from '@tanstack/react-query'

/**
 * How the SPA waits for a cover that is still being looked up (docs/SPEC.md 10.3).
 *
 * The server looks a cover up in the background, so an edition is `Pending` for a few seconds after it is
 * added. A query that shows an edition asks again every 2 seconds while it is pending, for up to 30
 * seconds, using TanStack Query's `refetchInterval` option. It takes a function that gets the query, so
 * the decision is made from the data the query just received: when the status leaves `Pending` the
 * function answers `false` and polling stops by itself. No effect, timer or state is needed.
 */

export const COVER_POLL_INTERVAL_MS = 2_000

/** 15 answers at 2 seconds apart is the 30 seconds of the spec. */
export const COVER_POLL_MAX_ANSWERS = 15

/**
 * @param pending whether the data the query holds has a cover still being looked up
 * @param answers how many times the query has received data (`query.state.dataUpdateCount`); the count is
 *   per cached query, which is why refreshing a cover resets the query it wants to watch
 */
export function coverPollInterval(pending: boolean, answers: number): number | false {
  return pending && answers <= COVER_POLL_MAX_ANSWERS ? COVER_POLL_INTERVAL_MS : false
}

/**
 * Gives the matching queries a fresh 30 seconds of polling. The answer count is kept with the cached query,
 * so a page that has been open for a while (every window focus asks again) would otherwise have used it up
 * before "Refresh cover" or "Find missing covers" starts a new lookup. Resetting the count by hand is the
 * one place this app writes into the cache's bookkeeping, and only into the counter, never into the data.
 */
export function restartCoverPolling(queryClient: QueryClient, queryKey: QueryKey): void {
  for (const query of queryClient.getQueryCache().findAll({ queryKey })) {
    query.setState({ dataUpdateCount: 0 })
  }
}
