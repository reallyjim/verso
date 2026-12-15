import { useSearchParams } from 'react-router'
import { Pager } from '@/components/shared/Pager'
import { ErrorState, LoadingState } from '@/components/shared/PageStates'
import { LibrarySection } from '@/features/admin/components/LibrarySection'
import { UserTable } from '@/features/admin/components/UserTable'
import { useLibraryList } from '@/features/admin/hooks/useLibraries'
import { ADMIN_PAGE_SIZE, useUserList } from '@/features/admin/hooks/useUsers'
import { readPage } from '@/features/admin/schemas'
import { useMe } from '@/features/auth/hooks/useMe'

/** Users (route "/admin/users", docs/SPEC.md 7): everyone with an account; disable or enable them. */
export function AdminUsersPage() {
  const [searchParams] = useSearchParams()
  const page = readPage(searchParams)
  const users = useUserList(page)
  const libraries = useLibraryList()
  const me = useMe().data

  return (
    <section aria-labelledby="users-heading" className="flex flex-col gap-4">
      <div>
        <h1 id="users-heading" className="font-heading text-2xl font-semibold">
          Users
        </h1>
        <p className="text-sm text-muted-foreground">
          A disabled user cannot sign in. New people join through an invitation, into your library. Move them
          to another library here.
        </p>
      </div>
      {users.isPending ? (
        <LoadingState />
      ) : users.isError ? (
        <ErrorState message={users.error.message} onRetry={() => void users.refetch()} />
      ) : users.data.items.length === 0 ? (
        <p className="text-muted-foreground">There are no users on this page.</p>
      ) : (
        <>
          <UserTable users={users.data.items} currentUserId={me?.id ?? ''} libraries={libraries.data ?? []} />
          <Pager page={page} totalPages={Math.ceil(users.data.total / ADMIN_PAGE_SIZE)} />
        </>
      )}
      <LibrarySection />
    </section>
  )
}
