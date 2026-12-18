import type { components } from '@/api/generated/schema'

export type ActivityAction = components['schemas']['ActivityAction']
export type ActivityEntityType = components['schemas']['ActivityEntityType']

/** Every action, in the order the filter lists them, with the words the page uses (docs/SPEC.md 12.9). */
export const actionLabels: Record<ActivityAction, string> = {
  CopyAdded: 'Book added',
  CopyEdited: 'Book edited',
  CopyTrashed: 'Moved to Trash',
  CopyRestored: 'Restored from Trash',
  CopyDeletedForever: 'Deleted forever',
  CopyPhotoSet: 'Photo uploaded',
  CopyPhotoRemoved: 'Photo removed',
  CopySignatureImageSet: 'Signature image added',
  CopySignatureImageRemoved: 'Signature image removed',
  CopiesAddedInBulk: 'Bulk add',
  TrashEmptied: 'Trash emptied',
  TrashPurged: 'Trash purged',
  EditionCreated: 'Edition created',
  EditionEdited: 'Edition edited',
  EditionCoverRefreshed: 'Cover refreshed',
  Exported: 'Export',
  InvitationCreated: 'Invitation created',
  InvitationRevoked: 'Invitation revoked',
  InvitationAccepted: 'Invitation accepted',
  UserRoleChanged: 'Role changed',
  UserDisabled: 'User disabled',
  UserEnabled: 'User enabled',
  AdminBootstrapped: 'First admin created',
  LibraryCreated: 'Library created',
  LibraryRenamed: 'Library renamed',
  LibraryDeleted: 'Library deleted',
  TagRenamed: 'Tag renamed',
  TagsMerged: 'Tags merged',
  TagDeleted: 'Tag deleted',
  DuplicatesDismissed: 'Marked as not duplicates',
  DuplicateDismissalUndone: 'Not-duplicates undone',
  UserMovedToLibrary: 'User moved',
  ActivityPurged: 'Old entries removed',
}

export const actionKeys = Object.keys(actionLabels) as ActivityAction[]

export const entityTypeLabels: Record<ActivityEntityType, string> = {
  Copy: 'Books',
  Edition: 'Editions',
  Invitation: 'Invitations',
  User: 'Users',
  Library: 'Libraries',
  Tag: 'Tags',
}

export const entityTypeKeys = Object.keys(entityTypeLabels) as ActivityEntityType[]
