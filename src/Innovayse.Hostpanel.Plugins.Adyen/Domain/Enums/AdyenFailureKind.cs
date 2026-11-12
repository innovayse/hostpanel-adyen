namespace Innovayse.Hostpanel.Plugins.Adyen.Domain.Enums;

/// <summary>
/// Why a call or a request was refused, carried by the exceptions of this plugin so that a caller and a test can tell
/// the cases apart without reading a message. Values start at 1.
/// </summary>
internal enum AdyenFailureKind
{
    /// <summary>
    /// A setting the active mode needs is empty.
    /// </summary>
    SettingMissing = 1,

    /// <summary>
    /// A setting holds something that cannot be used, such as a key that cannot be sent or an unknown mode.
    /// </summary>
    SettingInvalid = 2,

    /// <summary>
    /// The same API key is saved for both modes, so the environments could not be told apart.
    /// </summary>
    SameKeyForBothModes = 3,

    /// <summary>
    /// The currency is not one this plugin charges in.
    /// </summary>
    UnsupportedCurrency = 4,

    /// <summary>
    /// Adyen does not know the payment in this mode but knows it in the other one.
    /// </summary>
    OtherModeHasPayment = 5,

    /// <summary>
    /// An answer names another payment link than the one that was asked about.
    /// </summary>
    AnswerForAnotherLink = 6,

    /// <summary>
    /// The payment link is not paid, so it cannot be refunded.
    /// </summary>
    LinkNotPaid = 7,

    /// <summary>
    /// The payment link holds no amount that can be read exactly.
    /// </summary>
    AmountUnreadable = 8,

    /// <summary>
    /// A refund would pass what the payment link was paid for.
    /// </summary>
    RefundExceedsPayment = 9,

    /// <summary>
    /// The payment link carries no merchant reference, so its payment cannot be found.
    /// </summary>
    LinkWithoutReference = 10,

    /// <summary>
    /// The webhook has not recorded the payment reference a refund needs.
    /// </summary>
    PaymentReferenceMissing = 11,

    /// <summary>
    /// The call timed out.
    /// </summary>
    Timeout = 12,

    /// <summary>
    /// The connection to Adyen failed.
    /// </summary>
    ConnectionFailed = 13,

    /// <summary>
    /// Adyen answered with a failure status other than a rate limit or a server failure.
    /// </summary>
    HttpStatus = 14,

    /// <summary>
    /// A success answer was unreadable, too large or not the JSON the call promises.
    /// </summary>
    UnreadableAnswer = 15,

    /// <summary>
    /// The answer came from another host than the one that was called, for example after a redirect.
    /// </summary>
    RedirectedAway = 16,

    /// <summary>
    /// A created link has no id or its page is not an Adyen page.
    /// </summary>
    LinkNotUsable = 17,

    /// <summary>
    /// Adyen did not confirm that the payment link is expired.
    /// </summary>
    ExpireNotConfirmed = 18,

    /// <summary>
    /// Adyen did not accept the refund request.
    /// </summary>
    RefundNotAccepted = 19,

    /// <summary>
    /// The payment is older than the plugin keeps a payment reference for, so the reference is gone and the refund
    /// cannot be made from here.
    /// </summary>
    PaymentReferenceExpired = 20,

    /// <summary>
    /// Adyen answered that too many calls were made (HTTP 429), so the call can be repeated later.
    /// </summary>
    RateLimited = 21,

    /// <summary>
    /// Adyen answered with a server failure status (HTTP 500 and above), so the call can be repeated later.
    /// </summary>
    ServerError = 22,
}
