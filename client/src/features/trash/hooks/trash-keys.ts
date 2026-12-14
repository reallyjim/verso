/** Query keys for the Trash page (docs/SPEC.md 12.3). Anything that moves a copy in or out of the Trash invalidates ['trash']. */
export const trashKeys = {
  all: ['trash'] as const,
  list: (page: number) => ['trash', 'list', { page }] as const,
}
