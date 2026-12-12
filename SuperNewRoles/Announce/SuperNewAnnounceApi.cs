using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine.Networking;

namespace SuperNewRoles.Modules;

public static class SuperNewAnnounceApi
{
    public static string BaseUrl { get; set; } = SNRURLs.SuperNewAnnounceApi;
    private static string cachedSource;
    private static ApiResult<GitHubNewsFeed> cachedResult;
    private static DateTime refreshAt;
    private static bool loading;

    public static IEnumerator GetHealthz(Action<ApiResult<HealthResponse>> callback, string etag = null)
        => Read(_ => new HealthResponse(true), callback);

    public static IEnumerator GetArticle(string id, string lang, Action<ApiResult<Article>> callback, bool? fallback = null, string etag = null)
        => Read(feed => feed.Find(id, lang, fallback ?? true) ?? throw new ArgumentException($"News article not found: {id}"), callback);

    public static IEnumerator ListArticles(string lang, Action<ApiResult<ArticlesResponse>> callback, int? page = null, int? pageSize = null, bool? fallback = null, string etag = null)
        => Read(feed => feed.List(lang, page ?? 1, pageSize ?? 50, fallback ?? true), callback);

    public static IEnumerator SearchArticles(string text, string lang, Action<ApiResult<ArticlesResponse>> callback, int? page = null, int? pageSize = null, bool? fallback = null, string etag = null)
        => Read(feed => feed.List(lang, page ?? 1, pageSize ?? 50, fallback ?? true, text), callback);

    public static IEnumerator ListTags(string lang, Action<ApiResult<List<Tag>>> callback, string etag = null)
        => Read(_ => new List<Tag>(), callback);

    private static IEnumerator Read<T>(Func<GitHubNewsFeed, T> select, Action<ApiResult<T>> callback)
    {
        ApiResult<GitHubNewsFeed> result = null;
        yield return Fetch(feed => result = feed);
        if (result == null || !result.IsSuccess)
        {
            callback?.Invoke(new ApiResult<T>(false, false, result?.StatusCode ?? 0, result?.CacheControl, result?.ETag,
                default, result?.Error, result?.RawText, result?.TransportError ?? "Could not load news.json."));
            yield break;
        }
        T data;
        try { data = select(result.Data); }
        catch (Exception error)
        {
            callback?.Invoke(ApiResult<T>.FromTransportError(error.Message));
            yield break;
        }
        callback?.Invoke(new ApiResult<T>(true, false, result.StatusCode, result.CacheControl, result.ETag,
            data, null, result.RawText, null));
    }

    private static IEnumerator Fetch(Action<ApiResult<GitHubNewsFeed>> callback)
    {
        string url = BaseUrl;
        if (!Uri.TryCreate(url, UriKind.Absolute, out var address) || address.Scheme != Uri.UriSchemeHttps)
        {
            callback(ApiResult<GitHubNewsFeed>.FromTransportError("A valid HTTPS news.json URL is required."));
            yield break;
        }
        while (loading) yield return null;
        if (cachedSource == url && cachedResult != null && DateTime.UtcNow < refreshAt)
        {
            callback(cachedResult);
            yield break;
        }
        loading = true;
        UnityWebRequest request = null;
        try
        {
            var previous = cachedSource == url && cachedResult?.IsSuccess == true ? cachedResult : null;
            request = UnityWebRequest.Get(url);
            request.timeout = 15;
            if (!string.IsNullOrEmpty(previous?.ETag)) request.SetRequestHeader("If-None-Match", previous.ETag);
            yield return request.SendWebRequest();
            ApiResult<GitHubNewsFeed> result;
            if (request.responseCode == 304 && previous != null)
                result = previous;
            else if (request.result != UnityWebRequest.Result.Success)
                result = new ApiResult<GitHubNewsFeed>(false, false, request.responseCode, null, null, null, null, null, request.error);
            else
            {
                string json = request.downloadHandler.text;
                try
                {
                    result = new ApiResult<GitHubNewsFeed>(true, false, request.responseCode,
                        request.GetResponseHeader("Cache-Control"), request.GetResponseHeader("ETag"),
                        GitHubNewsFeed.Parse(json), null, json, null);
                }
                catch (Exception error) { result = ApiResult<GitHubNewsFeed>.FromTransportError(error.Message); }
            }
            cachedSource = url;
            cachedResult = result;
            refreshAt = DateTime.UtcNow.AddSeconds(result.IsSuccess ? 60 : 15);
        }
        finally
        {
            request?.Dispose();
            loading = false;
        }
        callback(cachedResult);
    }
}

public sealed class ApiResult<T>
{
    public bool IsSuccess { get; }
    public bool IsNotModified { get; }
    public long StatusCode { get; }
    public string CacheControl { get; }
    public string ETag { get; }
    public T Data { get; }
    public ApiError Error { get; }
    public string RawText { get; }
    public string TransportError { get; }

    public ApiResult(bool isSuccess, bool isNotModified, long statusCode, string cacheControl, string eTag, T data, ApiError error, string rawText, string transportError)
    {
        IsSuccess = isSuccess;
        IsNotModified = isNotModified;
        StatusCode = statusCode;
        CacheControl = cacheControl ?? string.Empty;
        ETag = eTag ?? string.Empty;
        Data = data;
        Error = error;
        RawText = rawText ?? string.Empty;
        TransportError = transportError ?? string.Empty;
    }

    public static ApiResult<T> FromTransportError(string message)
    {
        return new ApiResult<T>(false, false, 0, string.Empty, string.Empty, default, null, string.Empty, message);
    }
}

public sealed class ApiError
{
    public string Code { get; }
    public string Message { get; }
    public Dictionary<string, object> Details { get; }

    public ApiError(string code, string message, Dictionary<string, object> details)
    {
        Code = code ?? string.Empty;
        Message = message ?? string.Empty;
        Details = details;
    }
}

public sealed class HealthResponse
{
    public bool Ok { get; }

    public HealthResponse(bool ok)
    {
        Ok = ok;
    }
}

public sealed class Tag
{
    public string Id { get; }
    public string Name { get; }
    public string Lang { get; }
    public string Color { get; }

    public Tag(string id, string name, string lang, string color)
    {
        Id = id ?? string.Empty;
        Name = name ?? string.Empty;
        Lang = lang ?? string.Empty;
        Color = color ?? string.Empty;
    }
}

public class ArticleMinimal
{
    public string Id { get; }
    public string Title { get; }
    public string Url { get; }
    public List<Tag> Tags { get; }
    public string Lang { get; }
    public string RequestedLang { get; }
    public bool IsFallback { get; }
    public string CreatedAt { get; }
    public string UpdatedAt { get; }

    public ArticleMinimal(string id, string title, string url, List<Tag> tags, string lang, string requestedLang, bool isFallback, string createdAt, string updatedAt)
    {
        Id = id ?? string.Empty;
        Title = title ?? string.Empty;
        Url = url ?? string.Empty;
        Tags = tags ?? new List<Tag>();
        Lang = lang ?? string.Empty;
        RequestedLang = requestedLang ?? string.Empty;
        IsFallback = isFallback;
        CreatedAt = createdAt ?? string.Empty;
        UpdatedAt = updatedAt ?? string.Empty;
    }
}

public sealed class Article : ArticleMinimal
{
    public string Body { get; }

    public Article(ArticleMinimal minimal, string body)
        : base(minimal?.Id, minimal?.Title, minimal?.Url, minimal?.Tags, minimal?.Lang, minimal?.RequestedLang, minimal?.IsFallback ?? false, minimal?.CreatedAt, minimal?.UpdatedAt)
    {
        Body = body ?? string.Empty;
    }
}

public sealed class ArticlesResponse
{
    public List<ArticleMinimal> Items { get; }
    public int Page { get; }
    public int PageSize { get; }
    public int Total { get; }

    public ArticlesResponse(List<ArticleMinimal> items, int page, int pageSize, int total)
    {
        Items = items ?? new List<ArticleMinimal>();
        Page = page;
        PageSize = pageSize;
        Total = total;
    }
}
