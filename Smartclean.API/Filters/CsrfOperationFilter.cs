using Microsoft.OpenApi.Models;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace Smartclean.API.Filters;

public class CsrfOperationFilter : IOperationFilter
{
    public void Apply(
        OpenApiOperation operation,
        OperationFilterContext context)
    {
        var httpMethod = context.ApiDescription.HttpMethod;

        if (httpMethod is "GET" or "HEAD" or "OPTIONS" or "TRACE")
        {
            return;
        }

        operation.Parameters ??= new List<OpenApiParameter>();

        if (operation.Parameters.Any(p =>
            p.In == ParameterLocation.Header &&
            string.Equals(
                p.Name,
                "X-CSRF-TOKEN",
                StringComparison.OrdinalIgnoreCase)))
        {
            return;
        }

        operation.Parameters.Add(new OpenApiParameter
        {
            Name = "X-CSRF-TOKEN",
            In = ParameterLocation.Header,
            Required = true,
            Description = "Antiforgery token from /api/Account/csrf-token",
            Schema = new OpenApiSchema
            {
                Type = "string"
            }
        });
    }
}