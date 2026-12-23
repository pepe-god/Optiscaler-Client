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
using FluentAssertions;
using OptiscalerClient.Tests.Common;
using OptiscalerClient.Views;
using Xunit;

namespace OptiscalerClient.Tests.Shared.UI;

[Trait("OS", "Shared")]
public class InitialScanPromptWindowTests
{
    [AvaloniaFact]
    public void ItchToggle_ReflectsConfiguredScanSource()
    {
        using var isolated = new IsolatedComponentService();
        isolated.Service.Config.ScanSources.ScanItch = false;

        // Not shown: the constructor still loads the saved settings, and this dialog requires a
        // real owner window before it can safely be mapped.
        var window = new InitialScanPromptWindow(null!, isolated.Service);

        var toggle = window.FindControl<ToggleSwitch>("TglItch");
        toggle.Should().NotBeNull();
        toggle!.IsChecked.Should().BeFalse();
    }
}
