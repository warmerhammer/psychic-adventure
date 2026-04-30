using System.Diagnostics;
using System.Net;
using System.Text.RegularExpressions;
using HtmlAgilityPack;
using ImageViewer_AVN.Interfaces.ScrapingEngine;

namespace ImageViewer_AVN.Services.ScrapingEngine;

// ═══════════════════════════════════════════════════════════════════════════════
//  DOM  — wraps HtmlAgilityPack and exposes XPath helpers
// ═══════════════════════════════════════════════════════════════════════════════

public partial class Dom : IDom
{
    private readonly HtmlDocument _doc;

    private Dom(string html)
    {
        _doc = new HtmlDocument();
        _doc.LoadHtml(html);
    }

    public static Dom New(string html) => new Dom(html);

    public string SelectValue(string xpath)
    {
        try
        {
            string? attrName = null;
            var nodeXpath = xpath;

            var attrMatch = MyRegex().Match(xpath);
            if (attrMatch.Success)
            {
                nodeXpath = attrMatch.Groups[1].Value;
                attrName = attrMatch.Groups[2].Value;
            }

            HtmlNode node;
            try
            {
                node = _doc.DocumentNode.SelectSingleNode(nodeXpath);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[SelectValue] XPath failed: {nodeXpath} | {ex.Message}");
                return string.Empty;
            }

            if (!node.HasAttributes) return string.Empty;

            return attrName != null
                ? WebUtility.HtmlDecode(node.GetAttributeValue(attrName, "")).Trim()
                : WebUtility.HtmlDecode(node.InnerText).Trim();
        }
        catch (Exception e)
        {
            Console.Error.WriteLine("Dom.cs > SelectValue() Exception :: " + e.Message);
            return string.Empty;
        }
    }

    public List<string> SelectValues(string xpath)
    {
        try
        {
            var nodes = _doc.DocumentNode.SelectNodes(xpath);
            if (nodes.Count < 1) return [];

            return nodes
                .Select(n => WebUtility.HtmlDecode(n.InnerText).Trim())
                .Where(s => !string.IsNullOrEmpty(s))
                .ToList();
        }
        catch
        {
            return [];
        }
    }

    [GeneratedRegex(@"^(.*?)/@([a-zA-Z_][\w\-]*)$")]
    private static partial Regex MyRegex();
}