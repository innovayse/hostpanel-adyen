using Innovayse.Hostpanel.Plugins.Adyen.Application;
using Innovayse.Hostpanel.Plugins.Adyen.Domain;
using Innovayse.Hostpanel.Plugins.Adyen.Domain.Enums;
using Innovayse.Hostpanel.Plugins.Adyen.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.Adyen.Tests.Application;

/// <summary>
/// What the plugin keeps in its store: one entry per payment of its own, written atomically with a time to live, a
/// ceiling counted from the live entries, and a plain write on a host that lacks those capabilities.
/// </summary>
public sealed class AdyenPaymentReferenceStoreTests
{
    /// <summary>
    /// The store the plugin writes to.
    /// </summary>
    private readonly FakePluginStore _store = new();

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
    /// A new payment is recorded under its own key, and nothing else is written.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RecordAsync_ANewPayment_WritesOneEntry()
    {
        var outcome = await new AdyenPaymentReferenceStore(_store)
            .RecordAsync(ReferenceOf(1), "psp-1", CancellationToken.None);

        Assert.Equal(AdyenRecordOutcome.Recorded, outcome);
        var key = Assert.Single(await _store.KeysAsync());
        Assert.Equal(AdyenPaymentReferences.KeyFor(ReferenceOf(1)), key);
        Assert.Equal("psp-1", await _store.GetAsync(key, CancellationToken.None));
    }

    /// <summary>
    /// The entry expires after the retention: it is there a second before and gone at the end, with no code of the
    /// plugin removing it.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RecordAsync_AnEntry_ExpiresAfterTheRetention()
    {
        var references = new AdyenPaymentReferenceStore(_store);
        await references.RecordAsync(ReferenceOf(1), "psp-1", CancellationToken.None);

        await _store.AdvanceAsync(AdyenPaymentReferenceStore.Retention - TimeSpan.FromSeconds(1));
        Assert.Equal("psp-1", await references.FindAsync(ReferenceOf(1), CancellationToken.None));

        await _store.AdvanceAsync(TimeSpan.FromSeconds(1));
        Assert.Null(await references.FindAsync(ReferenceOf(1), CancellationToken.None));
    }

    /// <summary>
    /// The same reference delivered again is recognised and writes nothing.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RecordAsync_TheSameReferenceAgain_IsAlreadyRecorded()
    {
        var references = new AdyenPaymentReferenceStore(_store);
        await references.RecordAsync(ReferenceOf(1), "psp-1", CancellationToken.None);
        var writes = _store.Writes;

        var again = await references.RecordAsync(ReferenceOf(1), "psp-1", CancellationToken.None);

        Assert.Equal(AdyenRecordOutcome.AlreadyRecorded, again);
        Assert.Equal(writes, _store.Writes);
    }

    /// <summary>
    /// A second, different reference for a payment is refused and the first stays, so a refund can never be redirected
    /// to another payment.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RecordAsync_ADifferentReferenceForTheSamePayment_IsAConflictAndTheFirstStays()
    {
        var references = new AdyenPaymentReferenceStore(_store);
        await references.RecordAsync(ReferenceOf(1), "psp-A", CancellationToken.None);

        var other = await references.RecordAsync(ReferenceOf(1), "psp-B", CancellationToken.None);

        Assert.Equal(AdyenRecordOutcome.Conflict, other);
        Assert.Equal("psp-A", await references.FindAsync(ReferenceOf(1), CancellationToken.None));
    }

    /// <summary>
    /// A delivery that loses the atomic write to another one for the same payment compares what won: the same
    /// reference is already recorded, another one is a conflict.
    /// </summary>
    /// <param name="winner">The reference the other delivery wrote first.</param>
    /// <param name="expected">The outcome name expected for the delivery of <c>psp-A</c>.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("psp-A", nameof(AdyenRecordOutcome.AlreadyRecorded))]
    [InlineData("psp-B", nameof(AdyenRecordOutcome.Conflict))]
    public async Task RecordAsync_ALostRace_ComparesWhatWon(string winner, string expected)
    {
        var key = AdyenPaymentReferences.KeyFor(ReferenceOf(1));
        var racing = new RacingPluginStore(key, winner);

        var outcome = await new AdyenPaymentReferenceStore(racing)
            .RecordAsync(ReferenceOf(1), "psp-A", CancellationToken.None);

        Assert.Equal(Enum.Parse<AdyenRecordOutcome>(expected), outcome);
        Assert.Equal(winner, await racing.GetAsync(key, CancellationToken.None));
    }

    /// <summary>
    /// With as many live entries as the plugin records, the next payment is not recorded, and a place is free again
    /// when the entries have expired.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RecordAsync_TheMostPaymentsAreHeld_IsStoreFullUntilEntriesExpire()
    {
        var references = new AdyenPaymentReferenceStore(_store);
        for (var number = 0; number < AdyenPaymentReferenceStore.MaxRecorded; number++)
        {
            Assert.Equal(
                AdyenRecordOutcome.Recorded,
                await references.RecordAsync(ReferenceOf(number), "psp-" + number, CancellationToken.None));
        }

        var full = await references.RecordAsync(ReferenceOf(9999), "psp-new", CancellationToken.None);
        Assert.Equal(AdyenRecordOutcome.StoreFull, full);
        Assert.Equal(AdyenPaymentReferenceStore.MaxRecorded, (await _store.KeysAsync()).Count);

        await _store.AdvanceAsync(AdyenPaymentReferenceStore.Retention);
        var again = await references.RecordAsync(ReferenceOf(9999), "psp-new", CancellationToken.None);
        Assert.Equal(AdyenRecordOutcome.Recorded, again);
    }

    /// <summary>
    /// Keys under another prefix are not payments of the plugin and do not count toward the ceiling.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RecordAsync_KeysUnderAnotherPrefix_AreNotCounted()
    {
        for (var number = 0; number < AdyenPaymentReferenceStore.MaxRecorded; number++)
        {
            await _store.SetAsync("other:" + number, "x", CancellationToken.None);
        }

        var outcome = await new AdyenPaymentReferenceStore(_store)
            .RecordAsync(ReferenceOf(1), "psp-1", CancellationToken.None);

        Assert.Equal(AdyenRecordOutcome.Recorded, outcome);
    }

    /// <summary>
    /// On a host whose store has only the plain capabilities the payment is still recorded, found, recognised when
    /// repeated and refused when it names another reference.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RecordAsync_APlainStore_RecordsFindsAndRefusesAConflict()
    {
        var references = new AdyenPaymentReferenceStore(new PlainPluginStore());

        var first = await references.RecordAsync(ReferenceOf(1), "psp-A", CancellationToken.None);
        var same = await references.RecordAsync(ReferenceOf(1), "psp-A", CancellationToken.None);
        var other = await references.RecordAsync(ReferenceOf(1), "psp-B", CancellationToken.None);

        Assert.Equal(AdyenRecordOutcome.Recorded, first);
        Assert.Equal(AdyenRecordOutcome.AlreadyRecorded, same);
        Assert.Equal(AdyenRecordOutcome.Conflict, other);
        Assert.Equal("psp-A", await references.FindAsync(ReferenceOf(1), CancellationToken.None));
    }

    /// <summary>
    /// A payment nothing was recorded for is not found.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task FindAsync_NothingRecorded_IsNull()
    {
        Assert.Null(await new AdyenPaymentReferenceStore(_store).FindAsync(ReferenceOf(1), CancellationToken.None));
    }
}
