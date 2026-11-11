namespace Innovayse.Hostpanel.Plugins.Adyen.Domain.Enums;

/// <summary>
/// How an attempt to record the payment reference of a payment ended. Values start at 1.
/// </summary>
internal enum AdyenRecordOutcome
{
    /// <summary>
    /// The reference was new and is now recorded.
    /// </summary>
    Recorded = 1,

    /// <summary>
    /// The same reference was already recorded for the payment; nothing was written.
    /// </summary>
    AlreadyRecorded = 2,

    /// <summary>
    /// Another reference was already recorded for the payment, which stays; nothing was written.
    /// </summary>
    Conflict = 3,

    /// <summary>
    /// The plugin already holds as many payments as it records, so the reference was not recorded.
    /// </summary>
    StoreFull = 4,
}
