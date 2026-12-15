import type { components } from '@/api/generated/schema'
import { ConfirmDialog } from '@/components/shared/ConfirmDialog'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from '@/components/ui/table'
import { NativeSelect, NativeSelectOption } from '@/components/ui/native-select'
import { useMoveUser } from '@/features/admin/hooks/useLibraries'
import { useChangeUserRole, useDisableUser, useEnableUser } from '@/features/admin/hooks/useUsers'
import { formatDate, roleLabels } from '@/features/admin/schemas'
import { toast } from '@/lib/toast'

type UserSummary = components['schemas']['UserSummary']
type UserRole = components['schemas']['UserRole']
type LibrarySummary = components['schemas']['LibrarySummary']

const userRoles: UserRole[] = ['Viewer', 'Member', 'Admin']

interface UserTableProps {
  users: UserSummary[]
  /** The signed-in admin, who cannot disable their own account. */
  currentUserId: string
  /** The libraries a user can be moved to. */
  libraries: LibrarySummary[]
}

export function UserTable({ users, currentUserId, libraries }: UserTableProps) {
  return (
    <Table aria-label="Users">
      <TableHeader>
        <TableRow>
          <TableHead>Email</TableHead>
          <TableHead>Role</TableHead>
          <TableHead>Library</TableHead>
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
              {user.id === currentUserId ? (
                (user.libraryName ?? '—')
              ) : (
                <LibrarySelect user={user} libraries={libraries} />
              )}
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

/** Moves one user to another library, the same way RoleSelect changes a role: the saved value comes back from the server. */
function LibrarySelect({ user, libraries }: { user: UserSummary; libraries: LibrarySummary[] }) {
  const move = useMoveUser()

  return (
    <NativeSelect
      size="sm"
      aria-label={`Library for ${user.email}`}
      value={user.libraryId ?? ''}
      disabled={move.isPending}
      onChange={(event) => {
        const libraryId = event.target.value
        const name = libraries.find((library) => library.id === libraryId)?.name ?? 'the library'
        move.mutate(
          { id: user.id, libraryId },
          {
            onSuccess: () => toast({ title: 'User moved', description: `${user.email} is now in ${name}.` }),
            onError: (error) =>
              toast({ variant: 'destructive', title: 'Could not move the user', description: error.message }),
          },
        )
      }}
    >
      {user.libraryId === null && (
        <NativeSelectOption value="" disabled>
          No library
        </NativeSelectOption>
      )}
      {libraries.map((library) => (
        <NativeSelectOption key={library.id} value={library.id}>
          {library.name}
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
