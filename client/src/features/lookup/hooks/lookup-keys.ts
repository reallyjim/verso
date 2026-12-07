/** Query keys for ISBN lookups (docs/SPEC.md 12.3): ['lookup', 'isbn', '978…']. */
export const lookupKeys = {
  all: ['lookup'] as const,
  isbn: (isbn13: string) => ['lookup', 'isbn', isbn13] as const,
}
