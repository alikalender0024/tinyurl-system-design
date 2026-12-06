namespace TinyUrl.Domain.Exceptions;

public sealed class AuthenticationDomainException(string message) : Exception(message);