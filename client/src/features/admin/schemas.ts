import { z } from 'zod'
import type { components } from '@/api/generated/schema'

type UserRole = components['schemas']['UserRole']
type InvitationStatus = components['schemas']['InvitationStatus']

export const roleLabels: Record<UserRole, string> = {
  Viewer: 'Viewer',
  Member: 'Member',
  Admin: 'Admin',
}

export const invitationStatusLabels: Record<InvitationStatus, string> = {
  Pending: 'Pending',
  Accepted: 'Accepted',
  Revoked: 'Revoked',
  Expired: 'Expired',
}

/** The invite form (docs/SPEC.md 7): who to invite, and as what. */
export const inviteSchema = z.object({
  email: z.email('Enter a valid email address.'),
  role: z.enum(['Member', 'Admin', 'Viewer'] satisfies UserRole[]),
})

export type InviteValues = z.infer<typeof inviteSchema>

/**
 * The admin lists' page number from the URL (`?page=2`). Like the library's view state, it is parsed, and
 * anything that is not a whole number from 1 up means page 1.
 */
export function readPage(searchParams: URLSearchParams): number {
  return z.coerce
    .number()
    .int()
    .min(1)
    .catch(1)
    .parse(searchParams.get('page') ?? 1)
}

/** A date for the admin tables, in the browser's language, e.g. "7 Dec 2026". */
export function formatDate(iso: string): string {
  return new Intl.DateTimeFormat(undefined, { dateStyle: 'medium' }).format(new Date(iso))
}
