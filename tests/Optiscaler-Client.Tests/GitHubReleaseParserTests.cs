// OptiScaler Client - A frontend for managing OptiScaler installations
// Copyright (C) 2026 Agustín Montaña (Agustinm28)
//
// This program is free software: you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation, either version 3 of the License, or
// (at your option) any later version.
//
// This program is distributed in the hope that it will be useful,
// but WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the
// GNU General Public License for more details.
//
// You should have received a copy of the GNU General Public License
// along with this program. If not, see <https://www.gnu.org/licenses/>.

using System.Text.Json;
using OptiscalerClient.Helpers;
using Xunit;

namespace OptiscalerClient.Tests;

public class GitHubReleaseParserTests
{
    private static JsonElement Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.Clone();
    }

    [Theory]
    [InlineData("v1.2.3", "1.2.3")]
    [InlineData("V2.0", "2.0")]
    [InlineData("3.0-beta", "3.0-beta")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void NormalizeVersion_StripsSingleLeadingV(string? tag, string expected)
    {
        Assert.Equal(expected, GitHubReleaseParser.NormalizeVersion(tag));
    }

    [Fact]
    public void TryGetVersion_RejectsMissingOrEmptyTag()
    {
        Assert.False(GitHubReleaseParser.TryGetVersion(Parse("{}"), out _));
        Assert.False(GitHubReleaseParser.TryGetVersion(Parse("""{"tag_name":""}"""), out _));
        Assert.True(GitHubReleaseParser.TryGetVersion(Parse("""{"tag_name":"v0.7.1"}"""), out var v));
        Assert.Equal("0.7.1", v);
    }

    [Fact]
    public void IsPrerelease_OnlyTrueForBooleanTrue()
    {
        Assert.True(GitHubReleaseParser.IsPrerelease(Parse("""{"prerelease":true}""")));
        Assert.False(GitHubReleaseParser.IsPrerelease(Parse("""{"prerelease":false}""")));
        Assert.False(GitHubReleaseParser.IsPrerelease(Parse("""{"prerelease":"true"}""")));
        Assert.False(GitHubReleaseParser.IsPrerelease(Parse("{}")));
    }

    [Fact]
    public void GetAssets_SkipsEntriesWithoutUsableUrl()
    {
        var release = Parse("""
        {
          "assets": [
            {"name":"no-url"},
            {"name":"empty","browser_download_url":""},
            {"name":"slot.asi","browser_download_url":"https://example/slot.asi"},
            {"browser_download_url":"https://example/nameless.zip"}
          ]
        }
        """);
        var assets = GitHubReleaseParser.GetAssets(release).ToList();
        Assert.Equal(2, assets.Count);
        Assert.Equal(("slot.asi", "https://example/slot.asi"), assets[0]);
        Assert.Equal(("", "https://example/nameless.zip"), assets[1]);
    }

    [Fact]
    public void SelectAssetUrl_ReturnsFirstMatchingAsset()
    {
        var release = Parse("""
        {"assets":[
          {"name":"README.md","browser_download_url":"https://example/README.md"},
          {"name":"tool.zip","browser_download_url":"https://example/tool.zip"},
          {"name":"other.zip","browser_download_url":"https://example/other.zip"}
        ]}
        """);
        Assert.Equal("https://example/tool.zip",
            GitHubReleaseParser.SelectAssetUrl(release, (name, _) => name.EndsWith(".zip")));
        Assert.Null(GitHubReleaseParser.SelectAssetUrl(release, (name, _) => name.EndsWith(".exe")));
    }

    [Fact]
    public void SelectArchiveUrl_MatchesNameExtensions()
    {
        var release = Parse("""
        {"assets":[
          {"name":"readme.txt","browser_download_url":"https://example/readme.txt"},
          {"name":"pkg.7z","browser_download_url":"https://example/pkg.7z"}
        ]}
        """);
        Assert.Equal("https://example/pkg.7z",
            GitHubReleaseParser.SelectArchiveUrl(release, ".zip", ".7z"));
    }

    [Fact]
    public void SelectUrlByExtension_IgnoresAssetName()
    {
        var release = Parse("""
        {"assets":[
          {"name":"noext","browser_download_url":"https://example/download.7z?sig=1"},
          {"name":"weird","browser_download_url":"https://example/download.zip"}
        ]}
        """);
        Assert.Equal("https://example/download.zip",
            GitHubReleaseParser.SelectUrlByExtension(release, ".zip"));
        Assert.Null(GitHubReleaseParser.SelectUrlByExtension(release, ".tar.gz"));
    }

    [Fact]
    public void ReadSingleReleaseVersion_StripsV()
    {
        Assert.Equal("1.2.0", GitHubReleaseParser.ReadSingleReleaseVersion("""{"tag_name":"v1.2.0"}"""));
        Assert.Null(GitHubReleaseParser.ReadSingleReleaseVersion("{}"));
    }
}
