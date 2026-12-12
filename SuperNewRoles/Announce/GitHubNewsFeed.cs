using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace SuperNewRoles.Modules;

internal sealed class GitHubNewsFeed
{
    private readonly List<Article> articles;

    private GitHubNewsFeed(List<Article> articles) => this.articles = articles;

    internal static GitHubNewsFeed Parse(string json)
    {
        if (JsonParser.Parse(json) is not List<object> items) throw new FormatException("news.json must contain an array of articles.");
        var result = new List<Article>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in items)
        {
            if (item is not Dictionary<string, object> row) throw new FormatException("Each news entry must be an object.");
            string id = Required(row, "id");
            if (!ids.Add(id)) throw new FormatException($"Duplicate news id: {id}");
            string title = Required(row, "title");
            string body = Required(row, "body");
            string date = NormalizeDate(Required(row, "date"));
            string updated = row.ContainsKey("updated_at") ? NormalizeDate(Required(row, "updated_at")) : date;
            string lang = row.ContainsKey("lang") ? Required(row, "lang") : "ja";
            var minimal = new ArticleMinimal(id, title, row.ContainsKey("url") ? Required(row, "url") : "", new List<Tag>(), lang, lang, false, date, updated);
            result.Add(new Article(minimal, body));
        }
        return new GitHubNewsFeed(result.OrderByDescending(article => article.CreatedAt, StringComparer.Ordinal)
            .ThenBy(article => article.Id, StringComparer.Ordinal).ToList());
    }

    internal Article Find(string id, string lang, bool fallback = true)
    {
        var article = articles.FirstOrDefault(article => article.Id == id && (fallback || SameLanguage(article.Lang, lang)));
        return article == null ? null : ForLanguage(article, lang);
    }

    internal ArticlesResponse List(string lang, int page = 1, int pageSize = 50, bool fallback = true, string search = null)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);
        var matches = articles.Where(article => (fallback || SameLanguage(article.Lang, lang))
            && (string.IsNullOrWhiteSpace(search) || article.Title.Contains(search, StringComparison.OrdinalIgnoreCase)
                || article.Body.Contains(search, StringComparison.OrdinalIgnoreCase))).ToList();
        long start = (long)(page - 1) * pageSize;
        var items = start >= matches.Count ? new List<ArticleMinimal>() : matches.Skip((int)start).Take(pageSize)
            .Select(article => (ArticleMinimal)ForLanguage(article, lang)).ToList();
        return new ArticlesResponse(items, page, pageSize, matches.Count);
    }

    private static Article ForLanguage(Article article, string lang)
        => new(new ArticleMinimal(article.Id, article.Title, article.Url, article.Tags, article.Lang, lang,
            !SameLanguage(article.Lang, lang), article.CreatedAt, article.UpdatedAt), article.Body);

    private static bool SameLanguage(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private static string Required(Dictionary<string, object> row, string key)
    {
        if (!row.TryGetValue(key, out var value) || value is not string text || string.IsNullOrWhiteSpace(text))
            throw new FormatException($"News field '{key}' must be a non-empty string.");
        return text;
    }

    private static string NormalizeDate(string date)
    {
        if (!DateTimeOffset.TryParse(date, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var parsed))
            throw new FormatException($"Invalid news date: {date}");
        return parsed.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'", CultureInfo.InvariantCulture);
    }
}
