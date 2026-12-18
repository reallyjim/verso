namespace Verso.Domain.Activity;

// Stored as strings in the database and serialized as strings by the API (docs/SPEC.md 12.9).

/// <summary>What happened. One value per event listed in docs/SPEC.md 12.9.</summary>
public enum ActivityAction
{
    CopyAdded,
    CopyEdited,
    CopyTrashed,
    CopyRestored,
    CopyDeletedForever,
    CopyPhotoSet,
    CopyPhotoRemoved,
    CopySignatureImageSet,
    CopySignatureImageRemoved,
    CopiesAddedInBulk,
    TrashEmptied,
    TrashPurged,
    EditionCreated,
    EditionEdited,
    EditionCoverRefreshed,
    Exported,
    InvitationCreated,
    InvitationRevoked,
    InvitationAccepted,
    UserRoleChanged,
    UserDisabled,
    UserEnabled,
    AdminBootstrapped,
    LibraryCreated,
    LibraryRenamed,
    LibraryDeleted,
    TagRenamed,
    TagsMerged,
    TagDeleted,
    DuplicatesDismissed,
    DuplicateDismissalUndone,
    UserMovedToLibrary,
    ActivityPurged,
}

/// <summary>What the entry is about, for filtering and for linking to the thing.</summary>
public enum ActivityEntityType
{
    Copy,
    Edition,
    Invitation,
    User,
    Library,
    Tag,
}
