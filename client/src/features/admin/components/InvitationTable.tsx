import type { components } from '@/api/generated/schema'
import { ConfirmDialog } from '@/components/shared/ConfirmDialog'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from '@/components/ui/table'
import { useReinviteUser, useRevokeInvitation } from '@/features/admin/hooks/useInvitations'
import { formatDate, invitationStatusLabels, roleLabels } from '@/features/admin/schemas'
import { toast } from '@/lib/toast'

type InvitationSummary = components['schemas']['InvitationSummary']

type CreatedInvitation = components['schemas']['CreatedInvitation']

interface InvitationTableProps {
  invitations: InvitationSummary[]
  /** Called with the new invitation (and its one-time link) after one is sent again. */
  onReinvited: (created: CreatedInvitation) => void
}

export function InvitationTable({ invitations, onReinvited }: InvitationTableProps) {
  return (
    <Table aria-label="Invitations">
      <TableHeader>
        <TableRow>
          <TableHead>Email</TableHead>
          <TableHead>Role</TableHead>
          <TableHead>Status</TableHead>
          <TableHead>Created</TableHead>
          <TableHead>Expires</TableHead>
          <TableHead>
            <span className="sr-only">Actions</span>
          </TableHead>
        </TableRow>
      </TableHeader>
      <TableBody>
        {invitations.map((invitation) => (
          <TableRow key={invitation.id}>
            <TableCell className="font-medium">{invitation.email}</TableCell>
            <TableCell>{roleLabels[invitation.role]}</TableCell>
            <TableCell>
              <Badge variant={invitation.status === 'Pending' ? 'default' : 'secondary'}>
                {invitationStatusLabels[invitation.status]}
              </Badge>
            </TableCell>
            <TableCell>{formatDate(invitation.createdAt)}</TableCell>
            <TableCell>{invitation.status === 'Pending' ? formatDate(invitation.expiresAt) : '—'}</TableCell>
            <TableCell className="text-right">
              <div className="flex justify-end gap-2">
                {invitation.status !== 'Accepted' && (
                  <ReinviteButton invitation={invitation} onReinvited={onReinvited} />
                )}
                {invitation.status === 'Pending' && <RevokeButton invitation={invitation} />}
              </div>
            </TableCell>
          </TableRow>
        ))}
      </TableBody>
    </Table>
  )
}

/**
 * "Send again": a new invitation for the same address, role and library, for a link that was lost, has
 * expired or was revoked. A pending invitation's current link stops working, so that one asks first.
 */
function ReinviteButton({
  invitation,
  onReinvited,
}: {
  invitation: InvitationSummary
  onReinvited: (created: CreatedInvitation) => void
}) {
  const reinvite = useReinviteUser()
  const send = () =>
    reinvite.mutate(invitation.id, {
      onSuccess: onReinvited,
      onError: (error) =>
        toast({
          variant: 'destructive',
          title: 'Could not send the invitation again',
          description: error.message,
        }),
    })
  const button = (
    <Button
      type="button"
      variant="outline"
      size="sm"
      disabled={reinvite.isPending}
      aria-label={`Re-invite ${invitation.email}`}
      onClick={invitation.status === 'Pending' ? undefined : send}
    >
      Re-invite
    </Button>
  )

  return invitation.status === 'Pending' ? (
    <ConfirmDialog
      trigger={button}
      title={`Send ${invitation.email} a new invitation?`}
      description="A new link is created, and the current one stops working."
      confirmLabel="Send new invitation"
      onConfirm={send}
    />
  ) : (
    button
  )
}

function RevokeButton({ invitation }: { invitation: InvitationSummary }) {
  const revoke = useRevokeInvitation()
  return (
    <ConfirmDialog
      trigger={
        <Button
          type="button"
          variant="outline"
          size="sm"
          aria-label={`Revoke invitation for ${invitation.email}`}
        >
          Revoke
        </Button>
      }
      title={`Revoke the invitation for ${invitation.email}?`}
      description="The link stops working. You can invite them again later."
      confirmLabel="Revoke"
      onConfirm={() =>
        revoke.mutate(invitation.id, {
          onSuccess: () => toast({ title: 'Invitation revoked', description: invitation.email }),
          onError: (error) =>
            toast({
              variant: 'destructive',
              title: 'Could not revoke the invitation',
              description: error.message,
            }),
        })
      }
    />
  )
}
