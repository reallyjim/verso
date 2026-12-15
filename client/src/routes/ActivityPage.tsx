import { ActivityFilters } from '@/features/activity/components/ActivityFilters'
import { ActivityTable } from '@/features/activity/components/ActivityTable'
import { ACTIVITY_PAGE_SIZE, isFiltered } from '@/features/activity/activity-view'
import { useActivityList } from '@/features/activity/hooks/useActivity'
import { useActivityView } from '@/features/activity/hooks/useActivityView'
import { ErrorState, LoadingState } from '@/components/shared/PageStates'
import { Pager } from '@/components/shared/Pager'
import { cn } from '@/lib/utils'

/**
 * Activity log (route "/admin/activity", docs/SPEC.md 12.9): who changed what and when, newest first.
 * Admins only. The filters and the page number are view state, so they live in the URL, and the book
 * detail page's "History" link is just a URL with `entityId` set.
 */
export function ActivityPage() {
  const { view, update, clear } = useActivityView()
  const activity = useActivityList(view)

  return (
    <section aria-labelledby="activity-heading" className="flex flex-col gap-4">
      <div>
        <h1 id="activity-heading" className="font-heading text-2xl font-semibold">
          Activity
        </h1>
        <p className="text-sm text-muted-foreground">
          Who changed what, and when, in this library. Automatic actions are shown as System.
        </p>
      </div>

      <ActivityFilters view={view} onChange={update} onClear={clear} />
      {view.entityId && <p className="text-sm">Showing the history of one book.</p>}

      {activity.isPending ? (
        <LoadingState label="Loading the activity log…" />
      ) : activity.isError ? (
        <ErrorState message={activity.error.message} onRetry={() => void activity.refetch()} />
      ) : activity.data.items.length === 0 ? (
        <div className="rounded-lg border border-dashed p-10 text-center">
          <h2 className="font-heading text-lg font-semibold">
            {isFiltered(view) ? 'No matching activity' : 'Nothing has happened yet'}
          </h2>
          <p className="text-muted-foreground">
            {isFiltered(view)
              ? 'Try other filters.'
              : 'Changes to books, users and invitations show up here.'}
          </p>
        </div>
      ) : (
        <div className={cn('flex flex-col gap-4', activity.isPlaceholderData && 'opacity-60')}>
          <ActivityTable items={activity.data.items} />
          <Pager page={view.page} totalPages={Math.ceil(activity.data.total / ACTIVITY_PAGE_SIZE)} />
        </div>
      )}
    </section>
  )
}
