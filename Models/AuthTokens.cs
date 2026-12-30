namespace Models
{
    /// <summary>
    /// The tokens of the signed in user.
    /// </summary>
    public record AuthTokens(int Uid, string? Token, string? RefreshToken);
}
