namespace AuthServer.Domain.OAuth;

// Contents of a JWT to sign. TokenType is the "typ" header (e.g. "at+jwt"); null uses the default.
public sealed record JwtContent(
    string Issuer,
    string? Audience,
    string? TokenType,
    IReadOnlyDictionary<string, object> Claims,
    DateTimeOffset IssuedAt,
    DateTimeOffset ExpiresAt);

// Signs JWTs with the active signing key (RS256), and reads back JWTs it has signed.
public interface ITokenSigner
{
    Task<string> SignAsync(JwtContent content);

    // The claims of a JWT signed by this server with any of its keys, or null when the signature or the
    // issuer is not valid. The lifetime is not checked.
    Task<IReadOnlyDictionary<string, string>?> ReadSignedAsync(string jwt, string issuer);
}
