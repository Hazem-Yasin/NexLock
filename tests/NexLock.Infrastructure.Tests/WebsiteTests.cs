using NexLock.Application.Common.Interfaces;
using NexLock.Domain.Enums;
using NexLock.Infrastructure.Website;

namespace NexLock.Infrastructure.Tests;

// ── WebsiteRuleEngine Tests ───────────────────────────────────────────────────

public sealed class WebsiteRuleEngineTests
{
    private static WebsiteRuleEngine CreateEngine(params CachedWebsiteRule[] rules)
    {
        var engine = new WebsiteRuleEngine();
        engine.Refresh(rules);
        return engine;
    }

    private static CachedWebsiteRule MakeRule(
        BlockRuleType type,
        string pattern,
        bool isAllow = false,
        bool caseSensitive = false,
        int priority = 0) =>
        new(Guid.NewGuid(), $"Rule:{pattern}", type, pattern, caseSensitive, isAllow, priority, null);

    // ── Domain rules ──────────────────────────────────────────────────────────

    [Fact]
    public void Evaluate_DomainRule_ExactMatch_ShouldBlock()
    {
        var engine = CreateEngine(MakeRule(BlockRuleType.Domain, "facebook.com"));
        Assert.True(engine.Evaluate("facebook.com").ShouldBlock);
    }

    [Fact]
    public void Evaluate_DomainRule_SubdomainMatch_ShouldBlock()
    {
        var engine = CreateEngine(MakeRule(BlockRuleType.Domain, "facebook.com"));
        Assert.True(engine.Evaluate("www.facebook.com").ShouldBlock);
    }

    [Fact]
    public void Evaluate_DomainRule_DeepSubdomainMatch_ShouldBlock()
    {
        var engine = CreateEngine(MakeRule(BlockRuleType.Domain, "facebook.com"));
        Assert.True(engine.Evaluate("cdn.static.facebook.com").ShouldBlock);
    }

    [Fact]
    public void Evaluate_DomainRule_SuffixButNotSubdomain_ShouldNotBlock()
    {
        // "notfacebook.com" must NOT match a rule for "facebook.com"
        var engine = CreateEngine(MakeRule(BlockRuleType.Domain, "facebook.com"));
        Assert.False(engine.Evaluate("notfacebook.com").ShouldBlock);
    }

    [Fact]
    public void Evaluate_DomainRule_FullUrlContainingDomain_ShouldBlock()
    {
        var engine = CreateEngine(MakeRule(BlockRuleType.Domain, "reddit.com"));
        Assert.True(engine.Evaluate("https://www.reddit.com/r/programming").ShouldBlock);
    }

    // ── Keyword rules ─────────────────────────────────────────────────────────

    [Fact]
    public void Evaluate_KeywordRule_UrlContainsKeyword_ShouldBlock()
    {
        var engine = CreateEngine(MakeRule(BlockRuleType.Keyword, "gambling"));
        Assert.True(engine.Evaluate("https://www.gambling-site.com").ShouldBlock);
    }

    [Fact]
    public void Evaluate_KeywordRule_UrlDoesNotContainKeyword_ShouldNotBlock()
    {
        var engine = CreateEngine(MakeRule(BlockRuleType.Keyword, "gambling"));
        Assert.False(engine.Evaluate("https://www.news.com").ShouldBlock);
    }

    [Fact]
    public void Evaluate_KeywordRule_IsCaseInsensitiveByDefault()
    {
        var engine = CreateEngine(MakeRule(BlockRuleType.Keyword, "SOCIAL"));
        Assert.True(engine.Evaluate("https://social.network.com").ShouldBlock);
    }

    // ── Wildcard rules ────────────────────────────────────────────────────────

    [Fact]
    public void Evaluate_WildcardRule_StarPrefix_ShouldBlock()
    {
        var engine = CreateEngine(MakeRule(BlockRuleType.Wildcard, "*.twitter.com"));
        Assert.True(engine.Evaluate("mobile.twitter.com").ShouldBlock);
    }

    [Fact]
    public void Evaluate_WildcardRule_NoMatch_ShouldNotBlock()
    {
        var engine = CreateEngine(MakeRule(BlockRuleType.Wildcard, "*.twitter.com"));
        Assert.False(engine.Evaluate("www.facebook.com").ShouldBlock);
    }

    // ── Website (exact URL) rules ─────────────────────────────────────────────

    [Fact]
    public void Evaluate_WebsiteRule_ExactUrlMatch_ShouldBlock()
    {
        var engine = CreateEngine(MakeRule(BlockRuleType.Website, "https://www.reddit.com/r/gaming"));
        Assert.True(engine.Evaluate("https://www.reddit.com/r/gaming").ShouldBlock);
    }

    [Fact]
    public void Evaluate_WebsiteRule_DifferentPath_ShouldNotBlock()
    {
        var engine = CreateEngine(MakeRule(BlockRuleType.Website, "https://www.reddit.com/r/gaming"));
        Assert.False(engine.Evaluate("https://www.reddit.com/r/programming").ShouldBlock);
    }

    // ── Regex rules ───────────────────────────────────────────────────────────

    [Fact]
    public void Evaluate_RegexRule_MatchingPattern_ShouldBlock()
    {
        var engine = CreateEngine(MakeRule(BlockRuleType.Regex, @"^https://.*\.onion\..*"));
        Assert.True(engine.Evaluate("https://some.onion.to/page").ShouldBlock);
    }

    [Fact]
    public void Evaluate_RegexRule_NonMatchingPattern_ShouldNotBlock()
    {
        var engine = CreateEngine(MakeRule(BlockRuleType.Regex, @"^https://.*\.onion\..*"));
        Assert.False(engine.Evaluate("https://www.example.com").ShouldBlock);
    }

    [Fact]
    public void Evaluate_RegexRule_InvalidRegex_ShouldNotBlock()
    {
        // Invalid regex should be silently skipped — never panic
        var engine = CreateEngine(MakeRule(BlockRuleType.Regex, "[invalid(regex"));
        Assert.False(engine.Evaluate("https://example.com").ShouldBlock);
    }

    // ── Allow rules (whitelist) ───────────────────────────────────────────────

    [Fact]
    public void Evaluate_AllowRuleWinsOverBlockRule()
    {
        // Block all of twitter.com, but allow mobile.twitter.com
        var engine = CreateEngine(
            MakeRule(BlockRuleType.Domain,   "twitter.com",        isAllow: false),
            MakeRule(BlockRuleType.Domain,   "mobile.twitter.com", isAllow: true));

        Assert.False(engine.Evaluate("mobile.twitter.com").ShouldBlock);
        Assert.True(engine.Evaluate("www.twitter.com").ShouldBlock);
    }

    // ── Priority ordering ─────────────────────────────────────────────────────

    [Fact]
    public void Evaluate_MatchedDecision_ReturnsRuleNameAndPattern()
    {
        var rule = MakeRule(BlockRuleType.Domain, "facebook.com") with { };
        var engine = new WebsiteRuleEngine();
        engine.Refresh([rule]);

        var decision = engine.Evaluate("www.facebook.com");

        Assert.True(decision.ShouldBlock);
        Assert.Equal(rule.Name, decision.MatchedRuleName);
        Assert.Equal("facebook.com", decision.MatchedPattern);
    }

    // ── Empty/edge cases ──────────────────────────────────────────────────────

    [Fact]
    public void Evaluate_EmptyUrl_ShouldNotBlock()
    {
        var engine = CreateEngine(MakeRule(BlockRuleType.Domain, "facebook.com"));
        Assert.False(engine.Evaluate(string.Empty).ShouldBlock);
    }

    [Fact]
    public void Evaluate_NoRules_ShouldNotBlock()
    {
        var engine = new WebsiteRuleEngine();
        Assert.False(engine.Evaluate("https://www.facebook.com").ShouldBlock);
    }

    [Fact]
    public void Count_AfterRefresh_ReturnsCorrectCount()
    {
        var engine = CreateEngine(
            MakeRule(BlockRuleType.Domain, "a.com"),
            MakeRule(BlockRuleType.Keyword, "news"),
            MakeRule(BlockRuleType.Domain, "b.com", isAllow: true));

        Assert.Equal(3, engine.Count);
    }

    [Fact]
    public void Refresh_ReplacesExistingRules()
    {
        var engine = CreateEngine(MakeRule(BlockRuleType.Domain, "old.com"));
        Assert.True(engine.Evaluate("old.com").ShouldBlock);

        // Replace with completely different rules
        engine.Refresh([MakeRule(BlockRuleType.Domain, "new.com")]);

        Assert.False(engine.Evaluate("old.com").ShouldBlock);
        Assert.True(engine.Evaluate("new.com").ShouldBlock);
    }
}

// ── DnsParser Tests ───────────────────────────────────────────────────────────

public sealed class DnsParserTests
{
    /// <summary>
    /// Builds a minimal valid DNS query packet for the given hostname.
    /// Format: 12-byte header + encoded QNAME + QTYPE(A=1) + QCLASS(IN=1)
    /// </summary>
    private static byte[] BuildQuery(string hostname)
    {
        var ms = new System.IO.MemoryStream();

        // Header: ID=0x1234, FLAGS=0x0100 (standard query, RD=1), QDCOUNT=1, rest=0
        ms.Write([0x12, 0x34,  // ID
                  0x01, 0x00,  // FLAGS: RD=1
                  0x00, 0x01,  // QDCOUNT = 1
                  0x00, 0x00,  // ANCOUNT = 0
                  0x00, 0x00,  // NSCOUNT = 0
                  0x00, 0x00], // ARCOUNT = 0
                 0, 12);

        // QNAME: encode each label
        foreach (var label in hostname.Split('.'))
        {
            ms.WriteByte((byte)label.Length);
            ms.Write(System.Text.Encoding.ASCII.GetBytes(label));
        }
        ms.WriteByte(0); // root label

        // QTYPE = A (1), QCLASS = IN (1)
        ms.Write([0x00, 0x01, 0x00, 0x01], 0, 4);

        return ms.ToArray();
    }

    [Fact]
    public void ExtractQueryHostname_ValidQuery_ReturnsHostname()
    {
        var query = BuildQuery("www.example.com");
        var result = DnsParserAccessor.ExtractQueryHostname(query);

        Assert.Equal("www.example.com", result);
    }

    [Fact]
    public void ExtractQueryHostname_SingleLabel_ReturnsLabel()
    {
        var query = BuildQuery("localhost");
        var result = DnsParserAccessor.ExtractQueryHostname(query);

        Assert.Equal("localhost", result);
    }

    [Fact]
    public void ExtractQueryHostname_TooShort_ReturnsNull()
    {
        var result = DnsParserAccessor.ExtractQueryHostname([0x01, 0x02, 0x03]);
        Assert.Null(result);
    }

    [Fact]
    public void ExtractQueryHostname_EmptyArray_ReturnsNull()
    {
        var result = DnsParserAccessor.ExtractQueryHostname([]);
        Assert.Null(result);
    }

    [Fact]
    public void BuildBlockedResponse_ReturnsNxdomain()
    {
        var query = BuildQuery("blocked.example.com");
        var response = DnsParserAccessor.BuildBlockedResponse(query);

        // RCODE is in the low 4 bits of byte[3]
        var rcode = response[3] & 0x0F;
        Assert.Equal(3, rcode);  // 3 = NXDOMAIN
    }

    [Fact]
    public void BuildBlockedResponse_QRBitIsSet()
    {
        var query = BuildQuery("test.com");
        var response = DnsParserAccessor.BuildBlockedResponse(query);

        // QR bit is high bit of byte[2]
        var qrBit = (response[2] & 0x80) >> 7;
        Assert.Equal(1, qrBit);  // 1 = response
    }

    [Fact]
    public void BuildBlockedResponse_CopiesToTransactionId()
    {
        var query = BuildQuery("test.com");
        var response = DnsParserAccessor.BuildBlockedResponse(query);

        // Transaction ID (bytes 0-1) must be echoed unchanged
        Assert.Equal(query[0], response[0]);
        Assert.Equal(query[1], response[1]);
    }

    [Fact]
    public void BuildBlockedResponse_TooShort_ReturnsServfail()
    {
        var tiny = new byte[] { 0x01, 0x02 };
        var response = DnsParserAccessor.BuildBlockedResponse(tiny);

        // SERVFAIL = RCODE 2
        var rcode = response[3] & 0x0F;
        Assert.Equal(2, rcode);
    }
}

/// <summary>
/// DnsParser is internal — this accessor exposes its public API to tests
/// via the same assembly reference.  No reflection tricks needed because
/// DnsParser is in NexLock.Infrastructure which this test project references.
/// </summary>
internal static class DnsParserAccessor
{
    public static string? ExtractQueryHostname(byte[] message) =>
        DnsParser.ExtractQueryHostname(message);

    public static byte[] BuildBlockedResponse(byte[] query) =>
        DnsParser.BuildBlockedResponse(query);
}
