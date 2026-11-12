using System.Net;

namespace Innovayse.Hostpanel.Plugins.Adyen.Tests.Support;

/// <summary>
/// One canned answer of the fake Adyen.
/// </summary>
/// <param name="Status">The HTTP status to answer.</param>
/// <param name="Body">The JSON body to answer.</param>
/// <param name="Failure">
/// An exception to throw instead of answering, to stand for a timeout or a broken connection; <see langword="null"/> to
/// answer.
/// </param>
/// <param name="FinalUri">
/// The address the answer says it came from, to stand for a redirect to another host; <see langword="null"/> for the
/// address that was called.
/// </param>
/// <param name="Content">
/// A body to answer instead of the text of <paramref name="Body"/>, for an answer of unknown or misstated length;
/// <see langword="null"/> to answer the text.
/// </param>
/// <param name="WithoutAddress">
/// <see langword="true"/> for an answer that does not say which address it came from.
/// </param>
/// <param name="Hangs">
/// <see langword="true"/> for a request that is never answered and ends only when it is cancelled.
/// </param>
internal sealed record FakeReply(
    HttpStatusCode Status,
    string Body,
    Exception? Failure = null,
    Uri? FinalUri = null,
    HttpContent? Content = null,
    bool WithoutAddress = false,
    bool Hangs = false);
