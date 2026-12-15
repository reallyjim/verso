import type { operations } from '@/api/generated/schema'
import {
  actionKeys,
  entityTypeKeys,
  type ActivityAction,
  type ActivityEntityType,
} from '@/features/activity/labels'

type ActivityQuery = NonNullable<operations['ListActivity']['parameters']['query']>

/** The "user" filter value that means automatic actions (docs/SPEC.md 12.9). */
export const SYSTEM_USER = 'system'

export const ACTIVITY_PAGE_SIZE = 50

/**
 * The activity page's view state (docs/SPEC.md 12.9), all in the URL like the library's: filters and the
 * page. Pure functions, so they are tested without rendering anything.
 */
export interface ActivityView {
  /** A user's ID, or "system". */
  user?: string
  action?: ActivityAction
  entityType?: ActivityEntityType
  /** One book's history ("/admin/activity?entityId=...", linked from the book's detail page). */
  entityId?: string
  /** yyyy-MM-dd, first and last day to include. */
  from?: string
  to?: string
  page: number
}

const isDate = (value: string | null): value is string => value !== null && /^\d{4}-\d{2}-\d{2}$/.test(value)
const isGuid = (value: string | null): value is string =>
  value !== null && /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(value)

/** Reads the view from the URL. Anything unknown or malformed is dropped, so a bad link shows the whole log, not an error. */
export function readActivityView(params: URLSearchParams): ActivityView {
  const action = params.get('action')
  const entityType = params.get('entityType')
  const user = params.get('user')
  const page = Number(params.get('page') ?? 1)
  return {
    user: user === SYSTEM_USER || isGuid(user) ? user : undefined,
    action: actionKeys.find((a) => a === action),
    entityType: entityTypeKeys.find((t) => t === entityType),
    entityId: isGuid(params.get('entityId')) ? (params.get('entityId') ?? undefined) : undefined,
    from: isDate(params.get('from')) ? (params.get('from') ?? undefined) : undefined,
    to: isDate(params.get('to')) ? (params.get('to') ?? undefined) : undefined,
    page: Number.isInteger(page) && page >= 1 ? page : 1,
  }
}

/** Writes the view back, leaving out what is not set (and page 1), so URLs stay short. */
export function writeActivityView(view: ActivityView): URLSearchParams {
  const params = new URLSearchParams()
  if (view.user) params.set('user', view.user)
  if (view.action) params.set('action', view.action)
  if (view.entityType) params.set('entityType', view.entityType)
  if (view.entityId) params.set('entityId', view.entityId)
  if (view.from) params.set('from', view.from)
  if (view.to) params.set('to', view.to)
  if (view.page > 1) params.set('page', String(view.page))
  return params
}

/** The API request for a view. */
export function toActivityQuery(view: ActivityView): ActivityQuery {
  return {
    user: view.user,
    action: view.action,
    entityType: view.entityType,
    entityId: view.entityId,
    from: view.from,
    to: view.to,
    page: view.page,
    pageSize: ACTIVITY_PAGE_SIZE,
  }
}

/** True when any filter is set (the page number is not a filter). */
export const isFiltered = (view: ActivityView) =>
  Boolean(view.user ?? view.action ?? view.entityType ?? view.entityId ?? view.from ?? view.to)
