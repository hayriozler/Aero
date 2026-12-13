using Aero.Shared.Application;
using Aero.Shared.Application.Commands.UserRoles;
using Aero.Shared.Application.Commands.Users;
using Aero.Shared.Application.Exceptions;
using Aero.Shared.Application.Queries.Audits;
using Aero.Shared.Application.Queries.Users;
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
/// <c>/api/users</c> of the hosts whose users are plain Shared identity users (Flight, FIDS). The Scanner has its own,
/// because its users also belong to a company.
/// </summary>
public static class IdentityUserEndpoints
{
    public static IEndpointRouteBuilder MapIdentityUserEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/users").WithTags("Users").RequireAuthorization();

        group.MapGet("/", async (
            IQueryHandler<GetUsersQuery, IReadOnlyList<UserResponse>> handler,
            HttpContext ctx,
            CancellationToken ct) =>
            ApiResult.Ok(ctx, await handler.HandleAsync(new GetUsersQuery(), ct)))
            .RequireAuthorization(Permissions.UserManage);

        group.MapGet("/{id:int}", async (
            int id,
            IQueryHandler<GetUserQuery, UserResponse?> handler,
            HttpContext ctx,
            CancellationToken ct) =>
        {
            var result = await handler.HandleAsync(new GetUserQuery(id), ct);
            return result is null
                ? ApiResult.NotFound(ctx, "USER_NOT_FOUND", $"User {id} not found.")
                : ApiResult.Ok(ctx, result);
        }).RequireAuthorization(Permissions.UserManage);

        group.MapPost("/", async (
            CreateUserCommand command,
            ICommandHandler<CreateUserCommand, UserResponse> handler,
            IValidator<CreateUserCommand> validator,
            HttpContext ctx,
            CancellationToken ct) =>
        {
            var validation = await validator.ValidateAsync(command, ct);
            if (!validation.IsValid)
                return ApiResult.ValidationFailed(ctx, validation);

            try
            {
                var result = await handler.HandleAsync(command, ct);
                return ApiResult.Created(ctx, result, $"/api/users/{result.Id}");
            }
            catch (UsernameTakenException ex)
            {
                return ApiResult.Conflict(ctx, "USERNAME_TAKEN", ex.Message);
            }
        }).RequireAuthorization(Permissions.UserManage);

        group.MapPut("/{id:int}", async (
            int id,
            UpdateUserCommand command,
            ICommandHandler<UpdateUserCommand, UserResponse?> handler,
            HttpContext ctx,
            CancellationToken ct) =>
        {
            var result = await handler.HandleAsync(command with { Id = id }, ct);
            return result is null
                ? ApiResult.NotFound(ctx, "USER_NOT_FOUND", $"User {id} not found.")
                : ApiResult.Ok(ctx, result);
        }).RequireAuthorization(Permissions.UserManage);

        group.MapPost("{userid:int}/roles", async (
            int userId,
            AssignUserRoleRequest request,
            ICommandHandler<AssignUserRoleCommand> handler,
            HttpContext ctx,
            CancellationToken ct) =>
        {
            try
            {
                await handler.HandleAsync(new AssignUserRoleCommand(userId, request.RoleName), ct);
                return ApiResult.NoContent(ctx);
            }
            catch (ProtectedUserException ex)
            {
                return ApiResult.Conflict(ctx, "USER_PROTECTED", ex.Message);
            }
        }).RequireAuthorization(Permissions.UserManage);

        group.MapDelete("/{userId:int}/roles/{roleName}", async (
            int userId,
            string roleName,
            ICommandHandler<RemoveUserRoleCommand> handler,
            HttpContext ctx,
            CancellationToken ct) =>
        {
            try
            {
                await handler.HandleAsync(new RemoveUserRoleCommand(userId, roleName), ct);
                return ApiResult.NoContent(ctx);
            }
            catch (ProtectedUserException ex)
            {
                return ApiResult.Conflict(ctx, "USER_PROTECTED", ex.Message);
            }
        }).RequireAuthorization(Permissions.UserManage);

        group.MapDelete("/{id:int}", async (
            int id,
            ICommandHandler<DeleteUserCommand, DeleteUserResult> handler,
            HttpContext ctx,
            CancellationToken ct) =>
        {
            var result = await handler.HandleAsync(new DeleteUserCommand(id), ct);
            return result switch
            {
                DeleteUserResult.NotFound => ApiResult.NotFound(ctx, "USER_NOT_FOUND", $"User {id} not found."),
                DeleteUserResult.Protected => ApiResult.Conflict(ctx, "USER_PROTECTED", "The default admin user cannot be deleted."),
                _ => ApiResult.NoContent(ctx),
            };
        }).RequireAuthorization(Permissions.UserManage);

        group.MapGet("/{id:int}/audit", async (
            int id,
            IQueryHandler<AuditQuery<User>, IReadOnlyList<AuditEntryResponse>> handler,
            HttpContext ctx,
            CancellationToken ct) =>
            ApiResult.Ok(ctx, await handler.HandleAsync(new AuditQuery<User>(id.ToString()), ct)))
            .RequireAuthorization(Permissions.UserManage);

        return app;
    }
}
