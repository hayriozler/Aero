using Aero.Shared.Application;
using Aero.Shared.Application.Commands.Logins;
using Aero.Shared.Contracts.Requests;
using Aero.Shared.Contracts.Responses;
using Aero.Shared.Domain.Identity;
using Aero.Shared.Infrastructure.Persistence;
using Aero.Shared.Application.Persistence;
using Aero.Shared.Infrastructure.Services;
using Aero.Shared.Application.Services;
using Aero.Shared.WebUtilities.Validations;
using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;

namespace Aero.Shared.WebUtilities.EndPoints;

public static class AuthEndpoints
{
    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder app, string prefix = "/api/auth")
    {
        var auth = app.MapGroup(prefix);

        auth.MapPost("/login", Login)
            .WithName("Login")
            .AllowAnonymous()
            .AddEndpointFilter<EndPointValidationFilter<LoginRequest>>()
            .Produces<ApiResponse<LoginResponse>>()
            .ProducesProblem(401);

        auth.MapPost("/refresh", Refresh)
            .WithName("RefreshToken")
            .AllowAnonymous()
            .AddEndpointFilter<EndPointValidationFilter<RefreshRequest>>()
            .Produces<ApiResponse<LoginResponse>>()
            .ProducesProblem(401);

        auth.MapPost("/change-password", ChangePassword)
            .WithName("ChangePassword")
            .RequireAuthorization()
            .AddEndpointFilter<EndPointValidationFilter<ChangePasswordRequest>>()
            .Produces(204)
            .ProducesProblem(400)
            .ProducesProblem(401);

        auth.MapPost("/logout", Logout)
            .WithName("Logout")
            .AllowAnonymous()
            .Produces(204);

        return app;
    }

    /// <summary>
    /// Client-credentials token for service callers such as Aero.Fids. Mapped separately from
    /// <see cref="MapAuthEndpoints"/> because only hosts that register the client-token handler can serve it.
    /// </summary>
    public static IEndpointRouteBuilder MapClientTokenEndpoint(this IEndpointRouteBuilder app, string prefix = "/api/auth")
    {
        app.MapGroup(prefix)
            .MapPost("/client-token", ClientToken)
            .WithName("ClientToken")
            .AllowAnonymous()
            .AddEndpointFilter<EndPointValidationFilter<ClientTokenCommand>>()
            .Produces<ApiResponse<ClientTokenResponse>>()
            .ProducesProblem(401);

        return app;
    }

    private static async Task<IResult> ClientToken(
        ClientTokenCommand request,
        ICommandHandler<ClientTokenCommand, ClientTokenResponse?> handler,
        HttpContext ctx,
        CancellationToken ct)
    {
        var result = await handler.HandleAsync(request, ct);
        return result is null ? ApiResult.Unauthorized(ctx) : ApiResult.Ok(ctx, result);
    }

    private static async Task<IResult> Login(
        LoginRequest request,
        ICommandHandler<LoginCommand, LoginResponse?> handler,
        HttpContext ctx,
        CancellationToken ct)
    {
        var result = await handler.HandleAsync(new LoginCommand(request.Username, request.Password), ct);
        return result is null ? ApiResult.Unauthorized(ctx) : ApiResult.Ok(ctx, result);
    }

    private static async Task<IResult> Refresh(
        RefreshRequest request,
        ICommandHandler<RefreshTokenCommand, LoginResponse?> handler,
        HttpContext ctx,
        CancellationToken ct)
    {
        var result = await handler.HandleAsync(new RefreshTokenCommand(request.RefreshToken), ct);
        return result is null ? ApiResult.Unauthorized(ctx) : ApiResult.Ok(ctx, result);
    }

    private static async Task<Results<NoContent, BadRequest<string>, UnauthorizedHttpResult>> ChangePassword(
        ChangePasswordRequest request,
        IDataStoreContext db,
        IPasswordHasherService passwordHasherService,
        IRefreshTokenRevoker revoker,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var subClaim = httpContext.User.FindFirst(JwtRegisteredClaimNames.Sub)
                    ?? httpContext.User.FindFirst(ClaimTypes.NameIdentifier);

        if (subClaim is null || !int.TryParse(subClaim.Value, out var userId))
            return TypedResults.Unauthorized();

        var user = await db.UserSet.FindAsync([userId], ct);
        if (user is null) return TypedResults.Unauthorized();

        if (!passwordHasherService.Verify(request.CurrentPassword, user.PasswordHash))
            return TypedResults.BadRequest("Current password is incorrect.");

        var result = user.UpdatePassword(passwordHasherService.Hash(request.NewPassword));
        if (result.IsFailure) return TypedResults.BadRequest(result.Error!);

        await revoker.RevokeAllAsync(userId, ct);
        await db.SaveChangesAsync(ct);
        return TypedResults.NoContent();
    }

    private static async Task<NoContent> Logout(
        LogoutRequest? request,
        IJwtTokenService jwtTokenService,
        IDataStoreContext db,
        CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(request?.RefreshToken))
        {
            var tokenHash = jwtTokenService.HashRefreshToken(request.RefreshToken);
            await db.RefreshTokenSet
                .Where(t => t.TokenHash == tokenHash && t.RevokedAt == null)
                .ExecuteUpdateAsync(t => t.SetProperty(x => x.RevokedAt, DateTime.UtcNow), ct);
        }
        return TypedResults.NoContent();
    }
}
