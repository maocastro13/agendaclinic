using AgendaClinic.Contracts;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace AgendaClinic.Api.OpenApi;

/// <summary>Documents both credentials, the <c>X-Clinic-Key</c> header and the JWT bearer token, so either can be entered in Swagger UI.</summary>
internal sealed class ClinicKeySecurityTransformer : IOpenApiDocumentTransformer
{
    /// <inheritdoc />
    public Task TransformAsync(OpenApiDocument document, OpenApiDocumentTransformerContext context, CancellationToken cancellationToken)
    {
        const string clinicKeyId = "ClinicKey";
        const string bearerId = "Bearer";
        document.Components ??= new OpenApiComponents();
        document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
        document.Components.SecuritySchemes[clinicKeyId] = new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.ApiKey,
            In = ParameterLocation.Header,
            Name = ApiConventions.ClinicKeyHeader,
            Description = "Clave de la clínica (integraciones y cliente de escritorio). En desarrollo: chico-dev-key, usaquen-dev-key o salitre-dev-key.",
        };
        document.Components.SecuritySchemes[bearerId] = new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.Http,
            Scheme = "bearer",
            BearerFormat = "JWT",
            Description = "Token de POST /api/auth/login (cliente web). Usuarios demo: admin@agendaclinic.demo, recepcion.chico@agendaclinic.demo, dra.perez@agendaclinic.demo; contraseña Demo2026!",
        };

        // Either credential is accepted (two alternative requirements).
        document.Security ??= new List<OpenApiSecurityRequirement>();
        document.Security.Add(new OpenApiSecurityRequirement { [new OpenApiSecuritySchemeReference(clinicKeyId, document)] = new List<string>() });
        document.Security.Add(new OpenApiSecurityRequirement { [new OpenApiSecuritySchemeReference(bearerId, document)] = new List<string>() });
        return Task.CompletedTask;
    }
}
