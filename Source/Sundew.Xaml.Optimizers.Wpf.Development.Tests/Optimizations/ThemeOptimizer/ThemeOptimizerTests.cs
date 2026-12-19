// --------------------------------------------------------------------------------------------------------------------
// <copyright file="ThemeOptimizerTests.cs" company="Sundews">
// Copyright (c) Sundews. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>
// --------------------------------------------------------------------------------------------------------------------

namespace Sundew.Xaml.Optimizers.Wpf.Development.Tests.Optimizations.ThemeOptimizer;

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Xml.Linq;
using AwesomeAssertions;
using Sundew.Base.Collections;
using Sundew.Xaml.Optimization;
using Sundew.Xaml.Optimization.Xml;
using Sundew.Xaml.Optimizers.Wpf.Theme;

public class ThemeOptimizerTests
{
    private const string WinNewLine = "\r\n";

    private const string UnixNewLine = "\n";

    private readonly ProjectInfo projectInfo;
    private readonly XamlPlatformInfo xamlPlatformInfo;

    public ThemeOptimizerTests()
    {
        this.xamlPlatformInfo = new XamlPlatformInfo(XamlPlatform.WPF, Constants.WpfPresentationNamespace, Constants.WpfXamlNamespace);
        this.projectInfo = ProjectInfoHelper.ForTesting<ThemeOptimizerTests>(false, projectDirectory: new FileInfo(typeof(ThemeOptimizerTests).Assembly.Location).Directory?.FullName ?? string.Empty);
    }

    [Test]
    public async Task OptimizeAsync_Then_ResultShouldBeExpectedResult()
    {
        var testee = new ThemeOptimizer(new ThemeOptimizerSettings("Themes", "Modes"));

        var result = await testee.OptimizeAsync(await this.GetXamlFiles(), this.xamlPlatformInfo, this.projectInfo);

        result.IsSuccess.Should().BeTrue();
    }

    [Test]
    public async Task OptimizeAsync_Then_UpdatedFilesShouldKeepTheirLineCount()
    {
        var testee = new ThemeOptimizer(new ThemeOptimizerSettings("Themes", "Modes"));

        var result = await testee.OptimizeAsync(await this.GetXamlFiles(), this.xamlPlatformInfo, this.projectInfo);

        var updatedFiles = result.XamlFileChanges.Where(x => x.Action == XamlFileAction.Update).Select(x => x.File).ToArray();
        updatedFiles.Select(x => Path.GetFileName(Path.GetDirectoryName(x.Reference.Path)) + "/" + Path.GetFileName(x.Reference.Path))
            .Should().Contain(["Modes/Light.xaml", "Modes/Dark.xaml"]);
        foreach (var updatedFile in updatedFiles)
        {
            var sourceDocument = XDocument.Parse(await File.ReadAllTextAsync(updatedFile.Reference.Path), LoadOptions.PreserveWhitespace);
            CountLineBreaksInText(updatedFile.Document).Should().Be(CountLineBreaksInText(sourceDocument), updatedFile.Reference.Path);
        }
    }

    [Test]
    public async Task OptimizeAsync_When_ThemeModeHasNoMergedDictionaries_Then_SharedModeFileShouldBeMergedRightAfterTheStartTag()
    {
        var testee = new ThemeOptimizer(new ThemeOptimizerSettings("Themes", "Modes"));

        var result = await testee.OptimizeAsync(await this.GetXamlFiles(), this.xamlPlatformInfo, this.projectInfo);

        var skyLight = result.XamlFileChanges.Single(x => x.Action == XamlFileAction.Update && x.File.Reference.Path.EndsWith(Path.Combine("Sky", "Modes", "Light.xaml"), StringComparison.Ordinal)).File;
        var mergedDictionaries = skyLight.Document.Root?.FirstNode as XElement;
        mergedDictionaries?.Name.LocalName.Should().Be("ResourceDictionary.MergedDictionaries");
        mergedDictionaries?.Elements().Select(x => x.Attribute("Source")?.Value).Should().ContainSingle().Which.Should().EndWith("Modes/Light/Shared.xaml");
        CountLineBreaksInText(mergedDictionaries!).Should().Be(0);
    }

    [Test]
    public async Task OptimizeAsync_When_ThemeModeHasMergedDictionaries_Then_SharedModeFileShouldBeMergedOnTheLineOfTheLastMergedDictionary()
    {
        var testee = new ThemeOptimizer(new ThemeOptimizerSettings("Themes", "Modes"));

        var result = await testee.OptimizeAsync(await this.GetXamlFiles(), this.xamlPlatformInfo, this.projectInfo);

        var forrestLight = result.XamlFileChanges.Single(x => x.Action == XamlFileAction.Update && x.File.Reference.Path.EndsWith(Path.Combine("Forrest", "Modes", "Light.xaml"), StringComparison.Ordinal)).File;
        var mergedDictionaryElements = forrestLight.Document.Descendants().Single(x => x.Name.LocalName == "ResourceDictionary.MergedDictionaries").Elements().ToArray();
        mergedDictionaryElements.Should().HaveCount(2);
        mergedDictionaryElements[0].NextNode.Should().BeOfType<XText>().Which.Value.Should().Be(" ");
        mergedDictionaryElements[1].Attribute("Source")?.Value.Should().EndWith("Modes/Light/Shared.xaml");
    }

    private static int CountLineBreaksInText(XContainer container)
    {
        return container.DescendantNodes().OfType<XText>().Sum(x => x.Value.Count(c => c == '\n'));
    }

    private static string GetLineEnding(XDocument xDocument)
    {
        var element = xDocument.Root;
        if (element != null)
        {
            var node = element.FirstNode;
            for (var i = 0; i < 10; i++)
            {
                if (node is XText xText)
                {
                    var text = xText.Value;
                    if (text != null)
                    {
                        if (text.Contains(WinNewLine))
                        {
                            return WinNewLine;
                        }

                        if (text.Contains(UnixNewLine))
                        {
                            return UnixNewLine;
                        }
                    }
                }

                node = element.Elements()?.FirstOrDefault()?.FirstNode;
            }
        }

        return Environment.NewLine;
    }

    private async Task<XamlFiles> GetXamlFiles()
    {
        var files = new DirectoryInfo(Path.Combine(new FileInfo(typeof(ThemeOptimizerTests).Assembly.Location).Directory?.FullName ?? string.Empty, "Themes")).GetFiles("*.xaml", SearchOption.AllDirectories).Select(x => new FileReference(x.FullName, Path.GetRelativePath(this.projectInfo.ProjectDirectory.FullName, x.FullName)));
        return new XamlFiles((await files.SelectAsync(async fileReference =>
        {
            var xDocument = XDocument.Parse(
                await File.ReadAllTextAsync(fileReference.Path),
                LoadOptions.PreserveWhitespace | LoadOptions.SetLineInfo | LoadOptions.SetBaseUri);
            return new XamlFile(
                xDocument,
                fileReference,
                GetLineEnding(xDocument));
        })).ToArray());
    }

    private class FileReference : IFileReference
    {
        public FileReference(string path, string id)
        {
            this.Path = path;
            this.Id = id;
        }

        public string Id { get; }

        public BuildAction BuildAction => BuildAction.Page;

        public string Path { get; }

        public IReadOnlyCollection<string> Names => [];

        public int Index => 0;

        public string this[string name] => string.Empty;

        public override string ToString()
        {
            return this.Path;
        }
    }
}
