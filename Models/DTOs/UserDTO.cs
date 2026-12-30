namespace Models.DTOs
{
    public class UserDTO
    {
        public required int Id { get; set; }

        public string? Name { get; set; }

        public string? Email { get; set; }

        [Obsolete("Use RefreshToken instead. Kept for migration compatibility.")]
        public string? Password { get; set; }

        /// <summary>
        /// Usually null when read from the database: the tokens are read through ITokenRepo.
        /// </summary>
        public string? Token { get; set; }

        public string? RefreshToken { get; set; }

        public DateTime LastUpdate { get; set; }
    }
}
