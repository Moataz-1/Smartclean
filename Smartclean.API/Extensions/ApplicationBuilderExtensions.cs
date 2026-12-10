using Smartclean.API.Middleware;

namespace Smartclean.API.Extensions;

public static class ApplicationBuilderExtensions
{
    public static WebApplication UseApiPipeline(this WebApplication app)
    {
        if (app.Environment.IsDevelopment())
        {
            app.UseSwagger();
            app.UseSwaggerUI();
        }

        app.UseCors("CORSPolicy");
        app.UseMiddleware<ExceptionsMiddleware>();
        app.UseAuthentication();
        app.UseAuthorization();
        app.UseStaticFiles();
        app.UseStatusCodePagesWithReExecute("/errors/{0}");
        app.UseHttpsRedirection();
        app.MapControllers();

        return app;
    }
}

