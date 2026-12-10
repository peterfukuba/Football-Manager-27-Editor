using Fm27Editor.App;
using Fm27Editor.Core.Presets;

namespace Fm27Editor.App.Tests;

public sealed class ForceAcceptTransferUiTests
{
    [Fact]
    public void StateSummary_formats_not_installed_with_or_without_managed_clubs()
    {
        Assert.Equal("Not installed · no managed club found",
            ForceAcceptTransferFormat.StateSummary(null, []));
        Assert.Equal("Not installed · managed clubs: Arsenal (602)",
            ForceAcceptTransferFormat.StateSummary(null, [(602, "Arsenal")]));
    }

    [Fact]
    public void StateSummary_formats_active_and_disabled_hook_states()
    {
        var active = new ForceTransferOffersState(0x1000, 0x2000, true, 5, 2, [602], []);
        Assert.Equal("On · offers seen 5 · accepted 2 · clubs: Arsenal (602)",
            ForceAcceptTransferFormat.StateSummary(active, [(602, "Arsenal")]));

        var off = new ForceTransferOffersState(0x1000, 0x2000, false, 10, 3, [999], []);
        Assert.Equal("Off · offers seen 10 · accepted 3 · clubs: club 999",
            ForceAcceptTransferFormat.StateSummary(off, []));
    }

    [Fact]
    public void ActionLabel_tracks_enabled_state()
    {
        Assert.Equal("Turn on", ForceAcceptTransferFormat.ActionLabel(null));
        Assert.Equal("Turn on", ForceAcceptTransferFormat.ActionLabel(new ForceTransferOffersState(1, 2, false, 0, 0, [], [])));
        Assert.Equal("Turn off", ForceAcceptTransferFormat.ActionLabel(new ForceTransferOffersState(1, 2, true, 0, 0, [], [])));
    }
}
