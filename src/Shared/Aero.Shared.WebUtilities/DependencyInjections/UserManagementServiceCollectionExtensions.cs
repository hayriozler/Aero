using Aero.Shared.Application;
using Aero.Shared.Application.Commands.UserRoles;
using Aero.Shared.Application.Commands.Users;
using Aero.Shared.Application.Handlers.Audits;
using Aero.Shared.Application.Handlers.UserRoles;
using Aero.Shared.Application.Handlers.Users;
using Aero.Shared.Application.Queries.Audits;
using Aero.Shared.Application.Queries.Users;
using Aero.Shared.Application.Validators.Logins;
using Aero.Shared.Contracts.Responses;
using Aero.Shared.Domain.Enums;
using Aero.Shared.Domain.Identity;
using Aero.Shared.Domain.Identity.Audits;
using Aero.Shared.Infrastructure.Authorization;
using Aero.Shared.Infrastructure.Services;
using Aero.Shared.Application.Services;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace Aero.Shared.WebUtilities.DependencyInjections;

public static class UserManagementServiceCollectionExtensions
{
    // What the user endpoints need, including their permission policies.
    public static IServiceCollection AddUserManagement(this IServiceCollection services)
    {
        services.AddValidatorsFromAssemblyContaining<LoginCommandValidator>();
        services.AddSingleton<IAuthorizationPolicyProvider, PermissionPolicyProvider>();
        services.AddScoped<IAuthorizationHandler, PermissionAuthorizationHandler>();
        services.AddScoped<IUserPermissionService, UserPermissionService>();

        services.AddScoped<IQueryHandler<GetUsersQuery, IReadOnlyList<UserResponse>>, GetUsersQueryHandler>();
        services.AddScoped<IQueryHandler<GetUserQuery, UserResponse?>, GetUserQueryHandler>();
        services.AddScoped<ICommandHandler<CreateUserCommand, UserResponse>, CreateUserCommandHandler>();
        services.AddScoped<ICommandHandler<UpdateUserCommand, UserResponse?>, UpdateUserCommandHandler>();
        services.AddScoped<ICommandHandler<AssignUserRoleCommand>, AssignUserRoleCommandHandler>();
        services.AddScoped<ICommandHandler<RemoveUserRoleCommand>, RemoveUserRoleCommandHandler>();
        services.AddScoped<ICommandHandler<DeleteUserCommand, DeleteUserResult>, DeleteUserCommandHandler>();
        services.AddScoped<IQueryHandler<AuditQuery<User>, IReadOnlyList<AuditEntryResponse>>, AuditQueryHandler<User, UserAudit>>();
        return services;
    }
}
