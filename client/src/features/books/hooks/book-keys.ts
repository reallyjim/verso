/**
 * Query keys for books (docs/SPEC.md 12.3). Keys are arrays that nest like folders: invalidating
 * ['copies'] marks every list *and* every detail as stale; invalidating ['copies', 'list'] only the lists.
 */
export interface CopyListParams {
  page: number
}

export const copyKeys = {
  all: ['copies'] as const,
  lists: () => ['copies', 'list'] as const,
  list: (params: CopyListParams) => ['copies', 'list', params] as const,
  detail: (id: string) => ['copies', 'detail', id] as const,
}

export const tagKeys = {
  all: ['tags'] as const,
}
