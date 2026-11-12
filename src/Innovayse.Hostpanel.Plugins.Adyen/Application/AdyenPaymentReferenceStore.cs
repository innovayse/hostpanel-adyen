using System.Globalization;
using Hostpanel.Sdk.Plugins.Store;
using Innovayse.Hostpanel.Plugins.Adyen.Domain;
using Innovayse.Hostpanel.Plugins.Adyen.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.Adyen.Application;

/// <summary>
/// Keeps the payment reference Adyen reports for each payment of this plugin, in the plugin's own store, so a refund
/// can find it. The Checkout API returns that reference neither when a payment link is read nor from any lookup by
/// merchant reference, so the plugin has to keep the one its webhook receives. The host caps a plugin's store at a
/// fixed number of keys and a write beyond the cap fails, and the store has no listing and no expiry, so the plugin
/// bounds what it keeps: one key per payment, found by a digest of the merchant reference, an index of those digests
/// with the time each was recorded, an entry removed when it is older than <see cref="Retention"/> (at most
/// <see cref="MaxRemovalsPerRecording"/> per recording, the rest by later ones), and no more than
/// <see cref="MaxRecorded"/> entries at a time. That is a throughput of <see cref="MaxRecorded"/> payments per
/// <see cref="Retention"/> on average; a busier merchant fills the store and has the webhook answered 503.
/// </summary>
/// <remarks>
/// The store has no compare and set and no transaction, so the one shared value, the index, is changed by one writer at
/// a time: <see cref="RecordAsync"/> holds a process wide lock from the first read of the index to the last write. That
/// covers any number of deliveries that arrive at once inside one process, and the plugin assumes one host process
/// loads it. If two processes ran against one store, two recordings at the same instant could each rewrite the index
/// from the same read and one line would be lost; the entry it names would still be found by a refund, but would never
/// age out and would keep one key. The first reference recorded for a payment is the one kept, on the same assumption.
/// A write is ordered so that a failure never leaves an entry nothing lists: an entry is written after the index that
/// names it, and an entry is removed before the index stops naming it. A failure between the two leaves a listed
/// payment without an entry, which counts toward the ceiling until it ages out or the delivery is repeated and writes
/// the entry. A line of the index that does not read does not lose an entry: when its digest reads and its time does
/// not, the entry is kept and given the current time, so it ages out later; a line with no digest names nothing this
/// plugin wrote.
/// </remarks>
internal sealed class AdyenPaymentReferenceStore
{
    /// <summary>
    /// The most payments recorded at a time. The host's default cap is a thousand keys per scope, and each payment
    /// takes one key beside the index key, so this leaves the plugin about a hundred keys of room. The index text then
    /// holds at most 900 lines of 44 characters, about 40 thousand characters, under the 65536 the host allows a value.
    /// </summary>
    public const int MaxRecorded = 900;

    /// <summary>
    /// How long a payment reference is kept. It is the plugin's own choice, made to fit <see cref="MaxRecorded"/>
    /// payments into the host's key cap, and not a limit of Adyen: a refund made later than this needs the payment
    /// reference from Adyen's Customer Area, which the plugin cannot take.
    /// </summary>
    public static readonly TimeSpan Retention = TimeSpan.FromDays(120);

    /// <summary>
    /// The most aged entries one recording removes. Each removal is a call to the store inside the single writer, so a
    /// burst of entries that age out together is cleared over several recordings instead of holding up one webhook
    /// delivery; an aged entry that is left is removed by a later recording.
    /// </summary>
    public const int MaxRemovalsPerRecording = 50;

    /// <summary>
    /// The store key of the index of recorded payments.
    /// </summary>
    private const string IndexKey = "adyen:psp-index";

    /// <summary>
    /// The separator between the digest and the time in a line of the index.
    /// </summary>
    private const char FieldSeparator = ';';

    /// <summary>
    /// The separator between the lines of the index.
    /// </summary>
    private const char LineSeparator = '\n';

    /// <summary>
    /// The one writer: held from the first read of the index to the last write, so two recordings never rewrite the
    /// index from the same read. It is static because the host may build the gateway, and with it this store, more than
    /// once while the plugin is loaded.
    /// </summary>
    private static readonly SemaphoreSlim Writer = new(1, 1);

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
        await Writer.WaitAsync(ct);
        try
        {
            return await RecordExclusivelyAsync(merchantReference, paymentReference, ct);
        }
        catch (PluginStoreQuotaException)
        {
            // The host refused a new key past its quota: the delivery is answered 503 like a full ceiling.
            return AdyenRecordOutcome.StoreFull;
        }
        finally
        {
            Writer.Release();
    }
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
    /// Writes a line of the index.
    /// </summary>
    /// <param name="entry">The entry.</param>
    /// <returns>The digest, a separator and the time in seconds.</returns>
    private static string Format((string Digest, long Seconds) entry)
    {
        return entry.Digest + FieldSeparator + entry.Seconds.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Writes the index text of a list of entries.
    /// </summary>
    /// <param name="entries">The entries, oldest first.</param>
    /// <returns>The lines, one per entry.</returns>
    private static string Serialize(List<(string Digest, long Seconds)> entries)
    {
        return string.Join(LineSeparator, entries.Select(Format));
    }

    /// <summary>
    /// Reads the index text. A line with no readable digest names nothing this plugin wrote and is dropped; a line with
    /// a readable digest and no readable time keeps its entry, which is given the current time.
    /// </summary>
    /// <param name="text">The index text; empty when there is none.</param>
    /// <param name="now">The current time in seconds since the epoch.</param>
    /// <returns>The entries, oldest first.</returns>
    private static List<(string Digest, long Seconds)> Parse(string text, long now)
    {
        var entries = new List<(string Digest, long Seconds)>();
        var positions = new Dictionary<string, int>();
        foreach (var line in text.Split(LineSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = line.Split(FieldSeparator);
            if (!AdyenPaymentReferences.IsDigest(parts[0]))
            {
                continue;
            }

            var seconds = now;
            var isTimeRead = parts.Length == 2
                && long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out seconds);
            if (!isTimeRead)
            {
                seconds = now;
            }

            // A payment is listed once; if a damaged index names it twice, the older time stands.
            if (positions.TryGetValue(parts[0], out var position))
            {
                entries[position] = (parts[0], Math.Min(entries[position].Seconds, seconds));
            }
            else
            {
                positions[parts[0]] = entries.Count;
                entries.Add((parts[0], seconds));
            }
        }

        return entries;
    }

    /// <summary>
    /// Records a payment while the caller holds the writer.
    /// </summary>
    /// <param name="merchantReference">The merchant reference of the payment.</param>
    /// <param name="paymentReference">The payment reference Adyen reported.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>How the attempt ended.</returns>
    private async Task<AdyenRecordOutcome> RecordExclusivelyAsync(
        string merchantReference, string paymentReference, CancellationToken ct)
    {
        var now = _clock.GetUtcNow().ToUnixTimeSeconds();
        var digest = AdyenPaymentReferences.DigestOf(merchantReference);
        var key = AdyenPaymentReferences.KeyOfDigest(digest);
        var text = await _store.GetAsync(IndexKey, ct) ?? string.Empty;
        var kept = await RemoveAgedEntriesAsync(Parse(text, now), now, ct);

        var earlier = await _store.GetAsync(key, ct);
        var listed = kept.Exists(entry => entry.Digest == digest);
        var outcome = Decide(earlier, paymentReference, listed, kept.Count);
        if (outcome != AdyenRecordOutcome.StoreFull && !listed)
        {
            kept.Add((digest, now));
        }

        // The index is written before the entry it names, so a failed write of the index leaves no entry nothing lists.
        await WriteIndexAsync(text, kept, ct);
        if (outcome == AdyenRecordOutcome.Recorded)
        {
            await WriteEntryAsync(key, paymentReference, ct);
        }

        return outcome;
    }

    /// <summary>
    /// Decides what recording a payment comes to, from what is already known about it.
    /// </summary>
    /// <param name="earlier">The reference already recorded for the payment, or <see langword="null"/>.</param>
    /// <param name="paymentReference">The payment reference Adyen reported.</param>
    /// <param name="listed">Whether the index already lists the payment.</param>
    /// <param name="listedCount">How many payments the index lists, after the old ones are gone.</param>
    /// <returns>The outcome the recording will have.</returns>
    private static AdyenRecordOutcome Decide(string? earlier, string paymentReference, bool listed, int listedCount)
    {
        if (earlier is not null)
        {
            return string.Equals(earlier, paymentReference, StringComparison.Ordinal)
                ? AdyenRecordOutcome.AlreadyRecorded
                : AdyenRecordOutcome.Conflict;
        }

        return !listed && listedCount >= MaxRecorded ? AdyenRecordOutcome.StoreFull : AdyenRecordOutcome.Recorded;
    }

    /// <summary>
    /// Removes the entries older than <see cref="Retention"/>, at most <see cref="MaxRemovalsPerRecording"/> of them.
    /// The entry goes before the index stops naming it, so a failure in between leaves a line that names nothing, never
    /// an entry that nothing names. An aged entry beyond the cap stays listed and goes with a later recording.
    /// </summary>
    /// <param name="entries">The entries of the index, oldest first.</param>
    /// <param name="now">The current time in seconds since the epoch.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The entries that stay: the young ones and the aged ones left for a later recording.</returns>
    private async Task<List<(string Digest, long Seconds)>> RemoveAgedEntriesAsync(
        List<(string Digest, long Seconds)> entries, long now, CancellationToken ct)
    {
        var kept = new List<(string Digest, long Seconds)>();
        var removed = 0;
        foreach (var entry in entries)
        {
            if (removed < MaxRemovalsPerRecording && now - entry.Seconds >= (long)Retention.TotalSeconds)
            {
                await _store.RemoveAsync(AdyenPaymentReferences.KeyOfDigest(entry.Digest), ct);
                removed++;
            }
            else
            {
                kept.Add(entry);
            }
        }

        return kept;
    }

    /// <summary>
    /// Writes the entry of a payment. A store with the advanced capabilities writes it only if none exists, with no
    /// time to live, because the entry is removed by the index and not by the host; any other store gets a plain write.
    /// </summary>
    /// <param name="key">The store key of the payment.</param>
    /// <param name="paymentReference">The payment reference Adyen reported.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the entry is written.</returns>
    private async Task WriteEntryAsync(string key, string paymentReference, CancellationToken ct)
    {
        if (_store is IPluginStoreAdvanced advanced)
        {
            await advanced.SetIfAbsentAsync(key, paymentReference, null, ct);
            return;
        }

        await _store.SetAsync(key, paymentReference, ct);
    }

    /// <summary>
    /// Writes the index when it differs from what was read. The index always lists the payment being recorded, so it is
    /// never empty here and never has to be removed.
    /// </summary>
    /// <param name="before">The index text as it was read.</param>
    /// <param name="entries">The entries the index is to list.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the store holds the index.</returns>
    private async Task WriteIndexAsync(string before, List<(string Digest, long Seconds)> entries, CancellationToken ct)
    {
        var after = Serialize(entries);
        if (!string.Equals(before, after, StringComparison.Ordinal))
        {
            await _store.SetAsync(IndexKey, after, ct);
        }
    }
}
