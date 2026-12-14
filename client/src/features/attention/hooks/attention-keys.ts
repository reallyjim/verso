import type { FilterQuery } from '@/features/library/library-view'

/**
 * Query keys for the Needs attention page (docs/SPEC.md 12.3 and 12.7). Everything starts with
 * ['attention'], so one invalidation after any change to a copy or edition refreshes every cached count
 * and list. The filters and sort are part of the key, so each view is cached separately.
 */
export const attentionKeys = {
  all: ['attention'] as const,
  counts: (query: FilterQuery) => ['attention', 'counts', query] as const,
  check: (check: string, query: object) => ['attention', 'check', check, query] as const,
}
