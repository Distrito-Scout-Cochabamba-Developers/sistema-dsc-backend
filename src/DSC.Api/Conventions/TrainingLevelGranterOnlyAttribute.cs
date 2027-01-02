using DSC.Application.Authorization;
using DSC.Application.Interfaces;
using Microsoft.AspNetCore.Mvc.Filters;

namespace DSC.Api.Conventions;

/// <summary>
/// Rechaza a quien no registra ni retira niveles antes de leer el cuerpo: si solo lo hiciera el caso de uso,
/// un cuerpo ilegible respondería 400 o 415 a un rol no autorizado. Responde el 403 con Problem Details, que
/// <c>[Authorize(Roles = ...)]</c> no escribe.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class TrainingLevelGranterOnlyAttribute : Attribute, IAuthorizationFilter
{
    public void OnAuthorization(AuthorizationFilterContext context) =>
        context
            .HttpContext.RequestServices.GetRequiredService<ICurrentUser>()
            .RequireTrainingLevelGranter();
}
