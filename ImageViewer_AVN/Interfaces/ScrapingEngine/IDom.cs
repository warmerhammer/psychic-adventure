namespace ImageViewer_AVN.Interfaces.ScrapingEngine;

public interface IDom
{
    /// <summary>Evaluate an XPath expression and return the first string result.</summary>
    string SelectValue(string xpath);

    /// <summary>Evaluate an XPath expression and return all string results.</summary>
    List<string> SelectValues(string xpath);
}