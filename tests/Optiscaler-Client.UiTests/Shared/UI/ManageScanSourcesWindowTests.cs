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

using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using FluentAssertions;
using OptiscalerClient.Tests.Common;
using OptiscalerClient.Views;
using Xunit;

namespace OptiscalerClient.Tests.Shared.UI;

[Trait("OS", "Shared")]
public class ManageScanSourcesWindowTests
{
    [AvaloniaFact]
    public void ItchToggle_ReflectsConfigAndPersistsOnSave()
    {
        using var isolated = new IsolatedComponentService();
        isolated.Service.Config.ScanSources.ScanItch = true;

        var window = new ManageScanSourcesWindow(null!, isolated.Service);
        window.Show();

        var toggle = window.FindControl<ToggleSwitch>("TglItch");
        toggle.Should().NotBeNull();
        toggle!.IsChecked.Should().BeTrue();

        toggle.IsChecked = false;
        var save = window.FindControl<Button>("BtnSave");
        save.Should().NotBeNull();
        save!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

        isolated.Service.Config.ScanSources.ScanItch.Should().BeFalse();

        // Verify the change actually reached disk, not just the in-memory config object.
        var saved = System.Text.Json.JsonDocument.Parse(
            File.ReadAllText(Path.Combine(isolated.Root, "config.json")));
        saved.RootElement.GetProperty("ScanSources").GetProperty("ScanItch").GetBoolean().Should().BeFalse();
    }

    [AvaloniaFact]
    public void PlatformSpecificSources_VisibilityMatchesCurrentOs()
    {
        using var isolated = new IsolatedComponentService();
        var window = new ManageScanSourcesWindow(null!, isolated.Service);

        var itch = window.FindControl<Border>("GridItch");
        var lutris = window.FindControl<Border>("GridLutris");
        var epic = window.FindControl<Border>("GridEpic");

        itch.Should().NotBeNull();
        itch!.IsVisible.Should().BeTrue("itch.io is available on every supported OS");
        lutris!.IsVisible.Should().Be(!OperatingSystem.IsWindows());
        epic!.IsVisible.Should().Be(OperatingSystem.IsWindows());
    }
}
