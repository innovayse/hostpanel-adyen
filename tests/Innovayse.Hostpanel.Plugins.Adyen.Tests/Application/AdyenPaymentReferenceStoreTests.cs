using Innovayse.Hostpanel.Plugins.Adyen.Application;
using Innovayse.Hostpanel.Plugins.Adyen.Domain;
using Innovayse.Hostpanel.Plugins.Adyen.Domain.Enums;
using Innovayse.Hostpanel.Plugins.Adyen.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.Adyen.Tests.Application;

/// <summary>
/// What the plugin keeps in its store: one entry per payment of its own, an index that lets old entries go, and a
/// ceiling below the host's quota, so the store can never grow without limit.
/// </summary>
public sealed class AdyenPaymentReferenceStoreTests
{
    /// <summary>
    /// The store key of the index, as the plugin writes it.
    /// </summary>
    private const string IndexKey = "adyen:psp-index";

    /// <summary>
    /// The store the plugin writes to.
    /// </summary>
    private readonly FakePluginStore _store = new();

    /// <summary>
    /// The clock the age of an entry is measured with.
    /// </summary>
    private readonly FixedTimeProvider _clock = new();

    /// <summary>
    /// Builds the object under test over the store and the clock.
    /// </summary>
    /// <returns>The reference store.</returns>
    private AdyenPaymentReferenceStore Create()
    {
        return new AdyenPaymentReferenceStore(_store, _clock);
    }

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
    /// A new payment is recorded under its own key and listed in the index with the time.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RecordAsync_ANewPayment_WritesItsEntryAndTheIndex()
    {
        var outcome = await Create().RecordAsync(ReferenceOf(1), "psp-1", CancellationToken.None);

        Assert.Equal(AdyenRecordOutcome.Recorded, outcome);
        Assert.Equal("psp-1", _store.Values[AdyenPaymentReferences.KeyFor(ReferenceOf(1))]);
        var expectedTime = new DateTimeOffset(2026, 11, 12, 10, 0, 0, TimeSpan.Zero).ToUnixTimeSeconds();
        Assert.Equal($"{AdyenPaymentReferences.DigestOf(ReferenceOf(1))};{expectedTime}", _store.Values[IndexKey]);
        Assert.Equal(2, _store.Values.Count);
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
    /// When every entry has aged out and the payment is already recorded, the empty index is removed and not written
    /// empty.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RecordAsync_EveryEntryAgedOut_RemovesTheIndexInsteadOfWritingItEmpty()
    {
        var references = Create();
        await references.RecordAsync(ReferenceOf(1), "psp-1", CancellationToken.None);
        _clock.Advance(AdyenPaymentReferenceStore.Retention);
        await _store.SetAsync(AdyenPaymentReferences.KeyFor(ReferenceOf(9)), "psp-9", CancellationToken.None);

        var outcome = await references.RecordAsync(ReferenceOf(9), "psp-9", CancellationToken.None);

        Assert.Equal(AdyenRecordOutcome.AlreadyRecorded, outcome);
        Assert.False(_store.Values.ContainsKey(IndexKey));
        Assert.False(_store.Values.ContainsKey(AdyenPaymentReferences.KeyFor(ReferenceOf(1))));
    }

    /// <summary>
    /// The plugin records no more payments than its ceiling, however many it is told about, and holds far fewer keys
    /// than the host's quota; the next one is recorded as soon as an old one has aged out.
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
        Assert.True(keysAtTheCeiling < 1000, "The plugin must stay below the host's quota of a thousand keys.");

        _clock.Advance(AdyenPaymentReferenceStore.Retention);
        var again = await references.RecordAsync(ReferenceOf(9999), "psp", CancellationToken.None);

        Assert.Equal(AdyenRecordOutcome.Recorded, again);
        Assert.Equal(2, _store.Values.Count);
    }

    /// <summary>
    /// When the host refuses the write, the refusal reaches the caller and nothing is left half recorded as listed.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RecordAsync_TheHostRefusesTheWrite_TheRefusalReachesTheCaller()
    {
        _store.MaxKeys = 0;

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => Create().RecordAsync(ReferenceOf(1), "psp-1", CancellationToken.None));

        Assert.Empty(_store.Values);
    }

    /// <summary>
    /// A line of the index that does not read is dropped, and the others are kept.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RecordAsync_AMalformedIndexLine_IsDropped()
    {
        var now = new DateTimeOffset(2026, 11, 12, 10, 0, 0, TimeSpan.Zero).ToUnixTimeSeconds();
        await _store.SetAsync(IndexKey, $"garbage\n;5\nabc;-4\nkept;{now}", CancellationToken.None);

        await Create().RecordAsync(ReferenceOf(1), "psp-1", CancellationToken.None);

        var lines = _store.Values[IndexKey].Split('\n');
        Assert.Equal(2, lines.Length);
        Assert.Equal($"kept;{now}", lines[0]);
        Assert.StartsWith(AdyenPaymentReferences.DigestOf(ReferenceOf(1)), lines[1], StringComparison.Ordinal);
    }
}
