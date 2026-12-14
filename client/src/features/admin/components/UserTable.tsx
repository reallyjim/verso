import type { components } from '@/api/generated/schema'
import { ConfirmDialog } from '@/components/shared/ConfirmDialog'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from '@/components/ui/table'
import { NativeSelect, NativeSelectOption } from '@/components/ui/native-select'
import { useChangeUserRole, useDisableUser, useEnableUser } from '@/features/admin/hooks/useUsers'
import { formatDate, roleLabels } from '@/features/admin/schemas'
import { toast } from '@/lib/toast'

type UserSummary = components['schemas']['UserSummary']
type UserRole = components['schemas']['UserRole']

const userRoles: UserRole[] = ['Viewer', 'Member', 'Admin']

interface UserTableProps {
  users: UserSummary[]
  /** The signed-in admin, who cannot disable their own account. */
  currentUserId: string
}

export function UserTable({ users, currentUserId }: UserTableProps) {
  return (
    <Table aria-label="Users">
      <TableHeader>
        <TableRow>
          <TableHead>Email</TableHead>
          <TableHead>Role</TableHead>
          <TableHead>Status</TableHead>
          <TableHead>Joined</TableHead>
          <TableHead>
            <span className="sr-only">Actions</span>
          </TableHead>
        </TableRow>
      </TableHeader>
      <TableBody>
        {users.map((user) => (
          <TableRow key={user.id}>
            <TableCell className="font-medium">
              {user.email}
              {user.id === currentUserId && (
                <Badge variant="outline" className="ml-2">
                  You
                </Badge>
              )}
            </TableCell>
            <TableCell>
              {user.id === currentUserId ? roleLabels[user.role] : <RoleSelect user={user} />}
            </TableCell>
            <TableCell>
              {user.disabledAt ? (
                <Badge variant="destructive">Disabled</Badge>
              ) : user.mustChangePassword ? (
                <Badge variant="secondary">Must change password</Badge>
              ) : (
                <Badge variant="secondary">Active</Badge>
              )}
            </TableCell>
            <TableCell>{formatDate(user.createdAt)}</TableCell>
            <TableCell className="text-right">
              {user.id !== currentUserId && <UserActions user={user} />}
            </TableCell>
          </TableRow>
        ))}
      </TableBody>
    </Table>
  )
}

/**
 * Changes one user's role. A plain <select> whose value comes from the server's data: choosing an option
 * sends the change, and the refetched list then shows the saved role (if the API refuses, for example for
 * the last admin, the list is unchanged and the select snaps back).
 */
function RoleSelect({ user }: { user: UserSummary }) {
  const changeRole = useChangeUserRole()

  return (
    <NativeSelect
      size="sm"
      aria-label={`Role for ${user.email}`}
      value={user.role}
      disabled={changeRole.isPending}
      onChange={(event) => {
        const role = event.target.value as UserRole // the options below are exactly the UserRole values
        changeRole.mutate(
          { id: user.id, role },
          {
            onSuccess: () =>
              toast({ title: 'Role changed', description: `${user.email} is now ${roleLabels[role]}.` }),
            onError: (error) =>
              toast({
                variant: 'destructive',
                title: 'Could not change the role',
                description: error.message,
              }),
          },
        )
      }}
    >
      {userRoles.map((role) => (
        <NativeSelectOption key={role} value={role}>
          {roleLabels[role]}
        </NativeSelectOption>
      ))}
    </NativeSelect>
  )
}

/** Disable (a destructive action, so it asks first) or enable one user. */
function UserActions({ user }: { user: UserSummary }) {
  const disable = useDisableUser()
  const enable = useEnableUser()

  if (user.disabledAt) {
    return (
      <Button
        type="button"
        variant="outline"
        size="sm"
        aria-label={`Enable ${user.email}`}
        disabled={enable.isPending}
        onClick={() =>
          enable.mutate(user.id, {
            onSuccess: () => toast({ title: 'User enabled', description: user.email }),
            onError: (error) =>
              toast({
                variant: 'destructive',
                title: 'Could not enable the user',
                description: error.message,
              }),
          })
        }
      >
        Enable
      </Button>
    )
  }

  return (
    <ConfirmDialog
      trigger={
        <Button type="button" variant="outline" size="sm" aria-label={`Disable ${user.email}`}>
          Disable
        </Button>
      }
      title={`Disable ${user.email}?`}
      description="They will be signed out and cannot sign in until you enable the account again. Their books are kept."
      confirmLabel="Disable"
      onConfirm={() =>
        disable.mutate(user.id, {
          onSuccess: () => toast({ title: 'User disabled', description: user.email }),
          onError: (error) =>
            toast({
              variant: 'destructive',
              title: 'Could not disable the user',
              description: error.message,
            }),
        })
      }
    />
  )
}
