using System;
using System.Linq;
using SuperNewRoles.Modules;
using Xunit;

namespace SuperNewRoles.Tests;

public class GitHubNewsFeedTests
{
    private const string Feed = "[{\"id\":\"old\",\"title\":\"最初の記事\",\"date\":\"2026-12-11\",\"body\":\"本文\\n**太字**\"},{\"id\":\"new\",\"title\":\"更新\",\"date\":\"2026-12-12T12:00:00+09:00\",\"body\":\"修正内容\"}]";

    [Fact]
    public void OneFileContainsTheListAndFullArticleBodiesInNewestFirstOrder()
    {
        var feed = GitHubNewsFeed.Parse(Feed);
        Assert.Equal(new[] { "new", "old" }, feed.List("ja").Items.Select(article => article.Id));
        Assert.Equal("本文\n**太字**", feed.Find("old", "ja").Body);
        Assert.Equal("2026-12-12T03:00:00.0000000Z", feed.Find("new", "ja").CreatedAt);
    }

    [Fact]
    public void PaginationAndSearchUseTheSameDocument()
    {
        var feed = GitHubNewsFeed.Parse(Feed);
        var page = feed.List("ja", page: 2, pageSize: 1);
        Assert.Equal(2, page.Total);
        Assert.Equal("old", Assert.Single(page.Items).Id);
        Assert.Equal("old", Assert.Single(feed.List("ja", search: "太字").Items).Id);
        Assert.Empty(feed.List("ja", page: int.MaxValue).Items);
        Assert.Null(feed.Find("missing", "ja"));
    }

    [Fact]
    public void JapaneseNewsIsAvailableWhenTheGameUsesAnotherLanguage()
    {
        var feed = GitHubNewsFeed.Parse(Feed);
        Assert.Equal(2, feed.List("en").Items.Count);
        var article = feed.Find("new", "en");
        Assert.Equal("ja", article.Lang);
        Assert.Equal("en", article.RequestedLang);
        Assert.True(article.IsFallback);
        Assert.Empty(feed.List("en", fallback: false).Items);
    }

    [Fact]
    public void AnEmptyDocumentClearsTheArticleList()
        => Assert.Empty(GitHubNewsFeed.Parse("[]").List("ja").Items);

    [Theory]
    [InlineData("{}")]
    [InlineData("[null]")]
    [InlineData("[{\"id\":\"a\"}]")]
    [InlineData("[{\"id\":\"a\",\"title\":\"t\",\"body\":\"b\",\"date\":\"bad-date\"}]")]
    public void InvalidDocumentsAreRejectedInsteadOfReplacingSavedNews(string json)
        => Assert.Throws<FormatException>(() => GitHubNewsFeed.Parse(json));

    [Fact]
    public void DuplicateIdsCannotBreakReadTracking()
        => Assert.Throws<FormatException>(() => GitHubNewsFeed.Parse(Feed.Replace("\"new\"", "\"old\"")));
}
