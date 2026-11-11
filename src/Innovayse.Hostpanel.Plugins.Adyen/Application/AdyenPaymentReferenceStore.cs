using System.Globalization;
using Hostpanel.Sdk.Plugins.Store;
using Innovayse.Hostpanel.Plugins.Adyen.Domain;
using Innovayse.Hostpanel.Plugins.Adyen.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.Adyen.Application;

/// <summary>
/// Keeps the payment reference Adyen reports for each payment of this plugin, in the plugin's own store, so a refund
/// can find it. The host caps a plugin's store at a fixed number of keys and a write beyond the cap fails, so the
/// plugin bounds what it keeps: one key per payment, an index of those keys with the time each was recorded, an entry
/// removed when it is older than <see cref="Retention"/>, and no more than <see cref="MaxRecorded"/> entries at a time.
/// </summary>
/// <remarks>
/// The store has no compare and set and no transaction. Recording reads the index and the entry and then writes them,
/// so two deliveries of the same notification at the same instant can both read nothing and both write. They write the
/// same reference, so nothing is lost. If Adyen reported two different references for one merchant reference at the
/// same instant, the later write would win, which the first reference rule cannot prevent; it holds exactly for
/// deliveries that follow one another, which is how Adyen sends them. A failure between the entry and the index leaves
/// one entry that no index lists; it is never found by age and costs one key.
/// </remarks>
internal sealed class AdyenPaymentReferenceStore
{
    /// <summary>
    /// The most payments recorded at a time. The host's cap is on keys, a thousand at the time of writing, and each
    /// payment takes one key beside the index, so this leaves the plugin room for the rest. The index text stays under
    /// 15 kilobytes.
    /// </summary>
    public const int MaxRecorded = 300;

    /// <summary>
    /// How long a payment reference is kept. Card schemes accept a refund for a few months after a payment, so a refund
    /// made later than this needs the payment reference from Adyen's Customer Area, which the plugin cannot take.
    /// </summary>
    public static readonly TimeSpan Retention = TimeSpan.FromDays(120);

    /// <summary>
    /// The store key of the index of recorded payments.
    /// </summary>
    private const string IndexKey = "adyen:psp-index";

    /// <summary>
    /// The separator between the digest and the time in a line of the index.
    /// </summary>
    private const char FieldSeparator = ';';

    /// <summary>
    /// The plugin's own store.
    /// </summary>
    private readonly IPluginStore _store;

    /// <summary>
    /// The clock the age of an entry is measured with.
    /// </summary>
    private readonly TimeProvider _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="AdyenPaymentReferenceStore"/> class.
    /// </summary>
    /// <param name="store">The plugin's own store.</param>
    /// <param name="clock">The clock the age of an entry is measured with.</param>
    public AdyenPaymentReferenceStore(IPluginStore store, TimeProvider clock)
    {
        _store = store;
        _clock = clock;
    }

    /// <summary>
    /// Records the payment reference of a payment, after removing the entries that are too old.
    /// </summary>
    /// <param name="merchantReference">The merchant reference of the payment, made by this plugin.</param>
    /// <param name="paymentReference">The payment reference Adyen reported.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>How the attempt ended.</returns>
    public async Task<AdyenRecordOutcome> RecordAsync(
        string merchantReference, string paymentReference, CancellationToken ct)
    {
        var now = _clock.GetUtcNow().ToUnixTimeSeconds();
        var entries = await ReadIndexAsync(ct);
        var kept = new List<(string Digest, long Seconds)>();
        foreach (var entry in entries)
        {
            if (now - entry.Seconds >= (long)Retention.TotalSeconds)
            {
                await _store.RemoveAsync(AdyenPaymentReferences.KeyOfDigest(entry.Digest), ct);
            }
            else
            {
                kept.Add(entry);
            }
        }

        var changed = kept.Count != entries.Count;
        var outcome = await RecordNewAsync(merchantReference, paymentReference, kept, now, ct);
        if (outcome == AdyenRecordOutcome.Recorded)
        {
            changed = true;
        }

        if (changed && kept.Count == 0)
        {
            await _store.RemoveAsync(IndexKey, ct);
        }
        else if (changed)
        {
            await _store.SetAsync(IndexKey, string.Join('\n', kept.Select(Format)), ct);
        }

        return outcome;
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
    /// Writes the entry of a payment unless it is there or the plugin holds as many as it records.
    /// </summary>
    /// <param name="merchantReference">The merchant reference of the payment.</param>
    /// <param name="paymentReference">The payment reference Adyen reported.</param>
    /// <param name="kept">The index after the old entries are gone; a new entry is added to it.</param>
    /// <param name="now">The time in seconds since the epoch.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>How the attempt ended.</returns>
    private async Task<AdyenRecordOutcome> RecordNewAsync(
        string merchantReference,
        string paymentReference,
        List<(string Digest, long Seconds)> kept,
        long now,
        CancellationToken ct)
    {
        var key = AdyenPaymentReferences.KeyFor(merchantReference);
        var earlier = await _store.GetAsync(key, ct);
        if (earlier is not null)
        {
            return string.Equals(earlier, paymentReference, StringComparison.Ordinal)
                ? AdyenRecordOutcome.AlreadyRecorded
                : AdyenRecordOutcome.Conflict;
        }

        if (kept.Count >= MaxRecorded)
        {
            return AdyenRecordOutcome.StoreFull;
        }

        await _store.SetAsync(key, paymentReference, ct);
        kept.Add((AdyenPaymentReferences.DigestOf(merchantReference), now));
        return AdyenRecordOutcome.Recorded;
    }

    /// <summary>
    /// Writes a line of the index.
    /// </summary>
    /// <param name="entry">The entry.</param>
    /// <returns>The digest, a separator and the time in seconds.</returns>
    private static string Format((string Digest, long Seconds) entry)
    {
        return entry.Digest + FieldSeparator + entry.Seconds.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Reads the index. A line that does not read is dropped.
    /// </summary>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The entries, oldest first.</returns>
    private async Task<List<(string Digest, long Seconds)>> ReadIndexAsync(CancellationToken ct)
    {
        var entries = new List<(string Digest, long Seconds)>();
        var text = await _store.GetAsync(IndexKey, ct);
        foreach (var line in (text ?? string.Empty).Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = line.Split(FieldSeparator);
            if (parts.Length == 2
                && parts[0].Length > 0
                && long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var seconds))
            {
                entries.Add((parts[0], seconds));
            }
        }

        return entries;
    }
}
