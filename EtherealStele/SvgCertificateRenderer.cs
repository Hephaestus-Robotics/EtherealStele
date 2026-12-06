using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace EtherealStele;

/// <summary>Fills certificate placeholders in a trusted SVG template.</summary>
public sealed class SvgCertificateRenderer : ICertificateRenderer
{
    private static readonly Regex Placeholder = new(@"\{\{([A-Za-z][A-Za-z0-9]*)\}\}");
    private static readonly XName SvgRoot = XName.Get("svg", "http://www.w3.org/2000/svg");

    /// <inheritdoc />
    public string Render(CertificateTemplate template, CertificateData data)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(data);

        using var source = new StringReader(template.Svg);
        using var reader = XmlReader.Create(source, new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null
        });
        var document = XDocument.Load(reader, LoadOptions.PreserveWhitespace);
        if (document.Root is not { } root || root.Name != SvgRoot)
            throw new FormatException("The certificate template must have an SVG root in the SVG namespace.");

        var values = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["licenseId"] = data.Id.Value,
            ["chainId"] = data.License.License.ChainId.ToString(CultureInfo.InvariantCulture),
            ["contract"] = data.License.License.Contract,
            ["tokenId"] = data.License.License.TokenId.ToString(CultureInfo.InvariantCulture),
            ["owner"] = data.License.Owner.Value,
            ["tokenUri"] = data.License.TokenUri,
            ["productId"] = data.Product.Id.Value.ToString(CultureInfo.InvariantCulture),
            ["productKind"] = data.Product.Kind.ToString()
        };

        string Replace(string input) => Placeholder.Replace(input, match =>
            values.TryGetValue(match.Groups[1].Value, out var value) ? value : match.Value);

        foreach (var element in root.DescendantsAndSelf())
        {
            foreach (var attribute in element.Attributes())
            {
                if (!attribute.IsNamespaceDeclaration)
                    attribute.Value = Replace(attribute.Value);
            }
        }

        // Collect the text nodes before replacing any, including substituted CDATA as plain text.
        var textNodes = new List<XText>();
        foreach (var node in root.DescendantNodes())
        {
            if (node is XText text)
                textNodes.Add(text);
        }

        foreach (var text in textNodes)
        {
            var replacement = Replace(text.Value);
            if (replacement != text.Value)
                text.ReplaceWith(new XText(replacement));
        }

        return document.ToString(SaveOptions.DisableFormatting);
    }
}
