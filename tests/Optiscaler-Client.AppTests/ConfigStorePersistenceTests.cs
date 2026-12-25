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
using OptiscalerClient.Models;
using OptiscalerClient.Services;
using Xunit;

namespace OptiscalerClient.AppTests;

public sealed class ConfigStorePersistenceTests
{
    [Fact]
    public void FreshConfiguration_WithNaNWindowPosition_RoundTripsThroughGeneratedContext()
    {
        var config = new AppConfiguration();
        Assert.True(double.IsNaN(config.WindowLeft));
        Assert.True(double.IsNaN(config.WindowTop));

        var json = JsonSerializer.Serialize(config, OptimizerContext.Default.AppConfiguration);
        var roundTripped = JsonSerializer.Deserialize(json, OptimizerContext.Default.AppConfiguration);

        Assert.NotNull(roundTripped);
        Assert.True(double.IsNaN(roundTripped!.WindowLeft));
        Assert.True(double.IsNaN(roundTripped.WindowTop));
    }

    [Fact]
    public void Save_FreshConfigurationWithNaNWindowPosition_PersistsBothFiles()
    {
        var root = Path.Combine(Path.GetTempPath(), "OptiscalerClientConfigTest_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var configPath = Path.Combine(root, "config.json");
            var statePath = Path.Combine(root, "ui-state.json");
            var store = new ConfigStore(configPath, new UiStateStore(statePath));

            var config = store.Load();
            Assert.True(double.IsNaN(config.WindowLeft));
            config.Language = "tr";
            store.Save(config);

            Assert.True(File.Exists(configPath));
            Assert.True(File.Exists(statePath));

            var saved = JsonDocument.Parse(File.ReadAllText(configPath)).RootElement;
            Assert.Equal("tr", saved.GetProperty("Language").GetString());

            var state = JsonSerializer.Deserialize(
                File.ReadAllText(statePath), UiStateJsonContext.Default.UiState);
            Assert.NotNull(state);
            Assert.True(double.IsNaN(state!.WindowLeft));
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch { }
        }
    }
}
