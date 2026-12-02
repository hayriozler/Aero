namespace Aero.Shared.Application.Services;

public interface IStringProtector
{
    string Protect(string plaintext);
    string Unprotect(string ciphertext);
}
