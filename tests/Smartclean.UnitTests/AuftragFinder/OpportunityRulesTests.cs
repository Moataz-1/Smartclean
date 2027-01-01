using Xunit;
using Microsoft.AspNetCore.Authorization;
using Smartclean.API.Controllers;
using Smartclean.Application.Interfaces.AuftragFinder;
using Smartclean.Application.Services.AuftragFinder;
using Smartclean.Domain.Constants;

namespace Smartclean.UnitTests.AuftragFinder;

public sealed class OpportunityRulesTests
{
    [Fact]
    public async Task SyntheticSource_StableKeysAndIsolatedRegions()
    {
        var source=new SyntheticOpportunitySource();
        var day=new DateOnly(2027,1,1);
        var first=OpportunityRules.Validate(await source.CollectSyntheticDayAsync(day,1,CancellationToken.None));
        var repeat=await source.CollectSyntheticDayAsync(day,1,CancellationToken.None);
        var next=await source.CollectSyntheticDayAsync(day.AddDays(1),1,CancellationToken.None);
        Assert.Equal(4,first.Rows.Select(x=>x.RegionCode).Distinct().Count());
        Assert.Equal(first.Rows.Select(x=>x.RecordKey),repeat.Rows.Select(x=>x.RecordKey));
        Assert.Equal(first.Rows.Select(x=>x.ExternalKey),next.Rows.Select(x=>x.ExternalKey));
        Assert.NotEqual(first.Rows[0].RecordKey,next.Rows[0].RecordKey);
        Assert.All(first.Rows,x=>Assert.EndsWith(".invalid",new Uri(x.SourceUrl).Host));
    }
    [Fact]
    public async Task RejectsRealSourceAndUnconfirmedRights()
    {
        var input=await new SyntheticOpportunitySource().CollectSyntheticDayAsync(new DateOnly(2027,1,1),1,CancellationToken.None);
        Assert.Equal(400,Assert.Throws<OpportunityFailure>(()=>OpportunityRules.Validate(input with {SourceCode="ted"})).Status);
        Assert.Equal(400,Assert.Throws<OpportunityFailure>(()=>OpportunityRules.Validate(input with {ConfirmSourceRights=false})).Status);
        Assert.Equal(400,Assert.Throws<OpportunityFailure>(()=>OpportunityRules.Validate(input with {Rows=[input.Rows[0] with {SourceUrl="https://example.com"}]})).Status);
    }
    [Fact]
    public async Task RejectsDuplicateRecordAndInvalidRequirements()
    {
        var input=await new SyntheticOpportunitySource().CollectSyntheticDayAsync(new DateOnly(2027,1,1),1,CancellationToken.None);
        Assert.Equal(400,Assert.Throws<OpportunityFailure>(()=>OpportunityRules.Validate(input with {Rows=[input.Rows[0],input.Rows[0]]})).Status);
        Assert.Equal(400,Assert.Throws<OpportunityFailure>(()=>OpportunityRules.Validate(input with {Rows=[input.Rows[0] with {RequirementsKnown=false,Requirements=["staffing"]}]})).Status);
    }
    [Fact]
    public void QualificationCriteriaAndPagingAreBounded()
    {
        Assert.Throws<OpportunityFailure>(()=>OpportunityRules.ValidateCriteria(new(0,null,7,0)));
        Assert.Throws<OpportunityFailure>(()=>OpportunityRules.ValidateCriteria(new(6,0.001m,7,0)));
        Assert.Throws<OpportunityFailure>(()=>OpportunityRules.ValidatePage(1,51));
        OpportunityRules.ValidateCriteria(new(6,null,7,0));
    }
    [Fact]
    public void AllControllerOperationsAreRestrictedToSuperAdmin()
    {
        var auth=Assert.Single(typeof(AuftragFinderController).GetCustomAttributes(typeof(AuthorizeAttribute),false).Cast<AuthorizeAttribute>());
        Assert.Equal(AppRoles.SuperAdmin,auth.Roles);
    }
}
