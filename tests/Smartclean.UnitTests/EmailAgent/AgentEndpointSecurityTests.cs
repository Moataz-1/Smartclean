using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Smartclean.API.Controllers.EmailAgent;
using Smartclean.Domain.Constants;

namespace Smartclean.UnitTests.EmailAgent;

public sealed class AgentEndpointSecurityTests
{
    [Fact]
    public void AgentControllerRequiresSuperAdminAndNoStore()
    {
        var type = typeof(EmailAgentController);
        var auth = Assert.Single(type.GetCustomAttributes(typeof(AuthorizeAttribute), true).Cast<AuthorizeAttribute>());
        Assert.Equal(AppRoles.SuperAdmin, auth.Roles);
        Assert.Equal(JwtBearerDefaults.AuthenticationScheme, auth.AuthenticationSchemes);
        var cache = Assert.Single(type.GetCustomAttributes(typeof(ResponseCacheAttribute), true).Cast<ResponseCacheAttribute>());
        Assert.True(cache.NoStore);
        Assert.Equal(ResponseCacheLocation.None, cache.Location);
        Assert.DoesNotContain(type.GetMethods(), method => method.GetCustomAttributes(typeof(AllowAnonymousAttribute), true).Length != 0);
    }
}
