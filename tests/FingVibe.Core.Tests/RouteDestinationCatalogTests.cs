using FingVibe.App;
using FingVibe.Core.RouteMap;
using Xunit;

namespace FingVibe.Core.Tests;

public sealed class RouteDestinationCatalogTests
{
    [Fact]
    public void BundledCatalogPassesTheOfflineChecks()
    {
        var catalog = RouteDestinationCatalog.LoadBundled();

        Assert.Empty(catalog.Validate());
        Assert.NotEmpty(catalog.Countries);
        Assert.Equal(RouteDestinationCatalog.MaximumCompanies, catalog.Companies.Count);
    }

    [Fact]
    public void ValidationNamesEveryBrokenRule()
    {
        var entries = Enumerable.Range(1, 6)
            .Select(index => new RouteDestinationEntry($"www.site{index}.es", $"Site {index}", "University", "Madrid", "Curated", "2026-12-02"))
            .ToArray();
        var catalog = new RouteDestinationCatalog("other-schema",
        [
            new("ES", "Spain", entries),
            new("es", "Spain lowercase", [new("www.site1.es", "", "University", null, "", "02/12/2026")]),
            new("QQ", "Not a country", [new("https://www.example.com/", "Example", "University", "Nowhere", "Curated", "2026-12-02")])
        ],
        [
            new("www.apple.com", "Apple", "Company", null, "Wikidata Q312", "2026-12-02", 1, 1_000, "2026-11-14"),
            new("www.microsoft.com", "Microsoft", "Company", null, "Wikidata Q2283", "2026-12-02", 3, 2_000, null)
        ]);

        var errors = catalog.Validate();

        Assert.Contains("Unsupported schema 'other-schema'; expected 'fingvibe-route-destinations-v1'.", errors);
        Assert.Contains("Country 'ES' has 6 destinations; expected 1 to 5.", errors);
        Assert.Contains("Country 'es' is not an ISO 3166-1 alpha-2 code.", errors);
        Assert.Contains("Country 'QQ' is not an ISO 3166-1 alpha-2 code.", errors);
        Assert.Contains("Country 'es' destination 'www.site1.es' appears more than once.", errors);
        Assert.Contains("Country 'es' destination 'www.site1.es' has no name.", errors);
        Assert.Contains("Country 'es' destination 'www.site1.es' has no source.", errors);
        Assert.Contains("Country 'es' destination 'www.site1.es' has no valid verification date.", errors);
        Assert.Contains("Country 'es' destination 'www.site1.es' has no city.", errors);
        Assert.Contains("Country 'QQ' destination 'https://www.example.com/' is not a lowercase hostname.", errors);
        Assert.Contains("Company 'www.microsoft.com' has rank 3; ranks must run 1 to 2.", errors);
        Assert.Contains("Company 'www.microsoft.com' has no valid market-value date.", errors);
        Assert.Contains("Company 'www.microsoft.com' is worth more than the company ranked above it.", errors);
    }

    [Fact]
    public void ValidationLimitsTheCompanyList()
    {
        var companies = Enumerable.Range(1, 101).Select(rank => new RouteDestinationEntry($"www.company{rank}.com",
            $"Company {rank}", "Company", null, "Wikidata", "2026-12-02", rank, 1_000_000L - rank, "2026-11-14")).ToArray();

        var errors = new RouteDestinationCatalog(RouteDestinationCatalog.Schema, [], companies).Validate();

        Assert.Equal(["The company list has 101 entries; the maximum is 100."], errors);
    }

    [Fact]
    public void ParseRejectsUnknownFields()
    {
        Assert.ThrowsAny<System.Text.Json.JsonException>(() => RouteDestinationCatalog.Parse(
            """{ "schema": "fingvibe-route-destinations-v1", "countries": [], "companies": [], "extra": 1 }"""));
    }

    [Fact]
    public void SearchMatchesCountryOrganizationAndHostnameIgnoringCaseAndAccents()
    {
        var catalog = RouteMapReviewFixture.Destinations;

        Assert.Equal(["www.rediris.es", "www.upm.es", "www.ucm.es", "www.uv.es", "www.us.es"],
            catalog.Search("spain").Select(match => match.Entry.Hostname));
        Assert.Equal(["www.ucm.es"], catalog.Search("Complutense").Select(match => match.Entry.Hostname));
        Assert.Equal(["www.rediris.es"], catalog.Search("REDIRIS").Select(match => match.Entry.Hostname));
        Assert.Equal(["www.uv.es"], catalog.Search("valéncia").Select(match => match.Entry.Hostname));
        Assert.Equal(["www.upm.es", "www.ucm.es"], catalog.Search("madrid university").Select(match => match.Entry.Hostname));
        Assert.Empty(catalog.Search("   "));
        Assert.Empty(catalog.Search("no such place"));
    }

    [Fact]
    public void SearchKeepsGroupsTogetherAndRanksPrefixMatchesFirst()
    {
        var matches = RouteMapReviewFixture.Destinations.Search("c");

        Assert.Equal(["Czechia", "Spain", "World's largest companies"], matches.Select(match => match.GroupName).Distinct());
        var groups = matches.Select(match => match.GroupName).ToArray();
        Assert.Equal(groups.Distinct().Count(), groups.Where((group, index) => index == 0 || groups[index - 1] != group).Count());
        Assert.Equal(["www.apple.com", "www.microsoft.com", "www.amazon.com"],
            RouteMapReviewFixture.Destinations.Search(".com").Select(match => match.Entry.Hostname));
        Assert.Equal(2, RouteMapReviewFixture.Destinations.Search("c", limit: 2).Count);
    }

    [Fact]
    public void SuggestionRowsHeadEachGroupAndSpeakTheWholeSuggestion()
    {
        var culture = System.Globalization.CultureInfo.CurrentCulture;
        System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo("en-US");
        try
        {
            var rows = RouteMapPresentation.SuggestionRows(RouteMapReviewFixture.Destinations.Search("m"));

            var spain = rows.Single(row => row.Hostname == "www.upm.es");
            Assert.Equal("Spain", spain.GroupHeader);
            Assert.Equal("Representative destinations · located in Spain", spain.GroupNote);
            Assert.Equal("Madrid", spain.Detail);
            Assert.Equal("www.upm.es, Technical University of Madrid, Madrid, Spain", spain.ToString());
            Assert.Null(rows.Single(row => row.Hostname == "www.ucm.es").GroupHeader);

            var apple = rows.Single(row => row.Hostname == "www.apple.com");
            Assert.Equal("World's largest companies", apple.GroupHeader);
            Assert.Equal("By market value on the date shown · Wikidata", apple.GroupNote);
            var microsoft = rows.Single(row => row.Hostname == "www.microsoft.com");
            Assert.Null(microsoft.GroupHeader);
            Assert.Equal("$3.9T · Nov 2026", microsoft.Detail);
            Assert.Equal("www.microsoft.com, Microsoft, number 2 of the world's largest companies, market value 3.9 trillion US dollars on 14 November 2026",
                microsoft.AccessibleText);
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = culture;
        }
    }
}
