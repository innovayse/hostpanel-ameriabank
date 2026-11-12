using System.Net;
using System.Text;

namespace Innovayse.Hostpanel.Plugins.Ameriabank.Tests.Fixtures;

/// <summary>
/// Stands in for the bank: records every request and answers from a queue, so a test states exactly what the
/// gateway would say. A request with nothing queued fails the test instead of hanging.
/// </summary>
public sealed class FakeHttpMessageHandler : HttpMessageHandler
{
    /// <summary>The answers still to give, in order; an entry may throw to simulate a failed connection.</summary>
    private readonly Queue<Func<HttpResponseMessage>> _replies = new();

    /// <summary>Gets the requests received so far, oldest first.</summary>
    public List<RecordedRequest> Requests { get; } = [];

    /// <summary>Queues a JSON answer.</summary>
    /// <param name="json">The response body.</param>
    /// <param name="status">The HTTP status to answer with.</param>
    public void EnqueueJson(string json, HttpStatusCode status = HttpStatusCode.OK)
    {
        _replies.Enqueue(() => new HttpResponseMessage(status)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        });
    }

    /// <summary>Queues an answer whose body is not JSON, such as an error page.</summary>
    /// <param name="body">The response body.</param>
    /// <param name="status">The HTTP status to answer with.</param>
    public void EnqueueText(string body, HttpStatusCode status)
    {
        _replies.Enqueue(() => new HttpResponseMessage(status)
        {
            Content = new StringContent(body, Encoding.UTF8, "text/html"),
        });
    }

    /// <summary>Queues a redirect answer, as a bank behind a moved address would send.</summary>
    /// <param name="status">The 3xx status to answer with.</param>
    /// <param name="location">The address the <c>Location</c> header names.</param>
    public void EnqueueRedirect(HttpStatusCode status, string location)
    {
        _replies.Enqueue(() =>
        {
            var response = new HttpResponseMessage(status);
            response.Headers.Location = new Uri(location);
            return response;
        });
    }

    /// <summary>
    /// Queues an answer that reports it was produced by a request to another address, as a handler that followed a
    /// redirect on its own would leave it.
    /// </summary>
    /// <param name="json">The response body.</param>
    /// <param name="answeredFrom">The address the final request of the redirect chain went to.</param>
    public void EnqueueFollowedRedirect(string json, Uri answeredFrom)
    {
        _replies.Enqueue(() => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
            RequestMessage = new HttpRequestMessage(HttpMethod.Post, answeredFrom),
        });
    }

    /// <summary>Queues a failure raised while sending, as a dropped connection or a timeout would.</summary>
    /// <param name="exception">The exception the next send throws.</param>
    public void EnqueueFailure(Exception exception)
    {
        _replies.Enqueue(() => throw exception);
    }

    /// <inheritdoc/>
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        // A real connection stops for a cancelled token before it answers; so does the fake.
        cancellationToken.ThrowIfCancellationRequested();

        var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
        Requests.Add(new RecordedRequest(request.Method, request.RequestUri!, body));

        if (_replies.Count == 0)
        {
            throw new InvalidOperationException("The fake gateway received a request with no answer queued.");
        }

        var response = _replies.Dequeue().Invoke();

        // A real client reports the request an answer belongs to; the helper checks it, so the fake does too.
        response.RequestMessage ??= request;
        return response;
    }
}
