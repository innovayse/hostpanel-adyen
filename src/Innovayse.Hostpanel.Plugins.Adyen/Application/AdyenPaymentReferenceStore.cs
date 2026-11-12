using Hostpanel.Sdk.Plugins.Store;
using Innovayse.Hostpanel.Plugins.Adyen.Domain;
using Innovayse.Hostpanel.Plugins.Adyen.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.Adyen.Application;

/// <summary>
/// Keeps the payment reference Adyen reports for each payment of this plugin, in the plugin's own store, so a refund
/// can find it. The Checkout API returns that reference neither when a payment link is read nor from any lookup by
/// merchant reference, so the plugin has to keep the one its webhook receives. Each payment is one entry, found by a
/// digest of the merchant reference. When the host's store is an <see cref="IPluginStoreAdvanced"/> the entry is
/// written by one atomic <see cref="IPluginStoreAdvanced.SetIfAbsentAsync"/> with a time to live of
/// <see cref="Retention"/>, so the host removes it when it expires, and the entries still alive are counted with
/// <see cref="IPluginStoreAdvanced.ListKeysAsync"/> to keep to <see cref="MaxRecorded"/>. A host without that
/// capability gets a plain write that never expires and is bounded by the host's own quota alone.
/// </summary>
/// <remarks>
/// The first reference recorded for a payment is the one kept. A delivery that cannot be recorded because the store is
/// full is reported as <see cref="AdyenRecordOutcome.StoreFull"/>, which the webhook answers 503, so Adyen delivers it
/// again once an entry has expired.
/// </remarks>
internal sealed class AdyenPaymentReferenceStore
{
    /// <summary>
    /// The most payments recorded at a time. It is the most keys the host lists in one call, which is what counting the
    /// live entries is limited to, and it leaves the host's key quota room for anything else the plugin stores.
    /// </summary>
    public const int MaxRecorded = PluginStoreLimits.MaxListLimit;

    /// <summary>
    /// How long a payment reference is kept: the longest time to live the host allows. It is the host's limit and not
    /// one of Adyen: a refund made later than this needs the payment reference from Adyen's Customer Area, which the
    /// plugin cannot take.
    /// </summary>
    public static readonly TimeSpan Retention = PluginStoreLimits.MaxTimeToLive;

    /// <summary>
    /// The plugin's own store.
    /// </summary>
    private readonly IPluginStore _store;

    /// <summary>
    /// Initializes a new instance of the <see cref="AdyenPaymentReferenceStore"/> class.
    /// </summary>
    /// <param name="store">The plugin's own store.</param>
    public AdyenPaymentReferenceStore(IPluginStore store)
    {
        _store = store;
    }

    /// <summary>
    /// Records the payment reference of a payment.
    /// </summary>
    /// <param name="merchantReference">The merchant reference of the payment, made by this plugin.</param>
    /// <param name="paymentReference">The payment reference Adyen reported.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>How the attempt ended.</returns>
    public async Task<AdyenRecordOutcome> RecordAsync(
        string merchantReference, string paymentReference, CancellationToken ct)
    {
        var key = AdyenPaymentReferences.KeyFor(merchantReference);
        var earlier = await _store.GetAsync(key, ct);
        if (earlier is not null)
        {
            return Decide(earlier, paymentReference);
        }

        if (_store is not IPluginStoreAdvanced advanced)
        {
            await _store.SetAsync(key, paymentReference, ct);
            return AdyenRecordOutcome.Recorded;
        }

        var live = await advanced.ListKeysAsync(AdyenPaymentReferences.KeyPrefix, MaxRecorded, ct);
        if (live.Count >= MaxRecorded)
        {
            return AdyenRecordOutcome.StoreFull;
        }

        // Another delivery of the same payment may have written the entry since it was read: the write then loses and
        // what won is compared.
        return await advanced.SetIfAbsentAsync(key, paymentReference, Retention, ct)
            ? AdyenRecordOutcome.Recorded
            : Decide(await _store.GetAsync(key, ct), paymentReference);
    }

    /// <summary>
    /// Finds the payment reference recorded for a payment.
    /// </summary>
    /// <param name="merchantReference">The merchant reference of the payment link.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The payment reference, or <see langword="null"/> when none is recorded.</returns>
    public async Task<string?> FindAsync(string merchantReference, CancellationToken ct)
    {
        return await _store.GetAsync(AdyenPaymentReferences.KeyFor(merchantReference), ct);
    }

    /// <summary>
    /// Decides what recording a payment comes to when a reference is already recorded for it.
    /// </summary>
    /// <param name="earlier">The reference already recorded for the payment, or <see langword="null"/>.</param>
    /// <param name="paymentReference">The payment reference Adyen reported.</param>
    /// <returns>
    /// <see cref="AdyenRecordOutcome.AlreadyRecorded"/> for the same reference, else
    /// <see cref="AdyenRecordOutcome.Conflict"/>.
    /// </returns>
    private static AdyenRecordOutcome Decide(string? earlier, string paymentReference)
    {
        return string.Equals(earlier, paymentReference, StringComparison.Ordinal)
            ? AdyenRecordOutcome.AlreadyRecorded
            : AdyenRecordOutcome.Conflict;
    }
}
