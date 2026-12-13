namespace Aero.Shared.Application.Exceptions;

/// <summary>A role of this name exists already.</summary>
public sealed class RoleExistsException(string name) : InvalidOperationException($"Role '{name}' already exists.");

/// <summary>A user of this name exists already.</summary>
public sealed class UsernameTakenException(string username) : InvalidOperationException($"Username '{username}' is already taken.");

/// <summary>The built-in admin user keeps its roles.</summary>
public sealed class ProtectedUserException() : InvalidOperationException("The admin user is protected and its roles cannot be changed.");
