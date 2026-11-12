using System.Net;
using System.Net.Mime;
using System.Text;

namespace Innovayse.Hostpanel.Plugins.Adyen.Tests.Support;

/// <summary>
/// The fake Adyen: answers canned JSON per method and path and records every request. A route with several replies
/// answers them in order and repeats the last one; a request to a route nobody set up fails the test loudly.
/// </summary>
internal sealed class FakeHttpMessageHandler : HttpMessageHandler
{
    /// <summary>
    /// The queued replies per <c>METHOD path</c> route.
    /// </summary>
    private readonly Dictionary<string, Queue<FakeReply>> _routes = new();

    /// <summary>
    /// The routes that answer the way Adyen does for a request with an <c>Idempotency-Key</c>: the answer of the first
    /// call for a key, whatever the body of a repeat.
    /// </summary>
    private readonly Dictionary<string, IdempotentRoute> _idempotentRoutes = new();

    /// <summary>
    /// Gets every request received, in order.
    /// </summary>
    public List<RecordedRequest> Requests { get; } = new();

    /// <summary>
    /// Sets up the reply a route gives; later calls for the same route add to its sequence.
    /// </summary>
    /// <param name="method">The HTTP method of the route.</param>
    /// <param name="path">The absolute path of the route, without the query.</param>
    /// <param name="status">The status to answer.</param>
    /// <param name="body">The JSON body to answer.</param>
    public void Reply(HttpMethod method, string path, HttpStatusCode status, string body)
    {
        Enqueue(method, path, new FakeReply(status, body));
    }

    /// <summary>
    /// Sets up a route that fails the way a timeout or a broken connection does.
    /// </summary>
    /// <param name="method">The HTTP method of the route.</param>
    /// <param name="path">The absolute path of the route, without the query.</param>
    /// <param name="failure">The exception the transport throws.</param>
    public void Fail(HttpMethod method, string path, Exception failure)
    {
        Enqueue(method, path, new FakeReply(HttpStatusCode.OK, string.Empty, failure));
    }

    /// <summary>
    /// Sets up a route that is never answered: the request waits until it is cancelled.
    /// </summary>
    /// <param name="method">The HTTP method of the route.</param>
    /// <param name="path">The absolute path of the route, without the query.</param>
    public void Hang(HttpMethod method, string path)
    {
        Enqueue(method, path, new FakeReply(HttpStatusCode.OK, string.Empty, Hangs: true));
    }

    /// <summary>
    /// Sets up a route whose answer says it came from another address, as after a redirect.
    /// </summary>
    /// <param name="method">The HTTP method of the route.</param>
    /// <param name="path">The absolute path of the route, without the query.</param>
    /// <param name="body">The JSON body to answer.</param>
    /// <param name="finalUri">The address the answer says it came from.</param>
    public void ReplyFrom(HttpMethod method, string path, string body, Uri finalUri)
    {
        Enqueue(method, path, new FakeReply(HttpStatusCode.OK, body, null, finalUri));
    }

    /// <summary>
    /// Sets up a route that models Adyen's idempotency: the first request with a key is answered with a body made for
    /// it, a repeat of the same key is answered with that same body, and a request with another key is answered with a
    /// body of its own. A request without a key fails the test.
    /// </summary>
    /// <param name="method">The HTTP method of the route.</param>
    /// <param name="path">The absolute path of the route, without the query.</param>
    /// <param name="bodyForNewKey">Makes the body for the nth distinct key, counting from 1.</param>
    public void ReplyPerIdempotencyKey(HttpMethod method, string path, Func<int, string> bodyForNewKey)
    {
        _idempotentRoutes[$"{method} {path}"] = new IdempotentRoute(bodyForNewKey);
    }

    /// <summary>
    /// Sets up a route whose answer has the given content, for a body of unknown or misstated length.
    /// </summary>
    /// <param name="method">The HTTP method of the route.</param>
    /// <param name="path">The absolute path of the route, without the query.</param>
    /// <param name="status">The status to answer.</param>
    /// <param name="content">The content to answer; it can be read once.</param>
    public void ReplyWithContent(HttpMethod method, string path, HttpStatusCode status, HttpContent content)
    {
        Enqueue(method, path, new FakeReply(status, string.Empty, Content: content));
    }

    /// <summary>
    /// Sets up a route whose answer does not say which address it came from.
    /// </summary>
    /// <param name="method">The HTTP method of the route.</param>
    /// <param name="path">The absolute path of the route, without the query.</param>
    /// <param name="body">The JSON body to answer.</param>
    public void ReplyWithoutAddress(HttpMethod method, string path, string body)
    {
        Enqueue(method, path, new FakeReply(HttpStatusCode.OK, body, WithoutAddress: true));
    }

    /// <summary>
    /// Counts the requests received on a route.
    /// </summary>
    /// <param name="method">The HTTP method of the route.</param>
    /// <param name="path">The absolute path of the route.</param>
    /// <returns>How many requests came.</returns>
    public int Count(HttpMethod method, string path)
    {
        return Requests.Count(r => r.Method == method && r.Path == path);
    }

    /// <summary>
    /// Answers a request from the canned routes and records it.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The canned response.</returns>
    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var uri = request.RequestUri ?? throw new InvalidOperationException(
            "The plugin sent a request with no address.");
        var contentHeaders = request.Content?.Headers ?? Enumerable.Empty<KeyValuePair<string, IEnumerable<string>>>();
        var headers = request.Headers.Concat(contentHeaders)
            .ToDictionary(h => h.Key, h => string.Join(",", h.Value), StringComparer.OrdinalIgnoreCase);
        var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
        Requests.Add(new RecordedRequest(request.Method, uri.Host, uri.AbsolutePath, headers, body));

        var key = $"{request.Method} {uri.AbsolutePath}";
        if (_idempotentRoutes.TryGetValue(key, out var idempotent))
        {
            var idempotencyKey = headers.GetValueOrDefault("Idempotency-Key")
                ?? throw new InvalidOperationException($"The request to {key} carries no Idempotency-Key.");
            return new HttpResponseMessage(HttpStatusCode.Created)
            {
                Content = new StringContent(
                    idempotent.BodyFor(idempotencyKey), Encoding.UTF8, MediaTypeNames.Application.Json),
                RequestMessage = new HttpRequestMessage(request.Method, uri),
            };
        }

        if (!_routes.TryGetValue(key, out var queue))
        {
            throw new InvalidOperationException($"The fake Adyen has no reply for {key}.");
        }

        var reply = queue.Count > 1 ? queue.Dequeue() : queue.Peek();
        if (reply.Failure is not null)
        {
            throw reply.Failure;
        }

        if (reply.Hangs)
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
        }

        var answerFrom = reply.WithoutAddress ? null : new HttpRequestMessage(request.Method, reply.FinalUri ?? uri);
        return new HttpResponseMessage(reply.Status)
        {
            Content = reply.Content ?? new StringContent(reply.Body, Encoding.UTF8, MediaTypeNames.Application.Json),
            RequestMessage = answerFrom,
        };
    }

    /// <summary>
    /// Adds a reply to the sequence of a route.
    /// </summary>
    /// <param name="method">The HTTP method of the route.</param>
    /// <param name="path">The absolute path of the route.</param>
    /// <param name="reply">The reply.</param>
    private void Enqueue(HttpMethod method, string path, FakeReply reply)
    {
        var key = $"{method} {path}";
        if (!_routes.TryGetValue(key, out var queue))
        {
            queue = new Queue<FakeReply>();
            _routes[key] = queue;
        }

        queue.Enqueue(reply);
    }
}
