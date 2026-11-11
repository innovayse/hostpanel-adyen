using System.Net;

namespace Innovayse.Hostpanel.Plugins.Adyen.Tests.Support;

/// <summary>One canned answer of the fake Adyen.</summary>
/// <param name="Status">The HTTP status to answer.</param>
/// <param name="Body">The JSON body to answer.</param>
/// <param name="Failure">An exception to throw instead of answering, to stand for a timeout or a broken connection; <see langword="null"/> to answer.</param>
internal sealed record FakeReply(HttpStatusCode Status, string Body, Exception? Failure = null);
