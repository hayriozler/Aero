using Aero.Shared.Application;
using Aero.Shared.Application.Commands.RolePermissions;
using Aero.Shared.Application.Commands.Roles;
using Aero.Shared.Application.Exceptions;
using Aero.Shared.Application.Queries.Audits;
using Aero.Shared.Application.Queries.RolePermissions;
using Aero.Shared.Application.Queries.Roles;
using Aero.Shared.Contracts.Requests;
using Aero.Shared.Contracts.Responses;
using Aero.Shared.Domain.Enums;
using Aero.Shared.Domain.Identity;
using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Aero.Shared.WebUtilities.EndPoints;

/// <summary>
/// What differs between the hosts' role routes. <paramref name="ReadPolicy"/> guards every route, a change needs
/// the policy of its action as well.
/// </summary>
public sealed record RoleEndpointOptions(
    IEnumerable<(string Code, string Description)> Permissions, string ReadPolicy, string CreatePolicy, string UpdatePolicy,
    string DeletePolicy, bool ServeHistory);

/// <summary><c>/api/permissions</c> and <c>/api/roles</c>.</summary>
public static class IdentityRoleEndpoints
{
    public static IEndpointRouteBuilder MapIdentityRoleEndpoints(this IEndpointRouteBuilder app, RoleEndpointOptions options)
    {
        app.MapGet("/api/permissions", (HttpContext ctx) =>
            ApiResult.Ok(ctx, options.Permissions.Select(p => new { p.Code, p.Description }).ToList()))
            .WithTags("Roles").RequireAuthorization(options.ReadPolicy);

        var group = app.MapGroup("/api/roles").WithTags("Roles").RequireAuthorization(options.ReadPolicy);

        group.MapGet("/", async (
            IQueryHandler<GetRolesQuery, IReadOnlyList<RoleResponse>> handler,
            HttpContext ctx,
            CancellationToken ct) =>
            ApiResult.Ok(ctx, await handler.HandleAsync(new GetRolesQuery(), ct)));

        group.MapGet("/{name}", async (
            string name,
            IQueryHandler<GetRoleQuery, RoleResponse?> handler,
            HttpContext ctx,
            CancellationToken ct) =>
        {
            var result = await handler.HandleAsync(new GetRoleQuery(name), ct);
            return result is null
                ? ApiResult.NotFound(ctx, "ROLE_NOT_FOUND", $"Role {name} not found.")
                : ApiResult.Ok(ctx, result);
        });

        group.MapPost("/", async (
            CreateRoleCommand command,
            ICommandHandler<CreateRoleCommand, RoleResponse> handler,
            IValidator<CreateRoleCommand> validator,
            HttpContext ctx,
            CancellationToken ct) =>
        {
            var validation = await validator.ValidateAsync(command, ct);
            if (!validation.IsValid)
                return ApiResult.ValidationFailed(ctx, validation);

            try
            {
                var result = await handler.HandleAsync(command, ct);
                return ApiResult.Created(ctx, result, $"/api/roles/{result.Name}");
            }
            catch (RoleExistsException ex)
            {
                return ApiResult.Conflict(ctx, "ROLE_EXISTS", ex.Message);
            }
        }).RequireAuthorization(options.CreatePolicy);

        group.MapPut("/{name}", async (
            string name,
            UpdateRoleCommand command,
            ICommandHandler<UpdateRoleCommand, RoleResponse?> handler,
            IValidator<UpdateRoleCommand> validator,
            HttpContext ctx,
            CancellationToken ct) =>
        {
            var validation = await validator.ValidateAsync(command with { Name = name }, ct);
            if (!validation.IsValid)
                return ApiResult.ValidationFailed(ctx, validation);

            var result = await handler.HandleAsync(command with { Name = name }, ct);
            return result is null
                ? ApiResult.NotFound(ctx, "ROLE_NOT_FOUND", $"Role {name} not found.")
                : ApiResult.Ok(ctx, result);
        }).RequireAuthorization(options.UpdatePolicy);

        group.MapGet("/{roleName}/permissions", async (
            string roleName,
            IQueryHandler<GetRolePermissionsQuery, IReadOnlyList<string>> handler,
            HttpContext ctx,
            CancellationToken ct) =>
            ApiResult.Ok(ctx, await handler.HandleAsync(new GetRolePermissionsQuery(roleName), ct)));

        group.MapPut("/{roleName}/permissions", async (
            string roleName,
            SetPermissionsRequest request,
            ICommandHandler<SetRolePermissionsCommand, SetRolePermissionsResult> handler,
            HttpContext ctx,
            CancellationToken ct) =>
        {
            var result = await handler.HandleAsync(new SetRolePermissionsCommand(roleName, request.PermissionCodes), ct);
            return result.ToApiResult(ctx, roleName);
        }).RequireAuthorization(options.UpdatePolicy);

        group.MapDelete("/{name}", async (
            string name,
            ICommandHandler<DeleteRoleCommand, DeleteRoleResult> handler,
            HttpContext ctx,
            CancellationToken ct) =>
        {
            var result = await handler.HandleAsync(new DeleteRoleCommand(name), ct);
            return result switch
            {
                DeleteRoleResult.NotFound => ApiResult.NotFound(ctx, "ROLE_NOT_FOUND", $"Role {name} not found."),
                DeleteRoleResult.Protected => ApiResult.Conflict(ctx, "ROLE_PROTECTED", "The default Admin role cannot be deleted."),
                _ => ApiResult.NoContent(ctx),
            };
        }).RequireAuthorization(options.DeletePolicy);

        if (options.ServeHistory)
        {
            group.MapGet("/{name}/audit", async (
                string name,
                IQueryHandler<AuditQuery<Role>, IReadOnlyList<AuditEntryResponse>> handler,
                HttpContext ctx,
                CancellationToken ct) =>
                ApiResult.Ok(ctx, await handler.HandleAsync(new AuditQuery<Role>(name), ct)));
        }

        return app;
    }
}
