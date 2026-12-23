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

using System.IO.Compression;
using System.Text;
using OptiscalerClient.Helpers;
using Xunit;

namespace OptiscalerClient.Tests;

public class ItchReceiptHelperTests
{
    private static Stream Gzip(string json)
    {
        var stream = new MemoryStream();
        using (var gzip = new GZipStream(stream, CompressionLevel.Optimal, leaveOpen: true))
        {
            var bytes = Encoding.UTF8.GetBytes(json);
            gzip.Write(bytes, 0, bytes.Length);
        }
        stream.Position = 0;
        return stream;
    }

    [Fact]
    public void ParseNewReceipt_ReadsGameTitleAndId()
    {
        using var stream = Gzip("""{"game":{"id":12345,"title":"Overland"},"files":[]}""");

        var info = ItchReceiptHelper.ParseNewReceipt(stream);

        Assert.NotNull(info);
        Assert.Equal("Overland", info!.Title);
        Assert.Equal("12345", info.GameId);
    }

    [Fact]
    public void ParseNewReceipt_ReturnsNullForCorruptOrUnrelatedData()
    {
        using var notGzip = new MemoryStream(Encoding.UTF8.GetBytes("not a receipt"));
        Assert.Null(ItchReceiptHelper.ParseNewReceipt(notGzip));

        using var unrelated = Gzip("""{"files":[]}""");
        Assert.Null(ItchReceiptHelper.ParseNewReceipt(unrelated));
    }

    [Fact]
    public void ParseLegacyReceipt_ReadsCaveGameIdWithoutTitle()
    {
        var info = ItchReceiptHelper.ParseLegacyReceipt(
            """{"cave":{"id":"abc","gameId":456,"uploadId":1},"files":["game.exe"]}""");

        Assert.NotNull(info);
        Assert.Null(info!.Title);
        Assert.Equal("456", info.GameId);
    }

    [Fact]
    public void ParseLegacyReceipt_ReturnsNullForMalformedJson()
    {
        Assert.Null(ItchReceiptHelper.ParseLegacyReceipt("not json"));
        Assert.Null(ItchReceiptHelper.ParseLegacyReceipt("""{"files":[]}"""));
    }

    [Fact]
    public void ParseInstallLocations_AcceptsObjectMapAndStringArray()
    {
        var paths = ItchReceiptHelper.ParseInstallLocations(
            """{"installLocations":{"appdata":{"id":"appdata","path":"/games/itch"},"second":"/games/other"}}""");

        Assert.Equal(["/games/itch", "/games/other"], paths);

        var arrayPaths = ItchReceiptHelper.ParseInstallLocations(
            """{"installLocations":["/a",{"path":"/b"},{"id":"no-path"}]}""");

        Assert.Equal(["/a", "/b"], arrayPaths);
    }

    [Fact]
    public void ParseInstallLocations_IgnoresMalformedInput()
    {
        Assert.Empty(ItchReceiptHelper.ParseInstallLocations("not json"));
        Assert.Empty(ItchReceiptHelper.ParseInstallLocations("""{"other":true}"""));
    }

    [Fact]
    public void DeriveNameFromFolder_TurnsSlugsIntoReadableNames()
    {
        Assert.Equal("Overland", ItchReceiptHelper.DeriveNameFromFolder("overland"));
        Assert.Equal("My Game 2", ItchReceiptHelper.DeriveNameFromFolder("my_game 2"));
        Assert.Equal("Game 12345", ItchReceiptHelper.DeriveNameFromFolder("game-12345"));
        Assert.Equal("", ItchReceiptHelper.DeriveNameFromFolder(""));
    }
}
