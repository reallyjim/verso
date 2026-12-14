/** What a Summary card needs to know about the page's one query, so each card can show its own states. */
export interface QueryState {
  status: 'pending' | 'error' | 'success'
  error?: string
  retry: () => void
}
