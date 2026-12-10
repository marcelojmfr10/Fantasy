using Fantasy.Shared.Enums;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Fantasy.Backend.Helpers;

/// <summary>
/// En el controlador marcado, todo lo que no sea lectura exige el rol Admin,
/// incluidos los endpoints heredados de GenericController.
/// </summary>
[AttributeUsage(AttributeTargets.Class)]
public class AdminWritesAttribute : Attribute, IAuthorizationFilter
{
    public void OnAuthorization(AuthorizationFilterContext context)
    {
        var method = context.HttpContext.Request.Method;
        if (HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method))
        {
            return;
        }

        if (context.ActionDescriptor.EndpointMetadata.OfType<OwnerWriteAttribute>().Any())
        {
            return;
        }

        if (!context.HttpContext.User.IsInRole(nameof(UserType.Admin)))
        {
            context.Result = new ForbidResult(JwtBearerDefaults.AuthenticationScheme);
        }
    }
}

/// <summary>
/// Excepción a <see cref="AdminWritesAttribute"/>: la acción valida ella misma que el usuario sea el dueño.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public class OwnerWriteAttribute : Attribute
{
}
