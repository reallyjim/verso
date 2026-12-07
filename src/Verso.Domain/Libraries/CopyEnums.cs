namespace Verso.Domain.Libraries;

// Stored as strings in the database and serialized as strings by the API.

public enum CopyCondition
{
    New,
    LikeNew,
    VeryGood,
    Good,
    Fair,
    Poor,
}

public enum ReadingStatus
{
    Unread,
    Reading,
    Read,
    DidNotFinish,
}
