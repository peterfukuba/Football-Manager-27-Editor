using Fm27Editor.Core.Settings;

namespace Fm27Editor.Core.Tests;

[Collection("CurrencySetting")]
public sealed class CurrencyInputTests : IDisposable
{
    readonly string file = Path.Combine(Path.GetTempPath(), "fm27-currency-input-test-" + Guid.NewGuid().ToString("N") + ".txt");
    readonly CurrencyInfo before = CurrencySetting.Current;

    public CurrencyInputTests()
    {
        CurrencySetting.SettingPathOverride = file;
        CurrencySetting.Set(Get("GBP"));
    }

    public void Dispose()
    {
        CurrencySetting.Set(before);
        CurrencySetting.SettingPathOverride = null;
        if (File.Exists(file)) File.Delete(file);
    }

    static CurrencyInfo Get(string code) => CurrencySetting.Find(code) ?? throw new InvalidOperationException(code);

    [Fact]
    public void FormatEditable_formats_pounds_in_current_currency_without_symbol()
    {
        CurrencySetting.Set(Get("GBP"));
        Assert.Equal("15,000", CurrencySetting.FormatEditable(15_000));
        Assert.Equal("-1", CurrencySetting.FormatEditable(-1));

        CurrencySetting.Set(Get("EUR"));
        decimal expectedEur = CurrencySetting.ToDisplay(100_000);
        Assert.Equal(expectedEur.ToString("N0", System.Globalization.CultureInfo.InvariantCulture),
            CurrencySetting.FormatEditable(100_000));
    }

    [Fact]
    public void TryParseDisplay_handles_grouping_symbols_currency_signs_and_allowNone()
    {
        CurrencySetting.Set(Get("GBP"));
        Assert.True(CurrencySetting.TryParseDisplay("1,250,000", out long p1));
        Assert.Equal(1_250_000, p1);
        Assert.True(CurrencySetting.TryParseDisplay("1.250.000", out long p2));
        Assert.Equal(1_250_000, p2);
        Assert.True(CurrencySetting.TryParseDisplay("£2 500", out long p3));
        Assert.Equal(2500, p3);

        Assert.False(CurrencySetting.TryParseDisplay("", out _));
        Assert.True(CurrencySetting.TryParseDisplay("  ", out long none, allowNone: true));
        Assert.Equal(-1, none);

        Assert.False(CurrencySetting.TryParseDisplay("abc", out _));
        Assert.False(CurrencySetting.TryParseDisplay("12x4", out _));
    }

    [Fact]
    public void TryParseDisplay_preserves_original_pounds_when_display_value_is_unchanged()
    {
        CurrencySetting.Set(Get("KWD"));
        string shown = CurrencySetting.FormatEditable(3); // 1 KD
        Assert.Equal("1", shown);
        Assert.True(CurrencySetting.TryParseDisplay(shown, out long unchanged, originalPounds: 3));
        Assert.Equal(3, unchanged);

        Assert.True(CurrencySetting.TryParseDisplay("2", out long changed, originalPounds: 3));
        Assert.Equal(5, changed);

        CurrencySetting.Set(Get("VND"));
        string vndShown = CurrencySetting.FormatEditable(1_000_000);
        Assert.True(CurrencySetting.TryParseDisplay("₫" + vndShown, out long vndBack, originalPounds: 1_000_000));
        Assert.Equal(1_000_000, vndBack);
    }
}
