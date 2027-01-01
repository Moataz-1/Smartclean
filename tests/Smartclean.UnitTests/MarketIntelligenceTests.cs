using Microsoft.AspNetCore.Authorization;
using Smartclean.API.Controllers;
using Smartclean.Application.Interfaces.MarketIntelligence;
using Smartclean.Application.Services.MarketIntelligence;
using Smartclean.Contracts.DTO.MarketIntelligence;
using Smartclean.Domain.Constants;

namespace Smartclean.UnitTests;

// Compatible with xUnit v2 and the independent v3 upgrade branch.
#pragma warning disable xUnit1051

public sealed class MarketIntelligenceTests
{
    private static MarketImportRow Row() => new(Guid.NewGuid(),Guid.NewGuid(),Guid.NewGuid(),
        "Test GmbH","sme","gifhorn","Büro","Gifhorn",null,"Büroreinigung","Synthetische Quelle");

    [Fact]
    public void InputValidatesAndNormalizes()
    {
        var row=Row() with { Name=" Test GmbH " };
        var result=MarketInput.Validate(new("manual",true,[row]));
        Assert.Equal("Test GmbH",Assert.Single(result.Rows).Name);
        Assert.Equal("TEST GMBH",MarketInput.NormalizeName("Test  GmbH"));
    }

    [Theory]
    [InlineData("=SUM(1,2)")]
    [InlineData("@cmd")]
    [InlineData("<script>")]
    [InlineData(" ")]
    public void InvalidInputRejected(string name) =>
        Assert.Equal(400,Assert.Throws<MarketFailure>(()=>MarketInput.Validate(new("manual",true,[Row() with { Name=name }]))).Status);

    [Fact]
    public void UnapprovedAndDuplicateInputsRejected()
    {
        var row=Row();
        Assert.Throws<MarketFailure>(()=>MarketInput.Validate(new("google_places",true,[row])));
        Assert.Throws<MarketFailure>(()=>MarketInput.Validate(new("manual",false,[row])));
        Assert.Throws<MarketFailure>(()=>MarketInput.Validate(new("manual",true,[row,row])));
        Assert.Throws<MarketFailure>(()=>MarketInput.Validate(new("manual",true,[row with { Website="http://example.invalid" }])));
        Assert.Throws<MarketFailure>(()=>MarketInput.Validate(new("manual",true,[row with { Website="https://example.invalid/?token=value" }])));
    }

    [Fact]
    public void CsvAcceptsQuotedFieldsAndRejectsWrongHeaders()
    {
        var row=Row();
        const string header="organizationKey,siteKey,recordKey,name,sectorCode,regionCode,siteLabel,city,website,services,sourceReference";
        var line=$"{row.OrganizationKey:D},{row.SiteKey:D},{row.RecordKey:D},\"Test, GmbH\",sme,gifhorn,Büro,Gifhorn,,Büroreinigung,Testquelle";
        var result=MarketInput.ParseCsv(new("synthetic",true,header+"\n"+line));
        Assert.Equal("Test, GmbH",Assert.Single(result.Rows).Name);
        Assert.Throws<MarketFailure>(()=>MarketInput.ParseCsv(new("synthetic",true,"bad\n"+line)));
        Assert.Throws<MarketFailure>(()=>MarketInput.ParseCsv(new("synthetic",true,header+"\n"+line.Replace("\"Test, GmbH\"","=cmd"))));
    }

    [Theory]
    [InlineData("{\"category\":\"quality\",\"observation\":\"Test\",\"evidenceKey\":\"unknown\"}")]
    [InlineData("{\"category\":\"quality\",\"observation\":\"Test\",\"evidenceKey\":\"fixture-01\",\"extra\":true}")]
    [InlineData("{\"category\":\"quality\",\"category\":\"quality\",\"evidenceKey\":\"fixture-01\"}")]
    public void AiRejectsUnexpectedOutput(string json) =>
        Assert.Throws<InvalidDataException>(()=>SyntheticMarketAnalysisProvider.ValidateResult(json));

    [Fact]
    public async Task AiProducesOnlyFixedFixture()
    {
        var fake=new SyntheticMarketAnalysisProvider();
        var result=SyntheticMarketAnalysisProvider.ValidateResult(await fake.AnalyzeSyntheticFixtureAsync(CancellationToken.None));
        Assert.Equal("fixture-01",result.EvidenceKey);
        Assert.Equal("quality",result.Category);
    }

    [Fact]
    public void MarketControllerRestrictedToSuperAdmin()
    {
        var auth=Assert.Single(typeof(MarketIntelligenceController).GetCustomAttributes(typeof(AuthorizeAttribute),false));
        Assert.Equal(AppRoles.SuperAdmin,((AuthorizeAttribute)auth).Roles);
    }
}
