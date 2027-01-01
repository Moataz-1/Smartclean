using Smartclean.Application.Interfaces.MarketIntelligence;
using Smartclean.Application.Services.MarketIntelligence;
using Smartclean.Contracts.DTO.MarketIntelligence;

namespace Smartclean.UnitTests;

public sealed class MarketWorkflowTests
{
    private static MarketEvidenceRequest Evidence() => new(1,2,Guid.NewGuid(),"synthetic",true,
        "Fiktiver Nachweis",DateTimeOffset.UtcNow.AddMinutes(-1));

    [Fact]
    public void ReviewCategoriesAreCanonicalAndRejectUnknownAndDuplicates()
    {
        var request=new MarketReviewRequest(Evidence(),2,["quality","availability"]);
        Assert.Equal(new[]{"availability","quality"},MarketWorkflow.Validate(request).Categories);
        Assert.Throws<MarketFailure>(()=>MarketWorkflow.Validate(request with { Categories=["quality","quality"] }));
        Assert.Throws<MarketFailure>(()=>MarketWorkflow.Validate(request with { Categories=["unknown"] }));
        Assert.Throws<MarketFailure>(()=>MarketWorkflow.Validate(request with { Stars=5 }));
    }

    [Fact]
    public void DisallowedSourcesAndFutureEvidenceAreRejected()
    {
        var evidence=Evidence();
        Assert.Throws<MarketFailure>(()=>MarketWorkflow.Validate(evidence with { SourceCode="google_places" }));
        Assert.Throws<MarketFailure>(()=>MarketWorkflow.Validate(evidence with { ConfirmSourceRights=false }));
        Assert.Throws<MarketFailure>(()=>MarketWorkflow.Validate(evidence with { ObservedAt=DateTimeOffset.UtcNow.AddDays(1) }));
    }

    [Fact]
    public void OffersPreserveUnknownPriceAndValidateComparisonFields()
    {
        var offer=new MarketOfferRequest(Evidence(),"Büro",null,"EUR","unknown","unknown","unknown",null,null);
        Assert.Null(MarketWorkflow.Validate(offer).Amount);
        Assert.Throws<MarketFailure>(()=>MarketWorkflow.Validate(offer with { Amount=-1m }));
        Assert.Throws<MarketFailure>(()=>MarketWorkflow.Validate(offer with { Amount=1.123m }));
        Assert.Throws<MarketFailure>(()=>MarketWorkflow.Validate(offer with { TaxBasis="mixed" }));
    }

    [Fact]
    public void RealContactDetailsAndUnconfirmedContactRightsAreRejected()
    {
        var assessment=new MarketLeadAssessmentRequest(Evidence(),"confirmed","fit","office@example.invalid",null,true);
        Assert.Equal("office@example.invalid",MarketWorkflow.Validate(assessment).PublicBusinessEmail);
        Assert.Throws<MarketFailure>(()=>MarketWorkflow.Validate(assessment with { ConfirmBusinessContactRights=false }));
        Assert.Throws<MarketFailure>(()=>MarketWorkflow.Validate(assessment with { PublicBusinessEmail="test@example.com" }));
        Assert.Throws<MarketFailure>(()=>MarketWorkflow.Validate(assessment with { PublicBusinessPhone="+49 123456" }));
    }

    [Fact]
    public void PeriodsFollowCalendarAndRejectOversizedWindow()
    {
        Assert.Equal(new DateOnly(2027,2,1),MarketWorkflow.ReportEnd("month",new(2027,1,1)));
        Assert.Equal(new DateOnly(2027,1,11),MarketWorkflow.ReportEnd("week",new(2027,1,4)));
        Assert.Throws<MarketFailure>(()=>MarketWorkflow.ReportEnd("week",new(2027,1,1)));
        Assert.Throws<MarketFailure>(()=>MarketWorkflow.ValidateWindow(new(2025,1,1),new(2027,1,1)));
    }

    [Fact]
    public void BlockedLeadCannotBeContactedOrUnblocked()
    {
        MarketWorkflow.ValidateTransition("contact_planned",false,new("contact_planned",1,true,"Widerspruch"));
        Assert.Throws<MarketFailure>(()=>MarketWorkflow.ValidateTransition("verified",true,new("contact_planned",0,true,"Gesperrt")));
        Assert.Throws<MarketFailure>(()=>MarketWorkflow.ValidateTransition("verified",true,new("verified",0,false,"Gesperrt")));
        Assert.Throws<MarketFailure>(()=>MarketWorkflow.ValidateTransition("new",false,new("won",0,false,"Sprung")));
    }
}
