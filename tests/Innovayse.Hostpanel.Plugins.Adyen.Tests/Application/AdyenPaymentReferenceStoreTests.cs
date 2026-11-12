using Hostpanel.Sdk.Plugins.Store;
using Innovayse.Hostpanel.Plugins.Adyen.Application;
using Innovayse.Hostpanel.Plugins.Adyen.Domain;
using Innovayse.Hostpanel.Plugins.Adyen.Domain.Enums;
using Innovayse.Hostpanel.Plugins.Adyen.Tests.Support;
using Microsoft.Extensions.Time.Testing;

namespace Innovayse.Hostpanel.Plugins.Adyen.Tests.Application;

/// <summary>
/// What the plugin keeps in its store: one entry per payment of its own, an index that lets old entries go, a ceiling
/// below the host's quota, and a write order and a single writer that keep the entries and the index in step.
/// </summary>
public sealed class AdyenPaymentReferenceStoreTests
{
    /// <summary>
    /// The store key of the index, as the plugin writes it.
    /// </summary>
    private const string IndexKey = "adyen:psp-index";

    /// <summary>
    /// The most characters the host allows in one stored value.
    /// </summary>
    private const int HostMaxValueLength = 65536;

    /// <summary>
    /// The number of keys the host allows by default.
    /// </summary>
    private const int HostDefaultMaxKeys = 1000;

    /// <summary>
    /// The store the plugin writes to.
    /// </summary>
    private readonly FakePluginStore _store = new();

    /// <summary>
    /// The clock the age of an entry is measured with.
    /// </summary>
    private readonly FakeTimeProvider _clock = new(AdyenSamples.ClockStart);

    /// <summary>
    /// Builds the merchant reference of the nth payment.
    /// </summary>
    /// <param name="number">The number.</param>
    /// <returns>The merchant reference.</returns>
    private static string ReferenceOf(int number)
    {
        return AdyenPaymentReferences.ForOrder("INV-" + number);
    }

    /// <summary>
    /// Gets the time the clock starts at, in seconds since the epoch.
    /// </summary>
    /// <returns>The seconds.</returns>
    private static long StartSeconds()
    {
        return AdyenSamples.ClockStart.ToUnixTimeSeconds();
    }

    /// <summary>
    /// Builds the object under test over the store and the clock.
    /// </summary>
    /// <returns>The reference store.</returns>
    private AdyenPaymentReferenceStore Create()
    {
        return new AdyenPaymentReferenceStore(_store, _clock);
    }

    /// <summary>
    /// A new payment is recorded under its own key and listed in the index with the time.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RecordAsync_ANewPayment_WritesItsEntryAndTheIndex()
    {
        var outcome = await Create().RecordAsync(ReferenceOf(1), "psp-1", CancellationToken.None);

        Assert.Equal(AdyenRecordOutcome.Recorded, outcome);
        Assert.Equal("psp-1", _store.Values[AdyenPaymentReferences.KeyFor(ReferenceOf(1))]);
        Assert.Equal($"{AdyenPaymentReferences.DigestOf(ReferenceOf(1))};{StartSeconds()}", _store.Values[IndexKey]);
        Assert.Equal(2, _store.Values.Count);
    }

    /// <summary>
    /// The index that names an entry is written before the entry, so a failed write never leaves an entry nothing
    /// lists.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RecordAsync_ANewPayment_WritesTheIndexBeforeTheEntry()
    {
        await Create().RecordAsync(ReferenceOf(1), "psp-1", CancellationToken.None);

        Assert.Equal(
            new[] { "set " + IndexKey, "set " + AdyenPaymentReferences.KeyFor(ReferenceOf(1)) },
            _store.Operations);
    }

    /// <summary>
    /// The recorded reference is found again, and a payment never recorded is not found.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task FindAsync_ARecordedAndAnUnknownPayment_FindsOnlyTheRecordedOne()
    {
        var references = Create();
        await references.RecordAsync(ReferenceOf(1), "psp-1", CancellationToken.None);

        Assert.Equal("psp-1", await references.FindAsync(ReferenceOf(1), CancellationToken.None));
        Assert.Null(await references.FindAsync(ReferenceOf(2), CancellationToken.None));
    }

    /// <summary>
    /// The same reference again writes nothing, and another reference for the same payment never replaces the first.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RecordAsync_ThePaymentAgain_WritesNothingAndKeepsTheFirstReference()
    {
        var references = Create();
        await references.RecordAsync(ReferenceOf(1), "psp-1", CancellationToken.None);
        var writes = _store.Writes;

        var same = await references.RecordAsync(ReferenceOf(1), "psp-1", CancellationToken.None);
        var other = await references.RecordAsync(ReferenceOf(1), "psp-OTHER", CancellationToken.None);

        Assert.Equal(AdyenRecordOutcome.AlreadyRecorded, same);
        Assert.Equal(AdyenRecordOutcome.Conflict, other);
        Assert.Equal(writes, _store.Writes);
        Assert.Equal("psp-1", await references.FindAsync(ReferenceOf(1), CancellationToken.None));
    }

    /// <summary>
    /// An entry older than the retention is removed, with its line of the index, the next time a payment is recorded.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RecordAsync_AnEntryOlderThanTheRetention_IsRemovedWithItsIndexLine()
    {
        var references = Create();
        await references.RecordAsync(ReferenceOf(1), "psp-1", CancellationToken.None);
        _clock.Advance(AdyenPaymentReferenceStore.Retention - TimeSpan.FromSeconds(1));
        await references.RecordAsync(ReferenceOf(2), "psp-2", CancellationToken.None);
        Assert.Equal("psp-1", await references.FindAsync(ReferenceOf(1), CancellationToken.None));

        _clock.Advance(TimeSpan.FromSeconds(1));
        await references.RecordAsync(ReferenceOf(3), "psp-3", CancellationToken.None);

        Assert.Null(await references.FindAsync(ReferenceOf(1), CancellationToken.None));
        Assert.Equal("psp-2", await references.FindAsync(ReferenceOf(2), CancellationToken.None));
        Assert.Equal("psp-3", await references.FindAsync(ReferenceOf(3), CancellationToken.None));
        Assert.DoesNotContain(
            AdyenPaymentReferences.DigestOf(ReferenceOf(1)), _store.Values[IndexKey], StringComparison.Ordinal);
        Assert.Equal(3, _store.Values.Count);
    }

    /// <summary>
    /// An old entry is removed before the index stops naming it, so a failure in between leaves a line that names
    /// nothing and never an entry that nothing names.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RecordAsync_AnAgedEntry_IsRemovedBeforeTheIndexStopsNamingIt()
    {
        var references = Create();
        await references.RecordAsync(ReferenceOf(1), "psp-1", CancellationToken.None);
        _clock.Advance(AdyenPaymentReferenceStore.Retention);
        var operationsBefore = _store.Operations.Count;

        await references.RecordAsync(ReferenceOf(2), "psp-2", CancellationToken.None);

        var since = _store.Operations.Skip(operationsBefore).ToList();
        Assert.Equal("remove " + AdyenPaymentReferences.KeyFor(ReferenceOf(1)), since[0]);
        Assert.Equal("set " + IndexKey, since[1]);
        Assert.Equal("set " + AdyenPaymentReferences.KeyFor(ReferenceOf(2)), since[2]);
    }

    /// <summary>
    /// The plugin records no more payments than its ceiling, holds fewer keys than the host's default quota and an
    /// index that fits one stored value; the next one is recorded as soon as an old one has aged out.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RecordAsync_AtTheCeiling_IsStoreFullUntilAnEntryAgesOut()
    {
        var references = Create();
        for (var number = 0; number < AdyenPaymentReferenceStore.MaxRecorded; number++)
        {
            Assert.Equal(
                AdyenRecordOutcome.Recorded,
                await references.RecordAsync(ReferenceOf(number), "psp", CancellationToken.None));
        }

        var keysAtTheCeiling = _store.Values.Count;
        var full = await references.RecordAsync(ReferenceOf(9999), "psp", CancellationToken.None);

        Assert.Equal(AdyenRecordOutcome.StoreFull, full);
        Assert.Equal(keysAtTheCeiling, _store.Values.Count);
        Assert.Equal(AdyenPaymentReferenceStore.MaxRecorded + 1, keysAtTheCeiling);
        Assert.True(keysAtTheCeiling < HostDefaultMaxKeys, "The plugin must stay below the host's default key cap.");
        Assert.True(_store.Values[IndexKey].Length < HostMaxValueLength, "The index must fit one stored value.");
        Assert.Null(await references.FindAsync(ReferenceOf(9999), CancellationToken.None));

        _clock.Advance(AdyenPaymentReferenceStore.Retention);
        var again = await references.RecordAsync(ReferenceOf(9999), "psp", CancellationToken.None);

        // One recording removes only its cap of aged entries; the rest wait for later recordings.
        var left = AdyenPaymentReferenceStore.MaxRecorded - AdyenPaymentReferenceStore.MaxRemovalsPerRecording;
        Assert.Equal(AdyenRecordOutcome.Recorded, again);
        Assert.Equal(left + 2, _store.Values.Count);
    }

    /// <summary>
    /// When the host refuses every write because its quota is used up, the recording ends as store full and nothing
    /// is left behind.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RecordAsync_TheHostRefusesTheWrite_IsStoreFull()
    {
        _store.MaxKeys = 0;

        var outcome = await Create().RecordAsync(ReferenceOf(1), "psp-1", CancellationToken.None);

        Assert.Equal(AdyenRecordOutcome.StoreFull, outcome);
        Assert.Empty(_store.Values);
    }

    /// <summary>
    /// On a store with the advanced capabilities the entry of a payment is kept with no time to live, because the index
    /// removes it after the retention and the host must not do so earlier.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RecordAsync_AnAdvancedStore_KeepsTheEntryWithoutATimeToLive()
    {
        var advanced = new InMemoryPluginStore();
        var references = new AdyenPaymentReferenceStore(advanced, _clock);

        var outcome = await references.RecordAsync(ReferenceOf(1), "psp-1", CancellationToken.None);
        await advanced.AdvanceAsync(PluginStoreLimits.MaxTimeToLive + TimeSpan.FromDays(1));

        Assert.Equal(AdyenRecordOutcome.Recorded, outcome);
        Assert.Equal("psp-1", await references.FindAsync(ReferenceOf(1), CancellationToken.None));
    }

    /// <summary>
    /// On a store with the advanced capabilities a full host quota ends the recording as store full.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RecordAsync_AnAdvancedStoreOverItsQuota_IsStoreFull()
    {
        var advanced = new InMemoryPluginStore(maxKeys: 1);

        var outcome = await new AdyenPaymentReferenceStore(advanced, _clock)
            .RecordAsync(ReferenceOf(1), "psp-1", CancellationToken.None);

        Assert.Equal(AdyenRecordOutcome.StoreFull, outcome);
    }
    }

    /// <summary>
    /// When the write of the index fails, no entry has been written, so nothing is left that no index names.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RecordAsync_TheIndexWriteFails_NoEntryIsLeftWithoutAnIndexLine()
    {
        _store.FailingKey = IndexKey;

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => Create().RecordAsync(ReferenceOf(1), "psp-1", CancellationToken.None));

        Assert.Empty(_store.Values);
        Assert.Null(await Create().FindAsync(ReferenceOf(1), CancellationToken.None));
    }

    /// <summary>
    /// When the write of the entry fails after the index, the index names a payment without an entry; the repeated
    /// delivery writes the entry and does not list the payment twice.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RecordAsync_TheEntryWriteFails_TheRepeatedDeliveryCompletesItWithoutListingItTwice()
    {
        var references = Create();
        _store.FailingKey = AdyenPaymentReferences.KeyFor(ReferenceOf(1));
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => references.RecordAsync(ReferenceOf(1), "psp-1", CancellationToken.None));
        Assert.Single(_store.Values[IndexKey].Split('\n'));

        _store.FailingKey = null;
        var outcome = await references.RecordAsync(ReferenceOf(1), "psp-1", CancellationToken.None);

        Assert.Equal(AdyenRecordOutcome.Recorded, outcome);
        Assert.Single(_store.Values[IndexKey].Split('\n'));
        Assert.Equal("psp-1", await references.FindAsync(ReferenceOf(1), CancellationToken.None));
    }

    /// <summary>
    /// A line of the index with a digest and no readable time keeps its entry, which is given the current time and so
    /// ages out later, a payment named twice is listed once, and a line with no digest is dropped: no entry is
    /// orphaned.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RecordAsync_AnIndexLineWhoseTimeDoesNotRead_KeepsItsEntryAndAgesItFromNow()
    {
        var damaged = AdyenPaymentReferences.DigestOf(ReferenceOf(7));
        await _store.SetAsync(AdyenPaymentReferences.KeyOfDigest(damaged), "psp-7", CancellationToken.None);
        await _store.SetAsync(IndexKey, $"garbage\n;5\n{damaged};-4\n{damaged}", CancellationToken.None);
        var references = Create();

        await references.RecordAsync(ReferenceOf(1), "psp-1", CancellationToken.None);

        var lines = _store.Values[IndexKey].Split('\n');
        Assert.Equal(2, lines.Length);
        Assert.Equal($"{damaged};{StartSeconds()}", lines[0]);
        Assert.StartsWith(AdyenPaymentReferences.DigestOf(ReferenceOf(1)), lines[1], StringComparison.Ordinal);
        Assert.Equal("psp-7", await references.FindAsync(ReferenceOf(7), CancellationToken.None));

        _clock.Advance(AdyenPaymentReferenceStore.Retention);
        await references.RecordAsync(ReferenceOf(2), "psp-2", CancellationToken.None);

        Assert.Null(await references.FindAsync(ReferenceOf(7), CancellationToken.None));
    }

    /// <summary>
    /// An entry that exists but is not listed, as one written before an index line was lost is, is listed again the
    /// next time its payment is delivered, so it can age out.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RecordAsync_AnEntryTheIndexDoesNotList_IsListedAgain()
    {
        await _store.SetAsync(AdyenPaymentReferences.KeyFor(ReferenceOf(5)), "psp-5", CancellationToken.None);

        var outcome = await Create().RecordAsync(ReferenceOf(5), "psp-5", CancellationToken.None);

        Assert.Equal(AdyenRecordOutcome.AlreadyRecorded, outcome);
        Assert.Equal($"{AdyenPaymentReferences.DigestOf(ReferenceOf(5))};{StartSeconds()}", _store.Values[IndexKey]);
    }

    /// <summary>
    /// Deliveries of different payments that arrive at the same time all end up in the index, because one writer at a
    /// time changes it: no line is lost and no entry is left that nothing lists.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RecordAsync_ManyPaymentsAtTheSameTime_AreAllRecordedAndListed()
    {
        const int count = 24;
        _store.Interleave = true;
        var references = Create();

        var outcomes = await Task.WhenAll(
            Enumerable.Range(0, count)
                .Select(n => references.RecordAsync(ReferenceOf(n), "psp-" + n, CancellationToken.None)));

        Assert.NotEmpty(outcomes);
        Assert.All(outcomes, outcome => Assert.Equal(AdyenRecordOutcome.Recorded, outcome));
        var lines = _store.Values[IndexKey].Split('\n');
        Assert.Equal(count, lines.Length);
        for (var number = 0; number < count; number++)
        {
            Assert.Equal("psp-" + number, await references.FindAsync(ReferenceOf(number), CancellationToken.None));
            var digest = AdyenPaymentReferences.DigestOf(ReferenceOf(number));
            Assert.Contains(lines, line => line.StartsWith(digest, StringComparison.Ordinal));
        }
    }

    /// <summary>
    /// Two deliveries that name different references for one payment at the same time record the first and refuse the
    /// second, so a refund can never be redirected to another payment.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RecordAsync_TwoReferencesForOnePaymentAtTheSameTime_KeepsExactlyOne()
    {
        _store.Interleave = true;
        var references = Create();

        var outcomes = await Task.WhenAll(
            references.RecordAsync(ReferenceOf(1), "psp-A", CancellationToken.None),
            references.RecordAsync(ReferenceOf(1), "psp-B", CancellationToken.None));

        Assert.Single(outcomes, AdyenRecordOutcome.Recorded);
        Assert.Single(outcomes, AdyenRecordOutcome.Conflict);
        var kept = await references.FindAsync(ReferenceOf(1), CancellationToken.None);
        Assert.NotNull(kept);
        Assert.Contains(kept, new[] { "psp-A", "psp-B" });
        Assert.Single(_store.Values[IndexKey].Split('\n'));
    }

    /// <summary>
    /// When more entries have aged out than one recording may remove, it removes the cap and the next recordings
    /// continue until none is left.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RecordAsync_MoreAgedEntriesThanTheCap_RemovesTheCapAndLaterRecordingsContinue()
    {
        const int surplus = 10;
        var references = Create();
        for (var number = 0; number < AdyenPaymentReferenceStore.MaxRemovalsPerRecording + surplus; number++)
        {
            await references.RecordAsync(ReferenceOf(number), "psp", CancellationToken.None);
        }

        _clock.Advance(AdyenPaymentReferenceStore.Retention);
        var before = _store.Operations.Count;
        await references.RecordAsync(ReferenceOf(1000), "psp-new", CancellationToken.None);

        Assert.Equal(AdyenPaymentReferenceStore.MaxRemovalsPerRecording, RemovalsSince(before));
        Assert.Equal(surplus + 2, _store.Values.Count);
        Assert.Null(await references.FindAsync(ReferenceOf(0), CancellationToken.None));
        Assert.Equal(
            "psp",
            await references.FindAsync(
                ReferenceOf(AdyenPaymentReferenceStore.MaxRemovalsPerRecording), CancellationToken.None));

        before = _store.Operations.Count;
        await references.RecordAsync(ReferenceOf(1001), "psp-newer", CancellationToken.None);

        Assert.Equal(surplus, RemovalsSince(before));
        Assert.Equal(3, _store.Values.Count);
        Assert.Equal("psp-new", await references.FindAsync(ReferenceOf(1000), CancellationToken.None));
        Assert.Equal("psp-newer", await references.FindAsync(ReferenceOf(1001), CancellationToken.None));
    }

    /// <summary>
    /// Counts the removals the store has seen since a point in its history.
    /// </summary>
    /// <param name="operationsBefore">How many operations the store had seen at that point.</param>
    /// <returns>The number of removals since.</returns>
    private int RemovalsSince(int operationsBefore)
    {
        return _store.Operations.Skip(operationsBefore).Count(o => o.StartsWith("remove ", StringComparison.Ordinal));
    }
}
