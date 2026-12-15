/** Query keys for the admin pages (docs/SPEC.md 12.3): one list per page number. */
export const userKeys = {
  all: ['users'] as const,
  list: (page: number) => ['users', 'list', { page }] as const,
}

export const invitationKeys = {
  all: ['invitations'] as const,
  list: (page: number) => ['invitations', 'list', { page }] as const,
}

export const libraryKeys = {
  all: ['libraries'] as const,
}
