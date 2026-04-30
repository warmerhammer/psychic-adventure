using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;

public enum OmniboxIntentKind
{
    Navigate,
    Search
}

public sealed record OmniboxIntent(
    OmniboxIntentKind Kind,
    string RawInput,
    string? NavigateUri,
    string? SearchQuery
);

public static class OmniboxClassifier
{
    // A small allowlist of common schemes. You can expand this if needed.
    private static readonly HashSet<string> AllowedSchemes =
        new(StringComparer.OrdinalIgnoreCase) { "http", "https" };

    // A conservative domain-ish matcher for "example.com", "sub.example.co.uk"
    // - requires at least one dot
    // - labels are alnum + hyphen (not starting/ending with hyphen)
    private static readonly Regex DomainLikeRegex = new(
        @"^(?<host>(?:[a-z0-9](?:[a-z0-9\-]{0,61}[a-z0-9])?\.)+(?:[a-z]{2,63}))(?<rest>/.*)?$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    // Windows-ish file path detection: C:\..., \\server\share, etc.
    private static readonly Regex WindowsPathRegex = new(
        @"^(?:[a-zA-Z]:\\|\\\\)[^<>:""/\\|?*\x00-\x1F]+",
        RegexOptions.Compiled);

    /// <summary>
    /// Classifies user input as Navigate (URL) vs Search query, and returns the resolved navigation URI or query.
    /// </summary>
    /// <param name="input">Raw user input from your omnibox/search bar.</param>
    /// <param name="defaultSearchUrlFactory">
    /// Optional: build a search URL for your search provider. If null, SearchQuery will be returned instead.
    /// </param>
    /// <param name="isFrequentlyVisitedHost">
    /// Optional: tie-breaker callback. If provided, single-token input like "amazon" can navigate if the host is frequent.
    /// Example: (host) => history.Contains(host).
    /// </param>
    public static OmniboxIntent Classify(
        string input,
        Func<string, string>? defaultSearchUrlFactory = null,
        Func<string, bool>? isFrequentlyVisitedHost = null)
    {
        var raw = input ?? string.Empty;
        var trimmed = raw.Trim();

        if (trimmed.Length == 0)
            return Search(raw, defaultSearchUrlFactory);

        // 1) If it looks like a local file path, treat as navigation to file://
        // (If you don't want this behavior, remove this block.)
        if (LooksLikeWindowsPath(trimmed))
        {
            var fileUri = new Uri(trimmed, UriKind.Absolute);
            // Note: new Uri("C:\\path") becomes file:///C:/path automatically.
            return new OmniboxIntent(OmniboxIntentKind.Navigate, raw, fileUri.AbsoluteUri, null);
        }

        // 2) If it already parses as an absolute URI with scheme, navigate (if scheme allowed).
        if (TryParseAbsoluteHttpUri(trimmed, out var absoluteHttpUri))
            return new OmniboxIntent(OmniboxIntentKind.Navigate, raw, absoluteHttpUri.AbsoluteUri, null);

        // 3) Whitespace is a strong "search" signal.
        // (This matches user expectation: "google.com login" is usually a query.)
        if (ContainsWhitespace(trimmed))
            return Search(trimmed, defaultSearchUrlFactory);

        // 4) Handle localhost and IPs (with optional port/path)
        // Examples: localhost:3000, 127.0.0.1/admin, 192.168.1.10
        if (LooksLikeLocalhostOrIp(trimmed, out var hostPortPath))
        {
            // If no scheme, assume https (or http if you prefer for localhost)
            var assumed = hostPortPath.StartsWith("localhost", StringComparison.OrdinalIgnoreCase)
                ? "http://" + hostPortPath // localhost commonly runs http
                : "https://" + hostPortPath;

            if (Uri.TryCreate(assumed, UriKind.Absolute, out var ipOrLocalUri) &&
                (ipOrLocalUri.Scheme.Equals("http", StringComparison.OrdinalIgnoreCase) ||
                 ipOrLocalUri.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase)))
            {
                return new OmniboxIntent(OmniboxIntentKind.Navigate, raw, ipOrLocalUri.AbsoluteUri, null);
            }
        }

        // 5) Domain-like (contains dot, valid labels), assume https
        if (TryParseDomainLike(trimmed, out var domainLikeUri))
            return new OmniboxIntent(OmniboxIntentKind.Navigate, raw, domainLikeUri.AbsoluteUri, null);

        // 6) Optional: single-token tie-breaker using history/frequency.
        // If user types "amazon" and you know amazon.com is frequently used, navigate.
        // You can tune this: try host + common TLDs, or a saved map of keywords->hosts.
        if (isFrequentlyVisitedHost != null && LooksLikeSingleToken(trimmed))
        {
            var candidates = new[]
            {
                trimmed + ".com",
                trimmed + ".org",
                trimmed + ".net"
            };

            var hit = candidates.FirstOrDefault(isFrequentlyVisitedHost);
            if (hit != null)
            {
                var assumed = "https://" + hit;
                if (Uri.TryCreate(assumed, UriKind.Absolute, out var histUri))
                    return new OmniboxIntent(OmniboxIntentKind.Navigate, raw, histUri.AbsoluteUri, null);
            }
        }

        // 7) Fallback: search
        return Search(trimmed, defaultSearchUrlFactory);
    }

    private static OmniboxIntent Search(string query, Func<string, string>? defaultSearchUrlFactory)
    {
        if (defaultSearchUrlFactory != null)
        {
            var searchUrl = defaultSearchUrlFactory(query);
            return new OmniboxIntent(OmniboxIntentKind.Navigate, query, searchUrl, query);
        }

        return new OmniboxIntent(OmniboxIntentKind.Search, query, null, query);
    }

    private static bool TryParseAbsoluteHttpUri(string input, out Uri uri)
    {
        uri = null!;
        if (!Uri.TryCreate(input, UriKind.Absolute, out var candidate))
            return false;

        if (!AllowedSchemes.Contains(candidate.Scheme))
            return false;

        // Must have a host for http/https URLs
        if (string.IsNullOrWhiteSpace(candidate.Host))
            return false;

        uri = candidate;
        return true;
    }

    private static bool TryParseDomainLike(string input, out Uri uri)
    {
        uri = null!;
        var m = DomainLikeRegex.Match(input);
        if (!m.Success) return false;

        var assumed = "https://" + input;
        if (!Uri.TryCreate(assumed, UriKind.Absolute, out var candidate))
            return false;

        if (!AllowedSchemes.Contains(candidate.Scheme)) return false;
        if (string.IsNullOrWhiteSpace(candidate.Host)) return false;

        uri = candidate;
        return true;
    }

    private static bool LooksLikeLocalhostOrIp(string input, out string hostPortPath)
    {
        hostPortPath = input;

        // Split host from path/query/fragment
        var hostPart = input;
        var slashIdx = input.IndexOfAny(new[] { '/', '?', '#' });
        if (slashIdx >= 0) hostPart = input[..slashIdx];

        // Remove optional port for IP parsing
        var hostOnly = hostPart;
        var portIdx = hostPart.LastIndexOf(':');
        if (portIdx > 0 && hostPart.Count(c => c == ':') == 1) // avoid IPv6 confusion
            hostOnly = hostPart[..portIdx];

        if (hostOnly.Equals("localhost", StringComparison.OrdinalIgnoreCase))
            return true;

        // IP address
        if (IPAddress.TryParse(hostOnly, out _))
            return true;

        return false;
    }

    private static bool LooksLikeSingleToken(string input)
        => input.All(c => char.IsLetterOrDigit(c) || c == '-' || c == '_');

    private static bool ContainsWhitespace(string s)
        => s.Any(char.IsWhiteSpace);

    private static bool LooksLikeWindowsPath(string input)
    {
        // Uri can parse many Windows paths directly; this regex is mainly to avoid misclassifying queries.
        return WindowsPathRegex.IsMatch(input);
    }
}