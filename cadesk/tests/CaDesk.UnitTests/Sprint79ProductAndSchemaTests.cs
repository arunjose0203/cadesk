using CaDesk.Application.Compliance;
using CaDesk.Domain.Features;

namespace CaDesk.UnitTests;

public sealed class Sprint79ProductAndSchemaTests
{
    [Fact]
    public void Indian_period_helper_switches_on_ist_april_first_boundary()
    {
        // 31 March 2026 23:59:59 IST = 2026-03-31 18:29:59 UTC -> still FY 2025-26
        var beforeCutoff = StatutorySchemaRegistry.CurrentIndianPeriods(new DateTime(2026, 3, 31, 18, 29, 59, DateTimeKind.Utc));
        Assert.Equal("2025-26", beforeCutoff.Fy);
        Assert.Equal("2026-27", beforeCutoff.Ay);

        // 1 April 2026 00:00:01 IST = 2026-03-31 18:30:01 UTC -> rolls into FY 2026-27
        var afterCutoff = StatutorySchemaRegistry.CurrentIndianPeriods(new DateTime(2026, 3, 31, 18, 30, 1, DateTimeKind.Utc));
        Assert.Equal("2026-27", afterCutoff.Fy);
        Assert.Equal("2027-28", afterCutoff.Ay);
    }

    [Fact]
    public void Parse_start_year_handles_ay_fy_and_bare_period_strings()
    {
        Assert.Equal(2026, StatutorySchemaRegistry.ParseStartYear("AY 2026-27"));
        Assert.Equal(2025, StatutorySchemaRegistry.ParseStartYear("FY 2025-26"));
        Assert.Equal(2027, StatutorySchemaRegistry.ParseStartYear("2027-28"));
        Assert.Null(StatutorySchemaRegistry.ParseStartYear(null));
        Assert.Null(StatutorySchemaRegistry.ParseStartYear("N/A"));
    }

    [Fact]
    public void Schema_catalog_is_current_for_fy_2026_27_filing_year_and_flags_ay_2027_28_income_tax_act_2025_transition()
    {
        var dec2026 = new DateTime(2026, 12, 31, 10, 0, 0, DateTimeKind.Utc);

        // Active filing cycle on Dec 31, 2026:
        // AY 2026-27 ITR/3CD, FY 2026-27 TDS/GSTR-1, FY 2025-26 GSTR-9 -> all current.
        var defaultCatalog = StatutorySchemaRegistry.GetCatalog(dec2026);
        Assert.All(defaultCatalog, s => Assert.False(s.IsStale));
        Assert.All(defaultCatalog, s => Assert.Null(s.Warning));

        // Selecting AY 2027-28 export (first Income-tax Act, 2025 AY) warns on ITR-1..7 and Form 3CD
        var itr1Future = StatutorySchemaRegistry.EvaluateSchema("ITR-1", dec2026, "AY 2027-28");
        Assert.NotNull(itr1Future);
        Assert.True(itr1Future.IsStale);
        Assert.Contains("AY 2026-27", itr1Future.Warning);
        Assert.Contains("AY 2027-28", itr1Future.Warning);
        Assert.Contains("Income-tax Act, 2025", itr1Future.RefreshNotes);

        var form3CdFuture = StatutorySchemaRegistry.EvaluateSchema("FORM-3CD", dec2026, "AY 2027-28");
        Assert.NotNull(form3CdFuture);
        Assert.True(form3CdFuture.IsStale);

        // Exporting FY 2026-27 GSTR-9 (beyond verified FY 2025-26 rules) triggers stale alert
        var gstr9Future = StatutorySchemaRegistry.EvaluateSchema("GSTR-9", dec2026, "FY 2026-27");
        Assert.NotNull(gstr9Future);
        Assert.True(gstr9Future.IsStale);
        Assert.Contains("FY 2025-26", gstr9Future.Warning);
    }

    [Fact]
    public void Schema_catalog_turns_stale_automatically_after_april_2027_rollover()
    {
        var apr2027 = new DateTime(2027, 4, 2, 10, 0, 0, DateTimeKind.Utc);
        var catalog = StatutorySchemaRegistry.GetCatalog(apr2027);

        foreach (var key in new[] { "ITR-1", "FORM-3CD", "TDS-FVU", "GSTR-1", "GSTR-9", "CALENDAR" })
        {
            var entry = catalog.Single(s => s.Key == key);
            Assert.True(entry.IsStale, $"Expected {key} to flag stale on {apr2027:yyyy-MM-dd}");
            Assert.False(string.IsNullOrWhiteSpace(entry.Warning));
        }
    }

    [Fact]
    public void Experimental_and_external_gateway_features_stay_disabled_by_default()
    {
        Assert.Contains(FeatureKeys.Banking, FeatureKeys.DisabledByDefault);
        Assert.Contains(FeatureKeys.EInvoicing, FeatureKeys.DisabledByDefault);
        Assert.Contains(FeatureKeys.TaxCopilot, FeatureKeys.DisabledByDefault);
        Assert.Contains(FeatureKeys.LedgerSync, FeatureKeys.DisabledByDefault);
    }
}
