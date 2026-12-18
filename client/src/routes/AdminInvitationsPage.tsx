import { useState } from 'react'
import { useSearchParams } from 'react-router'
import type { components } from '@/api/generated/schema'
import { Pager } from '@/components/shared/Pager'
import { ErrorState, LoadingState } from '@/components/shared/PageStates'
import { InvitationTable } from '@/features/admin/components/InvitationTable'
import { InviteForm } from '@/features/admin/components/InviteForm'
import { InviteLink } from '@/features/admin/components/InviteLink'
import { useInvitationList } from '@/features/admin/hooks/useInvitations'
import { ADMIN_PAGE_SIZE } from '@/features/admin/hooks/useUsers'
import { readPage } from '@/features/admin/schemas'

type CreatedInvitation = components['schemas']['CreatedInvitation']

/**
 * Invitations (route "/admin/invitations", docs/SPEC.md 7): create one and copy its link, see who has
 * been invited, revoke a link that has not been used, and send an invitation again.
 */
export function AdminInvitationsPage() {
  const [searchParams] = useSearchParams()
  const page = readPage(searchParams)
  const invitations = useInvitationList(page)
  // The link of the invitation just created. Ephemeral UI state: the server never sends it again, and
  // it should disappear when the admin leaves the page.
  const [created, setCreated] = useState<CreatedInvitation | null>(null)

  return (
    <section aria-labelledby="invitations-heading" className="flex flex-col gap-6">
      <div>
        <h1 id="invitations-heading" className="font-heading text-2xl font-semibold">
          Invitations
        </h1>
        <p className="text-sm text-muted-foreground">
          Verso has no sign-up page: people join with a link you create here and send them.
        </p>
      </div>

      <div className="flex max-w-2xl flex-col gap-4">
        <InviteForm onCreated={setCreated} />
        {created && <InviteLink key={created.invitation.id} created={created} />}
      </div>

      <h2 className="font-heading text-lg font-semibold">Sent invitations</h2>
      {invitations.isPending ? (
        <LoadingState />
      ) : invitations.isError ? (
        <ErrorState message={invitations.error.message} onRetry={() => void invitations.refetch()} />
      ) : invitations.data.items.length === 0 ? (
        <p className="rounded-lg border border-dashed p-8 text-center text-muted-foreground">
          {page === 1 ? 'No invitations yet.' : 'There are no invitations on this page.'}
        </p>
      ) : (
        <>
          <InvitationTable invitations={invitations.data.items} onReinvited={setCreated} />
          <Pager page={page} totalPages={Math.ceil(invitations.data.total / ADMIN_PAGE_SIZE)} />
        </>
      )}
    </section>
  )
}
