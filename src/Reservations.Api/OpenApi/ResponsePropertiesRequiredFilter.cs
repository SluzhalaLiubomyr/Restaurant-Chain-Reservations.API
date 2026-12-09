using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace Reservations.Api.OpenApi;

/// <summary>
/// Marks every property of a response schema as required: the API always writes all of them
/// (a nullable one as <c>null</c>). Generated clients then type them as present instead of optional.
/// Request bodies (<c>*Request</c>) and query models (<c>*Query</c>) are left as they are.
/// </summary>
public sealed class ResponsePropertiesRequiredFilter : ISchemaFilter
{
    public void Apply(IOpenApiSchema schema, SchemaFilterContext context)
    {
        if (schema is not OpenApiSchema concrete || concrete.Properties is not { Count: > 0 } properties)
            return;

        var name = context.Type.Name;
        if (name.EndsWith("Request", StringComparison.Ordinal) || name.EndsWith("Query", StringComparison.Ordinal))
            return;
        if (context.Type.Namespace?.StartsWith("Reservations.", StringComparison.Ordinal) != true)
            return;

        concrete.Required ??= new HashSet<string>();
        foreach (var property in properties.Keys)
            concrete.Required.Add(property);
    }
}
