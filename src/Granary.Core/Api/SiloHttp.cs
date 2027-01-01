using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace Granary.Core.Api;

/// <summary>
/// The one way Granary sends Silo API requests: builds the URL under the server base (keeping a
/// reverse-proxy path prefix), serializes with <see cref="SiloJsonContext"/>, and turns every
/// non-success answer into a <see cref="SiloApiException"/> with the parsed Problem Details.
/// </summary>
public sealed class SiloHttp(HttpClient http)
{
    public async Task<TResponse> GetAsync<TResponse>(Uri server, string path, SiloAuth auth, JsonTypeInfo<TResponse> responseType, CancellationToken cancellationToken)
    {
        using var request = Create(HttpMethod.Get, server, path, auth);
        return await SendAsync(request, responseType, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>As <see cref="GetAsync{TResponse}"/>, but always through the saved address, never a local route.</summary>
    public async Task<TResponse> GetFromSavedAddressAsync<TResponse>(Uri server, string path, SiloAuth auth, JsonTypeInfo<TResponse> responseType,
        CancellationToken cancellationToken)
    {
        using var request = Create(HttpMethod.Get, server, path, auth);
        request.Options.Set(SiloRequestOptions.SavedAddressOnly, true);
        return await SendAsync(request, responseType, cancellationToken).ConfigureAwait(false);
    }

    public async Task<TResponse> PostAsync<TRequest, TResponse>(Uri server, string path, SiloAuth auth, TRequest body, JsonTypeInfo<TRequest> requestType, JsonTypeInfo<TResponse> responseType, CancellationToken cancellationToken)
    {
        using var request = Create(HttpMethod.Post, server, path, auth);
        request.Content = JsonContent.Create(body, requestType);
        return await SendAsync(request, responseType, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>As <see cref="PostAsync{TRequest, TResponse}"/>, but always through the saved address, never a local route.</summary>
    public async Task<TResponse> PostToSavedAddressAsync<TRequest, TResponse>(Uri server, string path, SiloAuth auth, TRequest body,
        JsonTypeInfo<TRequest> requestType, JsonTypeInfo<TResponse> responseType, CancellationToken cancellationToken)
    {
        using var request = Create(HttpMethod.Post, server, path, auth);
        request.Options.Set(SiloRequestOptions.SavedAddressOnly, true);
        request.Content = JsonContent.Create(body, requestType);
        return await SendAsync(request, responseType, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>For operations that take a form (<c>multipart/form-data</c>), as file uploads do.</summary>
    public Task<TResponse> PostFormAsync<TResponse>(Uri server, string path, SiloAuth auth, MultipartFormDataContent form,
        JsonTypeInfo<TResponse> responseType, CancellationToken cancellationToken) =>
        SendFormAsync(HttpMethod.Post, server, path, auth, form, responseType, cancellationToken);

    /// <summary>As <see cref="PostFormAsync{TResponse}"/>, for a form sent with another method: a poster is a <c>PUT</c>.</summary>
    public async Task<TResponse> SendFormAsync<TResponse>(HttpMethod method, Uri server, string path, SiloAuth auth, MultipartFormDataContent form,
        JsonTypeInfo<TResponse> responseType, CancellationToken cancellationToken)
    {
        using var request = Create(method, server, path, auth);
        request.Content = form;
        return await SendAsync(request, responseType, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// As the 204 <c>SendAsync</c> with a body, under <see cref="SiloAuth.Profile"/>, for a write that belongs to profile
    /// <paramref name="profileId"/>: it goes out only while the server still acts as that profile, else it throws
    /// <see cref="ProfileChangedException"/> unsent (a choice queued before a profile switch).
    /// </summary>
    public async Task SendAsProfileAsync<TRequest>(HttpMethod method, Uri server, string path, string profileId, TRequest body,
        JsonTypeInfo<TRequest> requestType, CancellationToken cancellationToken)
    {
        using var request = CreateAsProfile(method, server, path, profileId);
        request.Content = JsonContent.Create(body, requestType);
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>As the other <c>SendAsProfileAsync</c>, for a bodiless write, as a delete.</summary>
    public async Task SendAsProfileAsync(HttpMethod method, Uri server, string path, string profileId, CancellationToken cancellationToken)
    {
        using var request = CreateAsProfile(method, server, path, profileId);
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// As the bodiless <c>SendAsProfileAsync</c>, for a call whose answer is the cookies it sets: the raw <c>Set-Cookie</c>
    /// values, which are credentials and belong in no log.
    /// </summary>
    public async Task<IReadOnlyList<string>> SendForCookiesAsProfileAsync(HttpMethod method, Uri server, string path, string profileId,
        CancellationToken cancellationToken)
    {
        using var request = CreateAsProfile(method, server, path, profileId);
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);
        return response.Headers.TryGetValues("Set-Cookie", out var cookies) ? [.. cookies] : [];
    }

    /// <summary>
    /// As <see cref="GetAsync{TResponse}"/>, for a read that belongs to profile <paramref name="profileId"/>, as a download's:
    /// it goes out only while the server still acts as that profile, else it throws <see cref="ProfileChangedException"/> unsent.
    /// </summary>
    public async Task<TResponse> GetAsProfileAsync<TResponse>(Uri server, string path, string profileId, JsonTypeInfo<TResponse> responseType,
        CancellationToken cancellationToken)
    {
        using var request = CreateAsProfile(HttpMethod.Get, server, path, profileId);
        return await SendAsync(request, responseType, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>A single-attempt command whose successful reply has no body.</summary>
    internal async Task SendOnceEmptyAsAccountProfileAsync(HttpMethod method, Uri server, string path, string accountId, string profileId,
        CancellationToken cancellationToken, HttpContent? body = null)
    {
        using var request = CreateAsAccountProfile(method, server, path, profileId, accountId);
        request.Options.Set(SiloRequestOptions.SingleAttempt, true);
        request.Content = body;
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>As the 204 <c>SendAsProfileAsync</c> with a body, for a write that answers JSON.</summary>
    public async Task<TResponse> SendAsProfileAsync<TRequest, TResponse>(HttpMethod method, Uri server, string path, string profileId, TRequest body,
        JsonTypeInfo<TRequest> requestType, JsonTypeInfo<TResponse> responseType, CancellationToken cancellationToken)
    {
        using var request = CreateAsProfile(method, server, path, profileId);
        request.Content = JsonContent.Create(body, requestType);
        return await SendAsync(request, responseType, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// As the <c>SendAsProfileAsync</c> that answers JSON, bound to account <paramref name="accountId"/> as well
    /// (<see cref="SiloRequestOptions.Account"/>): what was kept for one account's profile while it was away never goes out
    /// under another account signed in on the same server.
    /// </summary>
    public async Task<TResponse> SendAsAccountProfileAsync<TRequest, TResponse>(HttpMethod method, Uri server, string path, string accountId,
        string profileId, TRequest body, JsonTypeInfo<TRequest> requestType, JsonTypeInfo<TResponse> responseType, CancellationToken cancellationToken)
    {
        using var request = CreateAsAccountProfile(method, server, path, profileId, accountId);
        request.Content = JsonContent.Create(body, requestType);
        return await SendAsync(request, responseType, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>As the 204 <c>SendAsProfileAsync</c> with a body, bound to account <paramref name="accountId"/> as well.</summary>
    public async Task SendAsAccountProfileAsync<TRequest>(HttpMethod method, Uri server, string path, string accountId, string profileId, TRequest body,
        JsonTypeInfo<TRequest> requestType, CancellationToken cancellationToken)
    {
        using var request = CreateAsAccountProfile(method, server, path, profileId, accountId);
        request.Content = JsonContent.Create(body, requestType);
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>A command with a JSON reply whose outcome after a disconnect must be checked before another attempt.</summary>
    internal async Task<TResponse> SendOnceAsAccountProfileAsync<TResponse>(HttpMethod method, Uri server, string path, string accountId,
        string profileId, JsonTypeInfo<TResponse> responseType, CancellationToken cancellationToken, HttpContent? content = null,
        string? version = null)
    {
        using var request = CreateAsAccountProfile(method, server, path, profileId, accountId);
        request.Options.Set(SiloRequestOptions.SingleAttempt, true);
        request.Content = content;
        if (version is not null)
        {
            IfMatch(request, version);
        }
        return await SendAsync(request, responseType, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Submits a job once as this account and profile. Its receipt must be a 202, and the handlers may not replay it.</summary>
    internal async Task<TResponse> SubmitOnceAsync<TRequest, TResponse>(Uri server, string path, string accountId, string profileId,
        TRequest body, JsonTypeInfo<TRequest> requestType, JsonTypeInfo<TResponse> responseType, CancellationToken cancellationToken)
    {
        using var request = CreateAsAccountProfile(HttpMethod.Post, server, path, profileId, accountId);
        request.Options.Set(SiloRequestOptions.SingleAttempt, true);
        request.Content = JsonContent.Create(body, requestType);
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode != System.Net.HttpStatusCode.Accepted)
        {
            throw new HttpRequestException(HttpRequestError.InvalidResponse, "The server did not acknowledge the job.");
        }
        return await ReadAsync(response, responseType, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>A confirmed deletion must not be sent again after a lost reply.</summary>
    internal async Task DeleteOnceAsAccountProfileAsync(Uri server, string path, string accountId, string profileId,
        CancellationToken cancellationToken, string? version = null)
    {
        using var request = CreateAsAccountProfile(HttpMethod.Delete, server, path, profileId, accountId);
        request.Options.Set(SiloRequestOptions.SingleAttempt, true);
        if (version is not null)
        {
            IfMatch(request, version);
        }
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>As the bodiless 204 <c>SendAsProfileAsync</c>, bound to account <paramref name="accountId"/> as well.</summary>
    public async Task SendAsAccountProfileAsync(HttpMethod method, Uri server, string path, string accountId, string profileId,
        CancellationToken cancellationToken)
    {
        using var request = CreateAsAccountProfile(method, server, path, profileId, accountId);
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>As <c>GetAsProfileAsync</c>, bound to account <paramref name="accountId"/> as well.</summary>
    public async Task<TResponse> GetAsAccountProfileAsync<TResponse>(Uri server, string path, string accountId, string profileId,
        JsonTypeInfo<TResponse> responseType, CancellationToken cancellationToken)
    {
        using var request = CreateAsAccountProfile(HttpMethod.Get, server, path, profileId, accountId);
        return await SendAsync(request, responseType, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>As the bodiless <c>SendAsProfileAsync</c> that answers JSON, bound to account <paramref name="accountId"/> as well.</summary>
    public async Task<TResponse> SendAsAccountProfileAsync<TResponse>(HttpMethod method, Uri server, string path, string accountId, string profileId,
        JsonTypeInfo<TResponse> responseType, CancellationToken cancellationToken)
    {
        using var request = CreateAsAccountProfile(method, server, path, profileId, accountId);
        return await SendAsync(request, responseType, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>As the bodiless 204 <c>SendAsProfileAsync</c>, for a write that answers JSON.</summary>
    public async Task<TResponse> SendAsProfileAsync<TResponse>(HttpMethod method, Uri server, string path, string profileId,
        JsonTypeInfo<TResponse> responseType, CancellationToken cancellationToken)
    {
        using var request = CreateAsProfile(method, server, path, profileId);
        return await SendAsync(request, responseType, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// A read of profile <paramref name="profileId"/>'s file as it arrives, as <see cref="OpenAsync"/> answers it: once its
    /// headers are in, whatever its status, for the caller to read and dispose. <paramref name="range"/> asks for the rest of a
    /// file from an offset; <paramref name="ifNoneMatch"/> sends back the version kept, so an unchanged file answers 304.
    /// </summary>
    public Task<HttpResponseMessage> OpenAsProfileAsync(Uri server, string path, string profileId, ByteRange? range, string? ifNoneMatch,
        CancellationToken cancellationToken) =>
        OpenAsAsync(server, path, null, profileId, range, ifNoneMatch, cancellationToken);

    /// <summary>As <see cref="OpenAsProfileAsync"/>, bound to account <paramref name="accountId"/> as well.</summary>
    public Task<HttpResponseMessage> OpenAsAccountProfileAsync(Uri server, string path, string accountId, string profileId, ByteRange? range,
        string? ifNoneMatch, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(accountId);
        return OpenAsAsync(server, path, accountId, profileId, range, ifNoneMatch, cancellationToken);
    }

    private async Task<HttpResponseMessage> OpenAsAsync(Uri server, string path, string? accountId, string profileId, ByteRange? range,
        string? ifNoneMatch, CancellationToken cancellationToken)
    {
        using var request = CreateAsProfile(HttpMethod.Get, server, path, profileId, accountId);
        // A file can take hours: it gets a connection of its own, never the one the app's reads share.
        request.Version = HttpVersion.Version11;
        request.Headers.Accept.Clear();
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("*/*"));
        request.Headers.CacheControl = new CacheControlHeaderValue { NoStore = true };
        range?.ApplyTo(request.Headers);
        if (ifNoneMatch is not null)
        {
            // Sent back as the server wrote it.
            request.Headers.TryAddWithoutValidation("If-None-Match", ifNoneMatch);
        }
        return await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// A household write that takes a JSON body and answers JSON, sent as <paramref name="manager"/>: while it acts, bound to it
    /// as <c>SendAsProfileAsync</c> binds a write, else with its own id and proof (docs/api-contract.md, 6.7).
    /// </summary>
    public async Task<TResponse> SendAsManagerAsync<TRequest, TResponse>(HttpMethod method, Uri server, string path, ManagingProfile manager,
        TRequest body, JsonTypeInfo<TRequest> requestType, JsonTypeInfo<TResponse> responseType, CancellationToken cancellationToken)
    {
        using var request = CreateAsManager(method, server, path, manager);
        request.Content = JsonContent.Create(body, requestType);
        return await SendAsync(request, responseType, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>As the other <c>SendAsManagerAsync</c>, for a bodiless write that answers 204, as a delete.</summary>
    public async Task SendAsManagerAsync(HttpMethod method, Uri server, string path, ManagingProfile manager, CancellationToken cancellationToken)
    {
        using var request = CreateAsManager(method, server, path, manager);
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>A read as <paramref name="manager"/>, as the libraries a profile can be limited to.</summary>
    public async Task<TResponse> GetAsManagerAsync<TResponse>(Uri server, string path, ManagingProfile manager, JsonTypeInfo<TResponse> responseType,
        CancellationToken cancellationToken)
    {
        using var request = CreateAsManager(HttpMethod.Get, server, path, manager);
        return await SendAsync(request, responseType, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>A form sent as <paramref name="manager"/>, as a profile's picture.</summary>
    public async Task<TResponse> SendFormAsManagerAsync<TResponse>(HttpMethod method, Uri server, string path, ManagingProfile manager,
        MultipartFormDataContent form, JsonTypeInfo<TResponse> responseType, CancellationToken cancellationToken)
    {
        using var request = CreateAsManager(method, server, path, manager);
        request.Content = form;
        return await SendAsync(request, responseType, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>For operations that answer 204 No Content.</summary>
    public async Task SendAsync<TRequest>(HttpMethod method, Uri server, string path, SiloAuth auth, TRequest body, JsonTypeInfo<TRequest> requestType, CancellationToken cancellationToken)
    {
        using var request = Create(method, server, path, auth);
        request.Content = JsonContent.Create(body, requestType);
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>For bodiless operations that answer 204 No Content.</summary>
    public async Task SendAsync(HttpMethod method, Uri server, string path, SiloAuth auth, CancellationToken cancellationToken)
    {
        using var request = Create(method, server, path, auth);
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>For bodiless operations of any method that answer JSON: putting a title on the watchlist is a <c>PUT</c>.</summary>
    public async Task<TResponse> SendAsync<TResponse>(HttpMethod method, Uri server, string path, SiloAuth auth, JsonTypeInfo<TResponse> responseType,
        CancellationToken cancellationToken)
    {
        using var request = Create(method, server, path, auth);
        return await SendAsync(request, responseType, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// For operations that take a JSON body and answer JSON whatever their method: stopping playback is a
    /// <c>DELETE</c> with both (docs/api-contract.md, 10.3).
    /// </summary>
    public async Task<TResponse> SendAsync<TRequest, TResponse>(HttpMethod method, Uri server, string path, SiloAuth auth, TRequest body,
        JsonTypeInfo<TRequest> requestType, JsonTypeInfo<TResponse> responseType, CancellationToken cancellationToken)
    {
        using var request = Create(method, server, path, auth);
        request.Content = JsonContent.Create(body, requestType);
        return await SendAsync(request, responseType, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// For a bodiless operation of any method that answers JSON and needs headers of its own, as a Watch Party room's
    /// proof (<c>X-Room-Token</c>). They go with this request only and are never logged.
    /// </summary>
    public async Task<TResponse> SendWithHeadersAsync<TResponse>(HttpMethod method, Uri server, string path, SiloAuth auth,
        IReadOnlyDictionary<string, string> headers, JsonTypeInfo<TResponse> responseType, CancellationToken cancellationToken)
    {
        using var request = Create(method, server, path, auth, headers);
        return await SendAsync(request, responseType, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>As the bodiless <c>SendWithHeadersAsync</c>, with a JSON body.</summary>
    public async Task<TResponse> SendWithHeadersAsync<TRequest, TResponse>(HttpMethod method, Uri server, string path, SiloAuth auth,
        IReadOnlyDictionary<string, string> headers, TRequest body, JsonTypeInfo<TRequest> requestType, JsonTypeInfo<TResponse> responseType,
        CancellationToken cancellationToken)
    {
        using var request = Create(method, server, path, auth, headers);
        request.Content = JsonContent.Create(body, requestType);
        return await SendAsync(request, responseType, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>For a bodiless operation with headers of its own that answers 204 No Content.</summary>
    public async Task SendWithHeadersAsync(HttpMethod method, Uri server, string path, SiloAuth auth, IReadOnlyDictionary<string, string> headers,
        CancellationToken cancellationToken)
    {
        using var request = Create(method, server, path, auth, headers);
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>As <see cref="GetAsync{TResponse}"/>, with the answer's version (its ETag) for a later write's <c>If-Match</c>.</summary>
    public async Task<Versioned<TResponse>> GetVersionedAsync<TResponse>(Uri server, string path, SiloAuth auth, JsonTypeInfo<TResponse> responseType,
        CancellationToken cancellationToken)
    {
        using var request = Create(HttpMethod.Get, server, path, auth);
        return await SendVersionedAsync(request, responseType, requireVersion: true, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// A write the server takes only at the version it was read at (<c>If-Match</c>); one changed since answers 412.
    /// Answers the result and its new version, empty when the answer names none (the write still went through).
    /// </summary>
    public async Task<Versioned<TResponse>> SendIfMatchAsync<TRequest, TResponse>(HttpMethod method, Uri server, string path, SiloAuth auth, string version,
        TRequest body, JsonTypeInfo<TRequest> requestType, JsonTypeInfo<TResponse> responseType, CancellationToken cancellationToken)
    {
        using var request = Create(method, server, path, auth);
        IfMatch(request, version);
        request.Content = JsonContent.Create(body, requestType);
        return await SendVersionedAsync(request, responseType, requireVersion: false, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>As the other <c>SendIfMatchAsync</c>, for a write with a body that answers 204, as an account's change.</summary>
    public async Task SendIfMatchAsync<TRequest>(HttpMethod method, Uri server, string path, SiloAuth auth, string version, TRequest body,
        JsonTypeInfo<TRequest> requestType, CancellationToken cancellationToken)
    {
        using var request = Create(method, server, path, auth);
        IfMatch(request, version);
        request.Content = JsonContent.Create(body, requestType);
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>As the other <c>SendIfMatchAsync</c>, for a bodiless write that answers 204, as a delete.</summary>
    public async Task SendIfMatchAsync(HttpMethod method, Uri server, string path, SiloAuth auth, string version, CancellationToken cancellationToken)
    {
        using var request = Create(method, server, path, auth);
        IfMatch(request, version);
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// As the <c>SendAsProfileAsync</c> that answers JSON, for a write the server takes only at <paramref name="version"/>
    /// (<c>If-Match</c>): one changed since answers 412. The answer carries its own new version, as a series monitor does.
    /// </summary>
    public async Task<TResponse> SendIfMatchAsProfileAsync<TRequest, TResponse>(HttpMethod method, Uri server, string path, string profileId,
        string version, TRequest body, JsonTypeInfo<TRequest> requestType, JsonTypeInfo<TResponse> responseType, CancellationToken cancellationToken)
    {
        using var request = CreateAsProfile(method, server, path, profileId);
        IfMatch(request, version);
        request.Content = JsonContent.Create(body, requestType);
        return await SendAsync(request, responseType, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>As the other <c>SendIfMatchAsProfileAsync</c>, for a bodiless write that answers 204, as a delete.</summary>
    public async Task SendIfMatchAsProfileAsync(HttpMethod method, Uri server, string path, string profileId, string version,
        CancellationToken cancellationToken)
    {
        using var request = CreateAsProfile(method, server, path, profileId);
        IfMatch(request, version);
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>A single guarded write that must acknowledge the stored version.</summary>
    internal async Task<Versioned<TResponse>> SendOnceVersionedAsAccountProfileAsync<TResponse>(HttpMethod method, Uri server, string path,
        string accountId, string profileId, string version, HttpContent content, JsonTypeInfo<TResponse> responseType,
        CancellationToken cancellationToken)
    {
        using var request = CreateAsAccountProfile(method, server, path, profileId, accountId);
        request.Options.Set(SiloRequestOptions.SingleAttempt, true);
        request.Content = content;
        IfMatch(request, version);
        return await SendVersionedAsync(request, responseType, requireVersion: true, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>As the <c>SendIfMatchAsProfileAsync</c> that answers JSON, bound to account <paramref name="accountId"/> as well.</summary>
    public async Task<TResponse> SendIfMatchAsAccountProfileAsync<TRequest, TResponse>(HttpMethod method, Uri server, string path, string accountId,
        string profileId, string version, TRequest body, JsonTypeInfo<TRequest> requestType, JsonTypeInfo<TResponse> responseType,
        CancellationToken cancellationToken)
    {
        using var request = CreateAsAccountProfile(method, server, path, profileId, accountId);
        IfMatch(request, version);
        request.Content = JsonContent.Create(body, requestType);
        return await SendAsync(request, responseType, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// As the <c>SendIfMatchAsync</c> with a body that answers 204, bound to account <paramref name="accountId"/>'s profile
    /// <paramref name="profileId"/>: an administrator's change of an account goes only as the account and profile it was
    /// made as.
    /// </summary>
    public async Task SendIfMatchAsAccountProfileAsync<TRequest>(HttpMethod method, Uri server, string path, string accountId, string profileId,
        string version, TRequest body, JsonTypeInfo<TRequest> requestType, CancellationToken cancellationToken)
    {
        using var request = CreateAsAccountProfile(method, server, path, profileId, accountId);
        IfMatch(request, version);
        request.Content = JsonContent.Create(body, requestType);
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>As <see cref="GetVersionedAsync{TResponse}"/>, bound to account <paramref name="accountId"/>'s profile <paramref name="profileId"/>.</summary>
    public async Task<Versioned<TResponse>> GetVersionedAsAccountProfileAsync<TResponse>(Uri server, string path, string accountId, string profileId,
        JsonTypeInfo<TResponse> responseType, CancellationToken cancellationToken)
    {
        using var request = CreateAsAccountProfile(HttpMethod.Get, server, path, profileId, accountId);
        return await SendVersionedAsync(request, responseType, requireVersion: true, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>As the bodiless <c>SendIfMatchAsProfileAsync</c>, bound to account <paramref name="accountId"/> as well.</summary>
    public async Task SendIfMatchAsAccountProfileAsync(HttpMethod method, Uri server, string path, string accountId, string profileId, string version,
        CancellationToken cancellationToken)
    {
        using var request = CreateAsAccountProfile(method, server, path, profileId, accountId);
        IfMatch(request, version);
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// For a download read as it arrives: the answer once its headers are in, whatever its status, for the caller to
    /// read and dispose. <paramref name="url"/> is absolute; credentials still go only beneath <paramref name="server"/>.
    /// </summary>
    public async Task<HttpResponseMessage> OpenAsync(Uri server, Uri url, SiloAuth auth, string accept, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(accept));
        request.Headers.CacheControl = new CacheControlHeaderValue { NoStore = true };
        request.SetAuth(auth);
        request.SetServer(server);
        return await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
    }

    public static Uri BuildUri(Uri server, string path) => new(server.AbsoluteUri.TrimEnd('/') + "/" + path.TrimStart('/'));

    // Over HTTP/2 where the server (or the proxy in front of it) speaks it, so that the many small reads of a page share one
    // connection instead of each waiting for a new one; HTTP/1.1 otherwise.
    private static HttpRequestMessage Create(HttpMethod method, Uri server, string path, SiloAuth auth)
    {
        var request = new HttpRequestMessage(method, BuildUri(server, path))
        {
            Version = HttpVersion.Version20,
            VersionPolicy = HttpVersionPolicy.RequestVersionOrLower,
        };
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.SetAuth(auth);
        request.SetServer(server);
        return request;
    }

    // Bound to account accountId's profile profileId. The account is required: a request meant for one account that went
    // without it would be sent as whichever account is signed in now.
    private static HttpRequestMessage CreateAsAccountProfile(HttpMethod method, Uri server, string path, string profileId, string accountId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(accountId);
        return CreateAsProfile(method, server, path, profileId, accountId);
    }

    // Bound to the one profile it may be sent as (SiloRequestOptions.Profile), and to its account when one is named.
    private static HttpRequestMessage CreateAsProfile(HttpMethod method, Uri server, string path, string profileId, string? accountId = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(profileId);
        var request = Create(method, server, path, SiloAuth.Profile);
        request.SetProfile(profileId);
        if (accountId is not null)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(accountId);
            request.SetAccount(accountId);
        }
        return request;
    }

    // The acting profile binds the write to itself and its account as CreateAsAccountProfile does; a lent one goes with the
    // account's credentials and its own headers, which the authentication handler adds in place of the session's only while
    // its account is signed in on its server.
    private static HttpRequestMessage CreateAsManager(HttpMethod method, Uri server, string path, ManagingProfile manager)
    {
        ArgumentNullException.ThrowIfNull(manager);
        if (!manager.IsLent)
        {
            return CreateAsAccountProfile(method, server, path, manager.ProfileId, manager.AccountId);
        }
        var request = Create(method, server, path, SiloAuth.Account);
        request.SetLent(manager);
        return request;
    }

    private static HttpRequestMessage Create(HttpMethod method, Uri server, string path, SiloAuth auth, IReadOnlyDictionary<string, string> headers)
    {
        ArgumentNullException.ThrowIfNull(headers);
        var request = Create(method, server, path, auth);
        foreach (var (name, value) in headers)
        {
            request.Headers.TryAddWithoutValidation(name, value);
        }
        return request;
    }

    private async Task<TResponse> SendAsync<TResponse>(HttpRequestMessage request, JsonTypeInfo<TResponse> responseType, CancellationToken cancellationToken)
    {
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);
        return await ReadAsync(response, responseType, cancellationToken).ConfigureAwait(false);
    }

    private async Task<Versioned<TResponse>> SendVersionedAsync<TResponse>(HttpRequestMessage request, JsonTypeInfo<TResponse> responseType,
        bool requireVersion, CancellationToken cancellationToken)
    {
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);
        // Without its version nothing read here can be written back; a write that names none still went through.
        string version = response.Headers.ETag?.ToString()
            ?? (requireVersion ? throw new HttpRequestException(HttpRequestError.InvalidResponse, "The server named no version of what it answered.") : "");
        return new Versioned<TResponse>(await ReadAsync(response, responseType, cancellationToken).ConfigureAwait(false), version);
    }

    // The version goes back as the server wrote it.
    private static void IfMatch(HttpRequestMessage request, string version)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(version);
        request.Headers.TryAddWithoutValidation("If-Match", version);
    }

    private static async Task<TResponse> ReadAsync<TResponse>(HttpResponseMessage response, JsonTypeInfo<TResponse> responseType, CancellationToken cancellationToken)
    {
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await JsonSerializer.DeserializeAsync(stream, responseType, cancellationToken).ConfigureAwait(false)
                ?? throw new SiloApiException((int)response.StatusCode, ApiProblem.FromStatus((int)response.StatusCode));
        }
        catch (JsonException ex)
        {
            // A captive portal or proxy page, not a Silo answer: to callers that is an unreachable server.
            throw new HttpRequestException(HttpRequestError.InvalidResponse, "The server did not answer like a Silo server.", ex);
        }
    }

    internal static async Task EnsureSuccessAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }
        int status = (int)response.StatusCode;
        var problem = await ReadProblemAsync(response, cancellationToken).ConfigureAwait(false) ?? ApiProblem.FromStatus(status);
        throw new SiloApiException(status, problem, RetryAfter(response));
    }

    internal static async Task<ApiProblem?> ReadProblemAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        string? mediaType = response.Content.Headers.ContentType?.MediaType;
        if (mediaType is not ("application/problem+json" or "application/json"))
        {
            return null;
        }
        try
        {
            // Bytes, not the content stream: HttpContent hands out one cached stream, and the
            // authentication handler reads the problem before the caller does.
            byte[] body = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
            return JsonSerializer.Deserialize(body, SiloJsonContext.Default.ApiProblem);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    internal static TimeSpan? RetryAfter(HttpResponseMessage response)
    {
        var retryAfter = response.Headers.RetryAfter;
        if (retryAfter?.Delta is { } delta)
        {
            return delta;
        }
        if (retryAfter?.Date is { } date)
        {
            var wait = date - DateTimeOffset.UtcNow;
            return wait > TimeSpan.Zero ? wait : TimeSpan.Zero;
        }
        return null;
    }

    internal static string Escape(string segment) => Uri.EscapeDataString(segment);

    /// <summary>
    /// An id as one escaped path segment. "." and ".." stay unescaped and would be removed as dot segments,
    /// addressing another route.
    /// </summary>
    /// <exception cref="ArgumentException">The value is blank, "." or "..".</exception>
    internal static string PathSegment(string value, string paramName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value, paramName);
        if (value is "." or "..")
        {
            throw new ArgumentException($"'{value}' is not an id.", paramName);
        }
        return Escape(value);
    }

    internal static string Invariant(FormattableString value) => value.ToString(CultureInfo.InvariantCulture);
}

/// <summary>What a read answered, with its version (the <c>ETag</c>) that a later write sends back as <c>If-Match</c>.</summary>
public sealed record Versioned<T>(T Value, string Version);
