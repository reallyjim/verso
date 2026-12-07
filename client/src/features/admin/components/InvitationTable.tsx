import type { components } from '@/api/generated/schema'
import { ConfirmDialog } from '@/components/shared/ConfirmDialog'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from '@/components/ui/table'
import { useRevokeInvitation } from '@/features/admin/hooks/useInvitations'
import { formatDate, invitationStatusLabels, roleLabels } from '@/features/admin/schemas'
import { toast } from '@/lib/toast'

type InvitationSummary = components['schemas']['InvitationSummary']

export function InvitationTable({ invitations }: { invitations: InvitationSummary[] }) {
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
              {invitation.status === 'Pending' && <RevokeButton invitation={invitation} />}
            </TableCell>
          </TableRow>
        ))}
      </TableBody>
    </Table>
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
