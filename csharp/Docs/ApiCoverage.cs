using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using HtmlAgilityPack;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

internal static class ApiCoverage
{
    // Compiler XML also contains internal source-generator output. Only require
    // headings for externally visible symbols, including protected overrides.
    private static IEnumerable<ISymbol> VisibleMembers(INamespaceOrTypeSymbol parent)
    {
        foreach (var member in parent.GetMembers())
        {
            if (member is INamespaceSymbol ns)
            {
                foreach (var symbol in VisibleMembers(ns))
                {
                    yield return symbol;
                }
                continue;
            }

            if (member.DeclaredAccessibility is not (Accessibility.Public or Accessibility.Protected or Accessibility.ProtectedOrInternal))
            {
                continue;
            }

            yield return member;
            if (member is INamedTypeSymbol type)
            {
                foreach (var symbol in VisibleMembers(type))
                {
                    yield return symbol;
                }
            }
        }
    }

    private static IEnumerable<string> DocumentedApi(string xml)
    {
        var ids = XDocument.Load(xml).Descendants("member").Select(node => (string)node.Attribute("name")).ToHashSet();
        var reference = MetadataReference.CreateFromFile(Path.ChangeExtension(xml, ".dll"));
        var compilation = CSharpCompilation.Create("Coverage", references: [reference]);
        var assembly = (IAssemblySymbol)compilation.GetAssemblyOrModuleSymbol(reference);
        foreach (var member in VisibleMembers(assembly.GlobalNamespace))
        {
            var id = member.GetDocumentationCommentId();
            // The compiler does not emit XML for implicit constructors or property accessors.
            if (id != null && ids.Contains(id))
            {
                yield return id[2..];
            }
        }
    }

    public static void Check(string site, string[] xmlFiles)
    {
        var rendered = new HashSet<string>();
        foreach (var file in Directory.EnumerateFiles(Path.Combine(site, "api"), "Platform.Memory.*.html"))
        {
            var page = new HtmlDocument();
            page.Load(file);
            foreach (var heading in page.DocumentNode.SelectNodes("//h1[@data-uid] | //h4[@data-uid]"))
            {
                var uid = heading.Attributes["data-uid"].Value;
                var summary = heading.SelectSingleNode("following-sibling::*[1][contains(@class, 'summary')]");
                if (string.IsNullOrWhiteSpace(summary?.InnerText))
                {
                    throw new InvalidDataException($"Missing rendered summary for {uid} in {file}");
                }
                rendered.Add(uid);
            }
        }

        foreach (var xml in xmlFiles)
        {
            var expected = DocumentedApi(xml).ToHashSet();
            var missing = expected.Except(rendered).ToArray();
            if (expected.Count == 0 || missing.Length != 0)
            {
                throw new InvalidDataException($"Check {xml}. Missing DocFX headings: {string.Join(", ", missing)}");
            }
            Console.WriteLine($"Verified {expected.Count} public and protected documentation IDs from {xml} against {rendered.Count} summaries.");
        }
    }
}
